using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Library.Import.Models;

namespace Genbox.FastData.Analyzer.UI.Shell;

internal sealed record PublishedAnalysisInfo(FileScanResult Source, AnalysisSettings Settings, int? SampledValueCount = null)
{
    public TypeCode DataType => Settings.DataType;
    public bool IsSampled => SampledValueCount.HasValue;
    public string SampleText => SampledValueCount is {} count ? $"Sample · {FormatCount(count)} of {FormatCount(Source.ValueCount)} values" : string.Empty;
    public string FilePath => Source.FilePath;
    public string FileName => Path.GetFileName(FilePath);
    public string DataTypeText => DataType.ToString();
    public string Details => $"{Source.ValueCount.ToInvariant("N0")} values · {AnalyzerNumberFormat.FormatEncoding(Source.SourceEncoding)}";

    private static string FormatCount(int count) => AnalyzerNumberFormat.FormatCompact(count) ?? count.ToInvariant("N0");
}