using Genbox.FastData.Library.Analysis.Abstracts;
using Genbox.FastData.Library.Analysis.Metadata;
using Genbox.FastData.Analyzer.UI.Features.Bits;
using Genbox.FastData.Analyzer.UI.Features.Distribution;
using Genbox.FastData.Analyzer.UI.Features.Recommendations;
using Genbox.FastData.Analyzer.UI.Features.Summary;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;

namespace Genbox.FastData.Analyzer.UI.Analysis;

/// <summary>A backend analysis result together with the type-specific data the UI tabs need.</summary>
internal sealed record AnalysisResult
{
    public required AnalyzerAnalysisResult Source { get; init; }
    public required AnalysisDataset Dataset { get; init; }
    public required int SegmentSize { get; init; }
    public required ChartData Chart { get; init; }
    public required SummaryTabData Summary { get; init; }
    public required RecommendationEvidence Evidence { get; init; }
    public required Func<DistributionDisplayOptions, DistributionDisplayData> CreateDistribution { get; init; }
    public int? SampledValueCount { get; init; }
    public BitsTabData? Bits { get; init; }
    public IntegerSegmentData? IntegerSegments { get; init; }
    public FloatingPointSegmentData? FloatingPointSegments { get; init; }

    public TypeCode DataType => Source.TypeCode;
    public AnalysisSettings Settings => new AnalysisSettings(DataType, SegmentSize);
    public AnalyzerValueCategory ValueCategory => Source.Category;
    public int UniqueCount => Dataset.UniqueCount;
}