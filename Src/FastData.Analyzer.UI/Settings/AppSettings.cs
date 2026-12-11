namespace Genbox.FastData.Analyzer.UI.Settings;

internal sealed class AppSettings
{
    public AppTheme Theme { get; set; } = AppTheme.System;
    public bool IsNavCollapsed { get; set; }
    public string[] RecentFiles { get; set; } = [];
    public WindowPlacement? Window { get; set; }
    public UserDefaults? Defaults { get; set; }
}