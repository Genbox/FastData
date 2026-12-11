using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace Genbox.FastData.Analyzer.UI.Shell;

/// <summary>Owns new windows by the active desktop window, falling back to the main window.</summary>
internal static class DesktopWindowOwner
{
    /// <summary>The window the user is working in.</summary>
    public static Window Current
    {
        get
        {
            if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
                throw new InvalidOperationException("Windows can only be shown by the desktop application.");

            return Select(desktop.Windows, desktop.MainWindow);
        }
    }

    /// <summary>The active window among <paramref name="windows" /> (listed in the order they opened), else <paramref name="mainWindow" />.</summary>
    /// <remarks>Should several report active, the newest wins: a dialog opens after the window it belongs to.</remarks>
    internal static Window Select(IEnumerable<Window> windows, Window? mainWindow) => windows.LastOrDefault(static window => window.IsActive) ?? mainWindow ?? throw new InvalidOperationException("No window is open.");
}