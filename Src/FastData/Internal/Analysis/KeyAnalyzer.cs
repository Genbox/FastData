using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Enums;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Internal.Analysis.Data;
using Genbox.FastData.Internal.Analysis.Properties;

namespace Genbox.FastData.Internal.Analysis;

[SuppressMessage("Major Bug", "S1244:Floating point numbers should not be tested for equality")]
internal static class KeyAnalyzer
{
    internal static NumericKeyProperties<T> GetNumericProperties<T>(ReadOnlyMemory<T> keys, CancellationToken token = default) where T : unmanaged, INumber<T>
    {
        ReadOnlySpan<T> span = keys.Span;

        if (!NumericType<T>.IsInteger)
        {
            bool hasZero = false;

            foreach (T key in span)
            {
                if (T.IsZero(key))
                {
                    hasZero = true;
                    break;
                }
            }

            DataRanges<T> floatingRanges = new DataRanges<T>(span[0], span[^1]);
            ulong floatingRange = ulong.CreateSaturating(span[^1] - span[0]);
            return new NumericKeyProperties<T>(floatingRanges, floatingRange, CalculateDensity(span.Length, floatingRange), hasZero, false, 0);
        }

        DataRanges<T> ranges = new DataRanges<T>(span.Length);
        T rangeStart = span[0];
        T previous = span[0];
        ulong mask = ulong.CreateTruncating(previous);

        for (int i = 1; i < span.Length; i++)
        {
            if ((i & 4095) == 0)
                token.ThrowIfCancellationRequested();

            T value = span[i];
            mask |= ulong.CreateTruncating(value);

            if (unchecked(ulong.CreateTruncating(value) - ulong.CreateTruncating(previous)) > 1)
            {
                ranges.Add(rangeStart, previous);
                rangeStart = value;
            }

            previous = value;
        }

        ranges.Add(rangeStart, previous);
        mask = ~mask & (ulong.MaxValue >> (64 - (Unsafe.SizeOf<T>() * 8)));
        ulong range = unchecked(ulong.CreateTruncating(ranges.Max) - ulong.CreateTruncating(ranges.Min));
        return new NumericKeyProperties<T>(ranges, range, CalculateDensity(span.Length, range), false, range == (ulong)(span.Length - 1), mask);
    }

    internal static StringKeyProperties GetStringProperties(ReadOnlySpan<string> keys, bool ignoreCase, GeneratorEncoding encoding, CancellationToken token = default)
    {
        Func<string, byte[]> getBytes = StringHelper.GetBytesFunc(encoding);
        byte NormalizeByte(byte value) => ignoreCase && value >= (byte)'A' && value <= (byte)'Z' ? (byte)(value + ('a' - 'A')) : value;

        // We need to create a length map for generators
        Dictionary<int, int> byteLengthCounts = new Dictionary<int, int>();
        int maxKeysPerLength = 0;

        // Track encoded byte lengths. All length-dependent logic (segments, delta maps,
        // hash expressions) operates on encoded bytes.
        int minByteLength = int.MaxValue;
        int maxByteLength = 0;

        bool allAscii = true;
        CharacterClass charClass = CharacterClass.Unknown;
        AsciiMap firstCharMap = new AsciiMap();
        AsciiMap lastCharMap = new AsciiMap();

        // Pre-encode all keys so we can build byte-level delta maps and track encoded lengths.
        byte[][] encodedKeys = new byte[keys.Length][];

        for (int i = 0; i < keys.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            string str = keys[i];
            byte[] bytes = getBytes(str);
            encodedKeys[i] = bytes;

            minByteLength = Math.Min(minByteLength, bytes.Length);
            maxByteLength = Math.Max(maxByteLength, bytes.Length);
            int count = ++CollectionsMarshal.GetValueRefOrAddDefault(byteLengthCounts, bytes.Length, out _);
            maxKeysPerLength = Math.Max(maxKeysPerLength, count);

            firstCharMap.Add(ignoreCase ? char.ToLowerInvariant(str[0]) : str[0]);
            lastCharMap.Add(ignoreCase ? char.ToLowerInvariant(str[^1]) : str[^1]);

            foreach (char c in str)
            {
                if (allAscii && (uint)c > '\x007f')
                    allAscii = false;

                if (char.IsLower(c))
                    charClass |= CharacterClass.Lowercase;
                else if (char.IsUpper(c))
                    charClass |= CharacterClass.Uppercase;
                else if (char.IsNumber(c))
                    charClass |= CharacterClass.Number;
                else if (char.IsSymbol(c))
                    charClass |= CharacterClass.Symbol;
                else if (char.IsWhiteSpace(c))
                    charClass |= CharacterClass.Whitespace;
            }
        }

        // The code beneath calculates entropy maps that can be used to derive high-entropy edge segments.
        // It works by XOR-ing byte values at each encoded byte position across all keys. Positions where
        // all keys have the same byte will cancel out to zero, indicating low entropy at that offset.
        // Maps are built over encoded bytes so that segment generators produce byte-accurate offsets.
        int[]? left = null;
        int[]? right = null;

        KeyValuePair<int, int>[] histogram = byteLengthCounts.ToArray();
        Array.Sort(histogram, static (left, right) => left.Key.CompareTo(right.Key));

        // Hashes use encoded bytes. Lookup ranges use the units exposed by the generator.
        int bytesPerUnit = encoding == GeneratorEncoding.Utf16CodeUnits ? sizeof(char) : 1;
        DataRanges<int> ranges = new DataRanges<int>(histogram.Length);
        int rangeStart = histogram[0].Key / bytesPerUnit;
        int previous = rangeStart;

        for (int i = 1; i < histogram.Length; i++)
        {
            int current = histogram[i].Key / bytesPerUnit;

            if (current - previous > 1)
            {
                ranges.Add(rangeStart, previous);
                rangeStart = current;
            }

            previous = current;
        }

        ranges.Add(rangeStart, previous);

        // Edge entropy tracking only makes sense when there are multiple keys, and they are long enough.
        if (keys.Length > 1 && minByteLength > 1)
        {
            //Build a forward and reverse map of merged entropy over encoded bytes.
            // We can derive edge positions from it that can be used later for high-entropy hash functions.
            left = new int[maxByteLength];
            right = new int[maxByteLength];

            foreach (byte[] bytes in encodedKeys)
            {
                token.ThrowIfCancellationRequested();
                for (int i = 0; i < bytes.Length; i++)
                {
                    byte b = NormalizeByte(bytes[i]);
                    left[i] ^= b;
                    right[i] ^= NormalizeByte(bytes[bytes.Length - 1 - i]);
                }
            }

            //Odd number of items. We need it to be even
            if (keys.Length % 2 != 0)
            {
                byte[] maxBytes = encodedKeys[0];

                for (int i = 1; i < encodedKeys.Length; i++)
                {
                    if (encodedKeys[i].Length > maxBytes.Length)
                        maxBytes = encodedKeys[i];
                }

                for (int i = 0; i < maxBytes.Length; i++)
                {
                    //For best mixing, we take the longest string
                    byte b = NormalizeByte(maxBytes[i]);
                    left[i] ^= b;
                    right[i] ^= NormalizeByte(maxBytes[maxBytes.Length - 1 - i]);

                    //We do not add to characterMap here since it does not need the duplicate
                }
            }
        }

        return new StringKeyProperties(new LengthData(histogram, maxKeysPerLength, ranges, minByteLength, maxByteLength), new DeltaData(left, right), new CharacterData(allAscii, charClass, firstCharMap, lastCharMap));
    }

    private static float CalculateDensity(int keyCount, ulong range) => keyCount / (range + 1.0f);
}