using System.Numerics;

namespace Genbox.FastData.Library.Analysis.Analysis.Accumulators;

/// <summary>Computes the correctly rounded mean of finite <see langword="double" /> values.</summary>
/// <remarks>
/// A superaccumulator: each value's integer significand is shifted into one of <see cref="BinCount" /> <see cref="Int128" /> bins that each
/// cover 32 binary exponents, so every update is an exact integer addition. Completion combines the bins in a <see cref="BigInteger" />,
/// divides by the count, and rounds once to the nearest <see langword="double" />, ties to even. The bins are caller-provided, typically on
/// the stack.
/// </remarks>
internal ref struct FloatMeanAccumulator
{
    internal const int BinCount = 64;
    private readonly Span<Int128> _bins;

    public FloatMeanAccumulator(Span<Int128> bins)
    {
        _bins = bins;
        _bins.Clear();
    }

    public void Update(double value)
    {
        // Every finite double is an integer significand times a power of two. Keep those integers exact in
        // 32-exponent bins: 53 significand bits + at most 31 shift bits + 31 count bits fit safely in Int128.
        ulong bits = BitConverter.DoubleToUInt64Bits(value);
        int exponent = (int)((bits >> 52) & 0x7ff);
        ulong significand = bits & 0x000f_ffff_ffff_ffffUL;
        int shift = 0;

        if (exponent != 0)
        {
            significand |= 1UL << 52;
            shift = exponent - 1;
        }

        Int128 contribution = (Int128)significand << (shift & 31);
        _bins[shift >> 5] += bits >> 63 == 0 ? contribution : -contribution;
    }

    public readonly double Complete(int count)
    {
        // BigInteger is used only at completion, never per observation. The sum is in units of 2^-1074.
        BigInteger sum = BigInteger.Zero;

        for (int i = 0; i < _bins.Length; i++)
        {
            if (_bins[i] != Int128.Zero)
                sum += (BigInteger)_bins[i] << (i * 32);
        }

        if (sum.IsZero)
            return 0.0d;

        BigInteger magnitude = BigInteger.Abs(sum);
        BigInteger wholeMean = magnitude / count;
        int shift = Math.Max(0, (int)wholeMean.GetBitLength() - 53);
        BigInteger divisor = (BigInteger)count << shift;
        BigInteger rounded = BigInteger.DivRem(magnitude, divisor, out BigInteger remainder);

        // Round the exact mean once to 53 significant bits (or to a subnormal unit), ties to even.
        int comparison = (remainder << 1).CompareTo(divisor);
        if (comparison > 0 || (comparison == 0 && !rounded.IsEven))
            rounded++;

        double mean = Math.ScaleB((double)rounded, shift - 1074);
        return sum.Sign < 0 ? -mean : mean;
    }
}