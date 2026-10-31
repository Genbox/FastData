using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Stats;

/// <summary>Payload sizes for alternative integer membership layouts. Excludes object, alignment, count/type metadata, and associated-value storage.</summary>
/// <param name="RawKeysBytes">One fixed-width source key per distinct value.</param>
/// <param name="BitmapBytes">A base key followed by one bit per integer between the endpoints, inclusive.</param>
/// <param name="RangeTableBytes">Two fixed-width source keys per maximal contiguous run, including singleton runs.</param>
/// <param name="PackedOffsetKeysBytes">A base key followed by bit-packed offsets, each using the range's required bit width.</param>
/// <remarks>These compare explicit candidate layouts, not actual generated code size or lookup speed.</remarks>
[StructLayout(LayoutKind.Auto)]
public readonly record struct IntStorageEstimates(ulong RawKeysBytes, ulong BitmapBytes, ulong RangeTableBytes, ulong PackedOffsetKeysBytes);