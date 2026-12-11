using Genbox.FastData.Analyzer.UI.Shell;
using Microsoft.Extensions.Logging;

namespace Genbox.FastData.Analyzer.UI.Composition;

/// <summary>Records which build and runtime a log belongs to, so a crash report can be placed.</summary>
internal static partial class StartupLog
{
    public static void Write(ILogger logger) => LogStarted(logger, AboutViewModel.Product, AboutViewModel.Version, AboutViewModel.RuntimeText);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Product} {Version} started on {Runtime}")]
    private static partial void LogStarted(ILogger logger, string product, string version, string runtime);
}