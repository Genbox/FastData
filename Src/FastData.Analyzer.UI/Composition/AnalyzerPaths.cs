namespace Genbox.FastData.Analyzer.UI.Composition;

/// <summary>Per-user locations for the analyzer's settings and logs.</summary>
internal static class AnalyzerPaths
{
    public static string DataDirectory { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FastData", "Analyzer");

    public static string SettingsFile { get; } = Path.Combine(DataDirectory, "settings.json");

    /// <summary>Daily log files are named from this path with the date inserted before the extension.</summary>
    public static string LogFile { get; } = Path.Combine(DataDirectory, "Logs", "analyzer-.log");
}