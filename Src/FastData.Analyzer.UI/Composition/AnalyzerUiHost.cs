using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Avalonia;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;
using Genbox.FastData.Analyzer.UI.Importing;
using Genbox.FastData.Analyzer.UI.Settings;
using Genbox.FastData.Analyzer.UI.Shell;
using Genbox.FastData.Library.Analysis.Orchestration;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Library.Benchmarking;
using Genbox.FastData.Library.Import;
using Genbox.FastData.Library.Import.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;

namespace Genbox.FastData.Analyzer.UI.Composition;

internal static class AnalyzerUiHost
{
    private const string EnvironmentVariablePrefix = "FASTDATA_ANALYZER_";

    [SuppressMessage("Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "The Serilog provider owns the file logger and disposes it with the host.")]
    public static IHost Build()
    {
        string? configuredEnvironment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
        string environmentName = string.IsNullOrWhiteSpace(configuredEnvironment) ? Environments.Production : configuredEnvironment;
        HostApplicationBuilder builder = CreateBuilder(environmentName);

        builder.Configuration.SetBasePath(AppContext.BaseDirectory)
               .AddJsonFile("appsettings.json", false, false)
               .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", true, false)
               .AddEnvironmentVariables(EnvironmentVariablePrefix);

        // Only the desktop app writes a log file; hosts built for tests log nowhere.
        builder.Logging.AddSerilog(new LoggerConfiguration()
                                   .MinimumLevel.Information()
                                   .WriteTo.File(AnalyzerPaths.LogFile, formatProvider: CultureInfo.InvariantCulture, rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7)
                                   .CreateLogger(), true);

        return Build(builder);
    }

    internal static IHost Build(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        HostApplicationBuilder builder = CreateBuilder(Environments.Production);
        builder.Configuration.AddConfiguration(configuration);
        return Build(builder);
    }

    private static HostApplicationBuilder CreateBuilder(string environmentName) => Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { ApplicationName = typeof(Program).Assembly.GetName().Name, ContentRootPath = AppContext.BaseDirectory, EnvironmentName = environmentName });

    private static IHost Build(HostApplicationBuilder builder)
    {
        AddOptions(builder.Services, builder.Configuration);
        AddServices(builder.Services);
        return builder.Build();
    }

    private static void AddOptions(IServiceCollection services, IConfiguration configuration)
    {
        AddStrictOptions<AnalyzerAnalysisConfig>(services, configuration, "AnalyzerAnalysis");
        AddStrictOptions<SegmentAnalysisConfig>(services, configuration, "SegmentAnalysis")
            .Validate(static options => options.SegmentSize <= SegmentPlanner.MaximumSegmentSize,
                $"SegmentSize must be less than or equal to {SegmentPlanner.MaximumSegmentSize}.");

        AddStrictOptions<SegmentMergeConfig>(services, configuration, "SegmentMerge");
        AddStrictOptions<BenchmarkExecutionOptions>(services, configuration, BenchmarkExecutionOptions.SectionName);
        AddStrictOptions<AnalyzerUiOptions>(services, configuration, AnalyzerUiOptions.SectionName);
    }

    private static OptionsBuilder<TOptions> AddStrictOptions<TOptions>(IServiceCollection services, IConfiguration configuration, string sectionName)
        where TOptions : class
    {
        IConfigurationSection section = configuration.GetSection(sectionName);
        return services.AddOptions<TOptions>()
                       .Bind(section, static options => options.ErrorOnUnknownConfiguration = true)
                       .ValidateDataAnnotations()
                       .ValidateOnStart();
    }

    private static void AddServices(IServiceCollection services)
    {
        services.AddSingleton<UnhandledExceptionLogger>();
        services.AddSingleton<IFileImportService, FileImportService>();
        services.AddSingleton(static provider => new AnalyzerFileAnalysisService(provider.GetRequiredService<IFileImportService>(), Option<AnalyzerAnalysisConfig>(provider), Option<SegmentAnalysisConfig>(provider)));
        services.AddSingleton<IBenchmarkRunner>(static _ => new BenchmarkExecutionQueue());
        services.AddSingleton<IBenchmarkService, BenchmarkService>();
        services.AddSingleton<IAppSettingsStore, LocalJsonAppSettingsStore>();
        services.AddSingleton<IFileSelectionPicker, AvaloniaFileSelectionPicker>();
        services.AddSingleton<IAnalyzerWindowService, AvaloniaAnalyzerWindowService>();
        services.AddSingleton(static provider => new AppPreferencesService(Application.Current as App ?? throw new InvalidOperationException("The Avalonia application is not initialized."), provider.GetRequiredService<IAppSettingsStore>()));
        services.AddSingleton(static provider => new MainWindowViewModel(provider.GetRequiredService<IFileSelectionPicker>(),
            provider.GetRequiredService<AnalyzerFileAnalysisService>(),
            provider.GetRequiredService<IAnalyzerWindowService>(),
            provider.GetRequiredService<AppPreferencesService>(),
            provider.GetRequiredService<IBenchmarkService>(),
            Option<SegmentAnalysisConfig>(provider),
            Option<SegmentMergeConfig>(provider),
            Option<AnalyzerUiOptions>(provider),
            Option<BenchmarkExecutionOptions>(provider).TimeoutSeconds));
    }

    private static T Option<T>(IServiceProvider provider) where T : class => provider.GetRequiredService<IOptions<T>>().Value;
}