namespace Genbox.FastData.Analyzer.UI.Settings;

/// <summary>The main window's restored bounds (position in pixels, size in device-independent units) and whether it was maximized.</summary>
internal sealed record WindowPlacement(int X, int Y, double Width, double Height, bool IsMaximized);