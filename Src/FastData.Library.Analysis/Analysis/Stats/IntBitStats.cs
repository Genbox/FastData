using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Stats;

[StructLayout(LayoutKind.Auto)]
public readonly record struct IntBitStats(int BitWidth, ulong UsedBitMask, ulong AlwaysSetBitMask, double LowBitsEntropy, double NormalizedLowBitsEntropy, ReadOnlyMemory<int> LowByteCounts, ReadOnlyMemory<int> SetBitCounts, ReadOnlyMemory<int> PopCountCounts)
{
    public ulong AlwaysClearBitMask => ~UsedBitMask & ValueBitMask;
    public ulong ConstantBitMask => AlwaysSetBitMask | AlwaysClearBitMask;
    public int VariableBitCount => (int)ulong.PopCount(VariableBitMask);
    public int SignificantBitWidth => UsedBitMask == 0UL ? 0 : Math.Min(BitWidth, 64 - (int)ulong.LeadingZeroCount(UsedBitMask));
    public int TrailingZeroAlignment => Math.Min(BitWidth, (int)ulong.TrailingZeroCount(UsedBitMask));
    public bool HasConstantBits => ConstantBitMask != 0;

    public double ConstantBitRatio
    {
        get
        {
            int significantBitWidth = SignificantBitWidth;
            if (significantBitWidth == 0)
                return 0.0d;

            ulong significantBitMask = ulong.MaxValue >> (64 - significantBitWidth);
            return ulong.PopCount(ConstantBitMask & significantBitMask) / (double)significantBitWidth;
        }
    }

    /// <summary>Bits that were both 0 and 1 across the observed values.</summary>
    private ulong VariableBitMask => UsedBitMask & ~AlwaysSetBitMask & ValueBitMask;

    private ulong ValueBitMask => BitWidth >= 64 ? ulong.MaxValue : (1UL << BitWidth) - 1;
}