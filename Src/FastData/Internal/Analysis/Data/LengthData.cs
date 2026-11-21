using System.Runtime.InteropServices;

namespace Genbox.FastData.Internal.Analysis.Data;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct LengthData(int DistinctLengthCount, int MaxKeysPerLength, DataRanges<int> LengthRanges, int MinByteLength, int MaxByteLength)
{
    internal bool UniqueLengths => MaxKeysPerLength == 1;
}