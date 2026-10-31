using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Stats;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct EqualRangeBucketStats(int TotalCount, int OccupiedCount, int PeakIndex, int PeakCount, double Entropy, double NormalizedEntropy);