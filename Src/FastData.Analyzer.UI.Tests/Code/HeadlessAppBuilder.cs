using Avalonia;
using Avalonia.Headless;

namespace Genbox.FastData.Analyzer.UI.Tests.Code;

internal static class HeadlessAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
                                                             .UseSkia()
                                                             .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}