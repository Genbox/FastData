namespace Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;

internal interface IFileSelectionPicker
{
    Task<string?> PickFileAsync(CancellationToken token = default);
}