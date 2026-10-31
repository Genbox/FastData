using System.Buffers;
using System.Diagnostics;
using System.Text;
using Genbox.FastData.Library.Analysis.Analysis.Accumulators;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis;

/// <summary>Analyzes prepared ordinal string key sets.</summary>
/// <remarks>
/// Input strings must be valid UTF-16, sorted ordinally, duplicate-free, and contain at least two values.
/// <para>
/// Analysis is one pass. All-ASCII strings are detected with the vectorized <see cref="Ascii.IsValid(ReadOnlySpan{char})" /> and counted without
/// decoding; other strings are decoded into <see cref="Rune" /> values. Ordinal sorting means the common prefix of every value is the common
/// prefix of the two endpoints. The common suffix is narrowed incrementally against the first value. Both are trimmed to scalar boundaries.
/// </para>
/// </remarks>
public static class StringAnalyzer
{
    public static StringAnalysisReport Analyze(ReadOnlyMemory<string> values, CancellationToken token = default)
    {
        ReadOnlySpan<string> span = values.Span;
        Debug.Assert(span.Length >= 2, "Analysis requires at least two sorted, unique values.");

        string min = span[0];
        string max = span[^1];
        StringCharacterStatsAccumulator characters = new StringCharacterStatsAccumulator();
        StringLengthStatsAccumulator scalarLengths = new StringLengthStatsAccumulator();
        StringLengthStatsAccumulator utf16Lengths = new StringLengthStatsAccumulator();
        StringLengthStatsAccumulator utf8Lengths = new StringLengthStatsAccumulator();
        int suffixLength = min.Length;

        for (int i = 0; i < span.Length; i++)
        {
            CancellationHelper.ThrowIfCancellationRequested(i, token);

            string value = span[i];
            int scalarLength = 0;
            long utf8Length = 0L;

            // ASCII text has one scalar and one UTF-8 byte per code unit, so only non-ASCII text needs scalar decoding.
            if (Ascii.IsValid(value))
            {
                scalarLength = value.Length;
                utf8Length = value.Length;
                characters.UpdateAscii(value);
            }
            else
            {
                ReadOnlySpan<char> remaining = value;

                while (!remaining.IsEmpty)
                {
                    OperationStatus status = Rune.DecodeFromUtf16(remaining, out Rune rune, out int charsConsumed);
                    Debug.Assert(status == OperationStatus.Done, "Input strings must contain valid UTF-16.");

                    remaining = remaining[charsConsumed..];
                    scalarLength++;
                    utf8Length += rune.Utf8SequenceLength;
                    characters.Update(rune);
                }
            }

            if (i > 0 && suffixLength > 0)
                suffixLength = GetCommonSuffixLength(min, value, suffixLength);

            utf16Lengths.Update(value.Length);
            utf8Lengths.Update(utf8Length);
            scalarLengths.Update(scalarLength);
        }

        token.ThrowIfCancellationRequested();
        int prefixLength = min.AsSpan().CommonPrefixLength(max);
        prefixLength = AlignPrefixToScalarBoundary(min, prefixLength);
        suffixLength = AlignSuffixToScalarBoundary(min, suffixLength);
        StringValueStats valueStats = new StringValueStats(min, max, span.Length);
        StringLengthStats utf16Stats = utf16Lengths.Complete();
        StringLengthStats utf8Stats = utf8Lengths.Complete();
        StringLengthStats scalarStats = scalarLengths.Complete();
        StringCharacterStats characterStats = characters.Snapshot();
        return new StringAnalysisReport(valueStats, utf16Stats, utf8Stats, scalarStats, characterStats, prefixLength, suffixLength);
    }

    private static int GetCommonSuffixLength(string first, string value, int maximumLength)
    {
        int length = Math.Min(maximumLength, value.Length);
        int matched = 0;

        while (matched < length && first[^(matched + 1)] == value[^(matched + 1)])
            matched++;

        return matched;
    }

    private static int AlignPrefixToScalarBoundary(string value, int length)
    {
        if (length > 0 && length < value.Length && char.IsHighSurrogate(value[length - 1]))
            return length - 1;

        return length;
    }

    private static int AlignSuffixToScalarBoundary(string value, int length)
    {
        int start = value.Length - length;
        if (start > 0 && start < value.Length && char.IsLowSurrogate(value[start]))
            return length - 1;

        return length;
    }
}