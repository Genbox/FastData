using Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;
using Genbox.FastData.Analyzer.UI.Features.Recommendations;
using Genbox.FastData.Analyzer.UI.Settings;

namespace Genbox.FastData.Analyzer.UI.Shell;

internal interface IAnalyzerWindowService
{
    void ShowAnalyzeFile(AnalyzeFileViewModel viewModel);
    void ShowGeneratedCode(GeneratedCodeViewModel viewModel);
    void ShowAbout(AboutViewModel viewModel);
    void ShowSettings(SettingsViewModel viewModel);
}