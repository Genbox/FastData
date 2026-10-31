using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Segments;

/// <summary>Describes a recommended fixed segment size and its estimated segment count.</summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct SegmentSizeRecommendation(int SegmentSize, int SegmentCount);