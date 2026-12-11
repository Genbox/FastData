using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Genbox.FastData.Analyzer.UI.Composition;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using Genbox.FastData.Analyzer.UI.Settings;
using Genbox.FastData.Analyzer.UI.Shell;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Genbox.FastData.Analyzer.UI;

internal class App : Application
{
    private readonly IServiceProvider? _services;

    public App() {}

    internal App(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        ChartTypography.Register();
        ChartPaletteResources.Register(Resources);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
#if DEBUG

            // Only the desktop app gets developer tools; headless test sessions share one process-wide attachment.
            this.AttachDeveloperTools();
#endif
            IServiceProvider services = _services ?? throw new InvalidOperationException("The classic desktop application lifetime requires configured application services.");
            services.GetRequiredService<UnhandledExceptionLogger>().Attach(Dispatcher.UIThread);
            StartupLog.Write(services.GetRequiredService<ILogger<App>>());
            AppPreferencesService themeService = services.GetRequiredService<AppPreferencesService>();
            themeService.Initialize();
            MainWindow mainWindow = new MainWindow { DataContext = services.GetRequiredService<MainWindowViewModel>() };
            mainWindow.RestorePlacement(themeService);
            desktop.MainWindow = mainWindow;
        }

        base.OnFrameworkInitializationCompleted();
    }
}