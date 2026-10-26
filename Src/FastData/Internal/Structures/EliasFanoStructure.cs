using System.Diagnostics;
using System.Numerics;
using Genbox.FastData.Config;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Generators.Extensions;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal.Structures;

internal sealed class EliasFanoStructure<TKey, TValue> : IStructure<TKey, TValue, EliasFanoContext>
{
    private readonly TKey _maxValue;
    private readonly TKey _minValue;
    private readonly int _skipQuantum;

    internal EliasFanoStructure(TKey minValue, TKey maxValue, int skipQuantum)
    {
        _minValue = minValue;
        _maxValue = maxValue;
        _skipQuantum = skipQuantum;
    }

    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys)
    {
        List<string> errors = [];
        TypeCode typeCode = Type.GetTypeCode(typeof(TKey));
        bool integral = typeCode.IsIntegral();

        if (!integral)
            errors.Add("Only integral keys are supported.");

        if (_skipQuantum <= 0 || (_skipQuantum & (_skipQuantum - 1)) != 0)
            errors.Add("EliasFanoSkipQuantum must be positive and a power of two.");

        ulong upperBits = 0;
        int lowerWords = 0;

        if (integral)
        {
            Func<TKey, long> convert = typeCode.GetSignedValueConverter<TKey>();
            long min = convert(_minValue);
            long max = convert(_maxValue);

            if ((typeCode == TypeCode.UInt64 && min < 0) || max < min)
                errors.Add("Only supported for ordered key ranges within Int64 bounds.");
            else
            {
                (_, _, upperBits, lowerWords) = GetLayout(keys.Length, min, max);
                if (upperBits > int.MaxValue)
                    errors.Add($"Only supported for upper-bit lengths at most {int.MaxValue}.");
            }
        }

        (string Name, long Value)[] dimensions = [];
        long overheadBytes = 0;

        if (errors.Count == 0)
        {
            long upperWords = (long)((upperBits + 63) / 64);
            long zeros = (long)upperBits - keys.Length;
            long samples = zeros == 0 ? 0 : ((zeros - 1) / _skipQuantum) + 1;
            dimensions = [("upperWords", upperWords), ("lowerWords", lowerWords), ("samples", samples)];
            overheadBytes = ((upperWords + lowerWords) * sizeof(ulong)) + (samples * sizeof(int));
        }

        return new StructureInfo(StructureCapability.Membership)
        {
            Errors = errors,
            MandatoryExits = [new ValueLessThanEarlyExit<TKey>(_minValue), new ValueGreaterThanEarlyExit<TKey>(_maxValue)],
            Dimensions = dimensions,
            OverheadBytes = overheadBytes
        };
    }

    public EliasFanoContext Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values)
    {
        Debug.Assert(!keys.IsEmpty, "EliasFanoStructure requires at least one key.");
        Debug.Assert(values.IsEmpty || values.Length == keys.Length, "EliasFanoStructure requires value count to match key count when values are present.");

        ReadOnlySpan<TKey> keysSpan = keys.Span;
        Func<TKey, long> conv = Type.GetTypeCode(typeof(TKey)).GetSignedValueConverter<TKey>();
        long max = conv(_maxValue);
        Debug.Assert(AllKeysInRange(keysSpan, conv, conv(_minValue), max), "EliasFanoStructure requires every key to be within the provided min/max range.");
        (long effectiveMinValue, int lowerBitCount, ulong upperLength, int lowerWordCount) = GetLayout(keys.Length, conv(_minValue), max);
        int upperBitLength = (int)upperLength;
        int upperWordCount = (int)((upperLength + 63) / 64);

        ulong[] upperBits = new ulong[upperWordCount];
        ulong[] lowerBits = new ulong[lowerWordCount];
        ulong lowerMask = 0;

        //Small optimization: If there are no lower bits, we can simply operate on upper bits.
        if (lowerBitCount == 0)
        {
            for (int i = 0; i < keysSpan.Length; i++)
            {
                ulong value = unchecked((ulong)conv(keysSpan[i]) - (ulong)effectiveMinValue);
                int index = (int)(value + (uint)i);
                upperBits[index >> 6] |= 1UL << (index & 63);
            }
        }
        else
        {
            lowerMask = (1UL << lowerBitCount) - 1;

            for (int i = 0; i < keysSpan.Length; i++)
            {
                ulong value = unchecked((ulong)conv(keysSpan[i]) - (ulong)effectiveMinValue);
                int index = (int)((value >> lowerBitCount) + (uint)i);
                upperBits[index >> 6] |= 1UL << (index & 63);

                long bitPosition = (long)i * lowerBitCount;
                int block = (int)(bitPosition >> 6);
                int shift = (int)(bitPosition & 63);

                ulong low = value & lowerMask;
                lowerBits[block] |= low << shift;

                if (shift + lowerBitCount > 64)
                {
                    int carry = 64 - shift;
                    lowerBits[block + 1] |= low >> carry;
                }
            }
        }

        //To index Elias-Fano, we build a quantum skip list
        int sampleRateShift = BitOperations.TrailingZeroCount((uint)_skipQuantum);
        int[] samplePositions = BuildSamples(upperBits, upperBitLength, _skipQuantum);

        return new EliasFanoContext(lowerBitCount, lowerMask, upperBits, lowerBits, upperBitLength, sampleRateShift, samplePositions, effectiveMinValue, max);
    }

    private static (long EffectiveMin, int LowerBits, ulong UpperBits, int LowerWords) GetLayout(int count, long min, long max)
    {
        long effectiveMin = Math.Min(min, 0);
        ulong normalizedMax = unchecked((ulong)max - (ulong)effectiveMin);
        ulong factor = normalizedMax / (uint)count;
        int lowerBits = factor == 0 ? 0 : BitOperations.Log2(factor);
        ulong upperBits = (uint)count + (normalizedMax >> lowerBits);
        return (effectiveMin, lowerBits, upperBits, GetLowerWordCount(count, lowerBits));
    }

    internal static int GetLowerWordCount(int count, int lowerBitCount)
    {
        Debug.Assert(count >= 0, "EliasFanoStructure requires a non-negative item count.");
        Debug.Assert(lowerBitCount is >= 0 and <= 63, "EliasFanoStructure requires a valid lower-bit count.");

        ulong bitLength = (ulong)(uint)count * (uint)lowerBitCount;
        return (int)((bitLength + 63) / 64);
    }

    private static int[] BuildSamples(ulong[] words, int bitLength, int sampleRate)
    {
        Debug.Assert(sampleRate > 0, "EliasFano samples require a positive sample rate.");
        Debug.Assert(bitLength >= 0, "EliasFano samples require a non-negative bit length.");

        if (bitLength <= 0)
            return [];

        long zeroCount = CountZeros(words, bitLength);
        if (zeroCount <= 0)
            return [];

        int sampleCount = (int)(((zeroCount - 1) / sampleRate) + 1);
        int[] samples = new int[sampleCount];
        samples[0] = 0;

        int sampleIndex = 1;
        long nextSampleRank = sampleRate;
        long seenZeros = 0;

        for (int wordIndex = 0; wordIndex < words.Length && sampleIndex < samples.Length; wordIndex++)
        {
            int validBits = GetValidBits(wordIndex, words.Length, bitLength);
            if (validBits <= 0)
                break;

            ulong validMask = validBits == 64 ? ulong.MaxValue : (1UL << validBits) - 1;
            ulong zeros = ~words[wordIndex] & validMask;

            while (zeros != 0 && sampleIndex < samples.Length)
            {
                int bit = BitOperations.TrailingZeroCount(zeros);
                seenZeros++;

                if (seenZeros - 1 == nextSampleRank)
                {
                    samples[sampleIndex++] = (wordIndex << 6) + bit;
                    nextSampleRank += sampleRate;
                }

                zeros &= zeros - 1;
            }
        }

        return samples;
    }

    private static long CountZeros(ulong[] words, int bitLength)
    {
        Debug.Assert(bitLength >= 0, "EliasFano zero counting requires a non-negative bit length.");

        long zeros = 0;

        for (int i = 0; i < words.Length; i++)
        {
            int validBits = GetValidBits(i, words.Length, bitLength);
            if (validBits <= 0)
                break;

            ulong validMask = validBits == 64 ? ulong.MaxValue : (1UL << validBits) - 1;
            ulong zerosWord = ~words[i] & validMask;
            zeros += BitOperations.PopCount(zerosWord);
        }

        return zeros;
    }

    private static int GetValidBits(int wordIndex, int wordCount, int bitLength)
    {
        Debug.Assert(wordIndex >= 0, "EliasFano valid-bit calculation requires a non-negative word index.");
        Debug.Assert(wordCount >= 0, "EliasFano valid-bit calculation requires a non-negative word count.");
        Debug.Assert(bitLength >= 0, "EliasFano valid-bit calculation requires a non-negative bit length.");

        if (wordIndex != wordCount - 1)
            return 64;

        int remainder = bitLength & 63;
        return remainder == 0 ? 64 : remainder;
    }

    private static bool AllKeysInRange(ReadOnlySpan<TKey> keys, Func<TKey, long> conv, long min, long max)
    {
        for (int i = 0; i < keys.Length; i++)
        {
            long key = conv(keys[i]);
            if (key < min || key > max)
                return false;
        }

        return true;
    }
}