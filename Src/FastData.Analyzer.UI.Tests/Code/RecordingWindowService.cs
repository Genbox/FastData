using Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;
using Genbox.FastData.Analyzer.UI.Features.Recommendations;
using Genbox.FastData.Analyzer.UI.Settings;
using Genbox.FastData.Analyzer.UI.Shell;

namespace Genbox.FastData.Analyzer.UI.Tests.Code;

/// <summary>Records the windows a view model asks to show instead of opening them.</summary>
internal sealed class RecordingWindowService : IAnalyzerWindowService
{
    public int AnalyzeFileShown { get; private set; }
    public List<GeneratedCodeViewModel> GeneratedCode { get; } = new List<GeneratedCodeViewModel>();

    public List<SettingsViewModel> Settings { get; } = new List<SettingsViewModel>();

    public void ShowAnalyzeFile(AnalyzeFileViewModel viewModel) => AnalyzeFileShown++;

    public void ShowGeneratedCode(GeneratedCodeViewModel viewModel) => GeneratedCode.Add(viewModel);

    public void ShowAbout(AboutViewModel viewModel) { }

    public void ShowSettings(SettingsViewModel viewModel) => Settings.Add(viewModel);
}