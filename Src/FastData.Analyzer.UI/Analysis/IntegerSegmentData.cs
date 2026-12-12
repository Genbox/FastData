using Genbox.FastData.Library.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Library.Analysis.Stats;

namespace Genbox.FastData.Analyzer.UI.Analysis;

internal sealed record IntegerSegmentData(IReadOnlyList<IntegerSegmentStateItem> Segments,
                                          Func<SegmentMergeConfig, CancellationToken, (IReadOnlyList<IntMergedSegmentReport> Regions, SegmentSummaryStats Summary)> Merge);