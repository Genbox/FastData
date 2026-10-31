using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Reports;

/// <summary>Ordinal analysis of a prepared string key set.</summary>
/// <param name="Values">Ordinal endpoint and count statistics for the unique values.</param>
/// <param name="Utf16CodeUnits">Per-value UTF-16 code-unit length statistics.</param>
/// <param name="Utf8Bytes">Per-value UTF-8 byte-length statistics.</param>
/// <param name="UnicodeScalars">Per-value Unicode scalar-length statistics.</param>
/// <param name="Characters">Unicode scalar category statistics over all values.</param>
/// <param name="CommonPrefixUtf16CodeUnits">The scalar-safe common prefix length in UTF-16 code units.</param>
/// <param name="CommonSuffixUtf16CodeUnits">The scalar-safe common suffix length in UTF-16 code units.</param>
public sealed record StringAnalysisReport(StringValueStats Values, StringLengthStats Utf16CodeUnits, StringLengthStats Utf8Bytes, StringLengthStats UnicodeScalars, StringCharacterStats Characters, int CommonPrefixUtf16CodeUnits, int CommonSuffixUtf16CodeUnits);