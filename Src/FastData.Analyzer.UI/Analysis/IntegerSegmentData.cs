using Genbox.FastData.Library.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Segments;

namespace Genbox.FastData.Analyzer.UI.Analysis;

internal sealed record IntegerSegmentData(IReadOnlyList<IntegerSegmentStateItem> Segments, Func<SegmentMergeConfig, CancellationToken, IReadOnlyList<IntMergedSegmentReport>> Merge);