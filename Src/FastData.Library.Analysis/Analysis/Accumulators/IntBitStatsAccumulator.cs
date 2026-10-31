using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Accumulators;

/// <summary>Accumulates bit-level statistics over the fixed-width bit patterns of integer values.</summary>
/// <remarks>
/// Keeps OR and AND masks of all values, a population-count histogram, and one 256-entry histogram per value byte. The first byte histogram
/// provides the low-byte entropy. Per-bit set counts are derived from the byte histograms at completion, which avoids a data-dependent loop
/// over every set bit of every value.
/// </remarks>
internal sealed class IntBitStatsAccumulator<T> where T : struct, IBinaryInteger<T>
{
    private readonly ulong _bitMask;
    private readonly int _bitWidth;
    private readonly int[] _byteCounts;
    private readonly int[] _popCountCounts;
    private ulong _alwaysSetBitMask;
    private int _count;
    private ulong _usedBitMask;

    public IntBitStatsAccumulator()
    {
        _bitWidth = Unsafe.SizeOf<T>() * 8;
        Debug.Assert(_bitWidth <= 64, "Bit stats only support numeric types up to 64 bits.");

        _bitMask = _bitWidth >= 64 ? ulong.MaxValue : (1UL << _bitWidth) - 1;
        _byteCounts = new int[(_bitWidth / 8) * AnalysisConstants.LowBitBuckets];
        _popCountCounts = new int[_bitWidth + 1];
        _alwaysSetBitMask = _bitMask;
    }

    public void Update(T value)
    {
        // Truncate to ulong, then remove sign extension beyond T's width to observe its fixed-width bit pattern,
        // including the two's-complement representation of signed inputs.
        ulong rawValue = MathHelper.ToUlong(value) & _bitMask;
        _usedBitMask |= rawValue;
        _alwaysSetBitMask &= rawValue;
        _popCountCounts[BitOperations.PopCount(rawValue)]++;

        // The low-byte histogram needs every value for its entropy. Higher histograms only feed set-bit counts, to which zero bytes
        // contribute nothing, so stop once the remaining bytes are all zero; small values then need only one or two increments.
        int[] byteCounts = _byteCounts;
        int offset = 0;

        do
        {
            byteCounts[offset + (int)(rawValue & 0xff)]++;
            rawValue >>= 8;
            offset += AnalysisConstants.LowBitBuckets;
        } while (rawValue != 0UL);

        _count++;
    }

    public IntBitStats Complete()
    {
        ReadOnlyMemory<int> lowByteCounts = _byteCounts.AsMemory(0, AnalysisConstants.LowBitBuckets);
        (double entropy, double normalizedEntropy) = MathHelper.CalculateEntropyStats(lowByteCounts.Span, _count, AnalysisConstants.LowBitBuckets);
        int[] setBitCounts = new int[_bitWidth];

        for (int bit = 0; bit < setBitCounts.Length; bit++)
        {
            ReadOnlySpan<int> histogram = _byteCounts.AsSpan((bit / 8) * AnalysisConstants.LowBitBuckets, AnalysisConstants.LowBitBuckets);
            int mask = 1 << (bit % 8);
            int count = 0;

            for (int byteValue = 0; byteValue < histogram.Length; byteValue++)
            {
                if ((byteValue & mask) != 0)
                    count += histogram[byteValue];
            }

            setBitCounts[bit] = count;
        }

        return new IntBitStats(_bitWidth, _usedBitMask, _alwaysSetBitMask, entropy, normalizedEntropy, lowByteCounts, setBitCounts, _popCountCounts);
    }
}