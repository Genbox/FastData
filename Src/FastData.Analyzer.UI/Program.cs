using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Genbox.FastData.Analyzer.UI.Composition;
using Microsoft.Extensions.Hosting;

namespace Genbox.FastData.Analyzer.UI;

internal static class Program
{
    [STAThread]
    [SuppressMessage("Usage", "VSTHRD002:Avoid problematic synchronous waits", Justification = "The STA entry point must run Avalonia synchronously; the host is stopped after the UI loop exits and does not require the UI context.")]
    public static void Main(string[] args)
    {
        using IHost host = AnalyzerUiHost.Build();
        host.Start();

        try
        {
            BuildAvaloniaApp(host.Services).StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            host.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
    }

    public static AppBuilder BuildAvaloniaApp() => Configure(AppBuilder.Configure<App>());

    private static AppBuilder BuildAvaloniaApp(IServiceProvider services) => Configure(AppBuilder.Configure(() => new App(services)));

    private static AppBuilder Configure(AppBuilder builder) => builder.UsePlatformDetect().LogToTrace();
}