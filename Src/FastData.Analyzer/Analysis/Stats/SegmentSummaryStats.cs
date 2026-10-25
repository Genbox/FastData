using System.Runtime.InteropServices;
using Genbox.FastData.Analyzer.Analysis.Enums;

namespace Genbox.FastData.Analyzer.Analysis.Stats;

[StructLayout(LayoutKind.Auto)]
public readonly record struct SegmentSummaryStats(int RegionCount, double AverageRecognitionScore, double MinimumRecognitionScore, ModelType DominantModel, int DominantModelValueCount);