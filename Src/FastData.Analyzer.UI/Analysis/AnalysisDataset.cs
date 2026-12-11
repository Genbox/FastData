namespace Genbox.FastData.Analyzer.UI.Analysis;

/// <summary>The sorted unique values retained from an analysis.</summary>
internal sealed record AnalysisDataset(Array UniqueValues)
{
    public int UniqueCount => UniqueValues.Length;
}