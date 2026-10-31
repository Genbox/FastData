using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Enums;

namespace Genbox.FastData.Library.Analysis.Analysis.Stats;

[StructLayout(LayoutKind.Auto)]
public readonly record struct SegmentSummaryStats(int RegionCount, double AverageRecognitionScore, double MinimumRecognitionScore, ModelType DominantModel, int DominantModelValueCount);