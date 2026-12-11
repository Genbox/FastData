using Genbox.FastData.Library.Analysis.Stats;

namespace Genbox.FastData.Analyzer.UI.Analysis;

internal sealed record FloatingPointSegmentData(IReadOnlyList<FloatingPointSegmentStateItem> Segments, SegmentSummaryStats SegmentSummary);