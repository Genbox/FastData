using Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;
using Genbox.FastData.Analyzer.UI.Features.Recommendations;
using Genbox.FastData.Analyzer.UI.Settings;

namespace Genbox.FastData.Analyzer.UI.Shell;

internal sealed class AvaloniaAnalyzerWindowService : IAnalyzerWindowService
{
    private AnalyzeFileWindow? _analyzeFileWindow;

    public void ShowAnalyzeFile(AnalyzeFileViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        if (_analyzeFileWindow != null)
        {
            _analyzeFileWindow.Activate();
            return;
        }

        _analyzeFileWindow = new AnalyzeFileWindow { DataContext = viewModel };
        _analyzeFileWindow.Closed += OnAnalyzeFileWindowClosed;
        _ = _analyzeFileWindow.ShowDialog(DesktopWindowOwner.Current);
    }

    public void ShowGeneratedCode(GeneratedCodeViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        new GeneratedCodeWindow { DataContext = viewModel }.Show(DesktopWindowOwner.Current);
    }

    public void ShowAbout(AboutViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        _ = new AboutWindow { DataContext = viewModel }.ShowDialog(DesktopWindowOwner.Current);
    }

    public void ShowSettings(SettingsViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        _ = new SettingsWindow { DataContext = viewModel }.ShowDialog(DesktopWindowOwner.Current);
    }

    private void OnAnalyzeFileWindowClosed(object? sender, EventArgs e)
    {
        if (_analyzeFileWindow != null)
            _analyzeFileWindow.Closed -= OnAnalyzeFileWindowClosed;

        _analyzeFileWindow = null;
    }
}