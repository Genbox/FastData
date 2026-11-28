using System.Runtime.InteropServices;

namespace Genbox.FastData.Internal.Analysis.Data;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct LengthData(KeyValuePair<int, int>[] ByteLengthCounts, int MaxKeysPerLength, DataRanges<int> LengthRanges, int MinByteLength, int MaxByteLength)
{
    internal int DistinctLengthCount => ByteLengthCounts.Length;
    internal bool UniqueLengths => MaxKeysPerLength == 1;
}