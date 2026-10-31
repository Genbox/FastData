using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Library.Import.Internal;

internal static class RangeClassifier
{
    private const int SingleMaximumScientificExponent = 38;
    private const int SingleMinimumScientificExponent = -45;
    private const int DoubleMaximumScientificExponent = 308;
    private const int DoubleMinimumScientificExponent = -324;
    private static ReadOnlySpan<byte> SingleMaximumDigits => "340282346638528859811704183484516925440"u8;
    private static ReadOnlySpan<byte> DoubleMaximumDigits => "179769313486231570814527423731704356798070567525844996598917476803157260780028538760589558632766878171540458953514382464234321326889464182768467546703537516986049910576551282076245490090389328944075868508455133942304583236903222948165808559332123348274797826204144723168738177180919299881250404026184124858368"u8;
    private static ReadOnlySpan<byte> SingleMinimumSubnormalDigits => "140129846432481707092372958328991613128026194187651577175706828388979108268586060148663818836212158203125"u8;
    private static ReadOnlySpan<byte> DoubleMinimumSubnormalDigits => "4940656458412465441765687928682213723650598026143247644255856825006755072702087518652998363616359923797965646954457177309266567103559397963987747960107818781263007131903114045278458171678489821036887186360569987307230500063874091535649843873124733972731696151400317153853980741262385655911710266585566867681870395603106249319452715914924553293054565444011274801297099995419319894090804165633245247571478690147267801593552386115501348035264934720193790268107107491703332226844753335720832431936092382893458368060106011506169809753078342277318329247904982524730776375927247874656084778203734469699533647017972677717585125660551199131504891101451037862738167250955837389733598993664809941164205702637090279242767544565229087538682506419718265533447265625"u8;

    internal static int FloatingBoundaryPrefixCapacity => DoubleMinimumSubnormalDigits.Length;

    // Decimal length usually determines the width; only values on a width boundary need lexical comparison.
    internal static IntegerWidth GetRequiredSignedWidth(ReadOnlySpan<byte> digits, int digitCount, bool negative)
    {
        IntegerWidth candidate = LowerBoundFromLength(digitCount, 19);
        if (candidate == IntegerWidth.OutOfRange)
            return candidate;

        ReadOnlySpan<byte> limit = negative ? SignedNegativeMagnitudeLimit(candidate) : SignedPositiveLimit(candidate);
        return RoundUpAtBoundary(digits, digitCount, candidate, limit);
    }

    internal static IntegerWidth GetRequiredUnsignedWidth(ReadOnlySpan<byte> digits, int digitCount)
    {
        IntegerWidth candidate = LowerBoundFromLength(digitCount, 20);
        return candidate == IntegerWidth.OutOfRange ? candidate : RoundUpAtBoundary(digits, digitCount, candidate, UnsignedLimit(candidate));
    }

    // For nonnegative values, unsigned storage always needs the same or fewer bits than signed storage.
    internal static StorageType SelectIntegerType(IntegerWidth signedWidth, IntegerWidth unsignedWidth, bool requiresSignedStorage) =>
        requiresSignedStorage ? MapSigned(signedWidth) : MapUnsigned(unsignedWidth);

    internal static bool HasCommonIntegerType(IntegerWidth signedWidth, IntegerWidth unsignedWidth, bool requiresSignedStorage) =>
        requiresSignedStorage
            ? signedWidth != IntegerWidth.OutOfRange
            : signedWidth != IntegerWidth.OutOfRange || unsignedWidth != IntegerWidth.OutOfRange;

    // Move the decimal point conceptually instead of parsing the token. This yields the normalized
    // scientific exponent while MaximumLineLength and exponent saturation keep the arithmetic bounded.
    internal static long GetScientificExponent(int significantDigitCount, int fractionDigitCount, bool exponentNegative, long exponentMagnitude) =>
        (((exponentNegative ? -exponentMagnitude : exponentMagnitude) - fractionDigitCount) + significantDigitCount) - 1;

    internal static bool FitsSingleRange(ReadOnlySpan<byte> prefix, int meaningfulDigitCount, long scientificExponent) => FitsFloatingPointRange(prefix, meaningfulDigitCount, scientificExponent, SingleMaximumDigits, SingleMaximumScientificExponent, SingleMinimumSubnormalDigits, SingleMinimumScientificExponent);
    internal static bool FitsDoubleRange(ReadOnlySpan<byte> prefix, int meaningfulDigitCount, long scientificExponent) => FitsFloatingPointRange(prefix, meaningfulDigitCount, scientificExponent, DoubleMaximumDigits, DoubleMaximumScientificExponent, DoubleMinimumSubnormalDigits, DoubleMinimumScientificExponent);

    private static bool FitsFloatingPointRange(ReadOnlySpan<byte> prefix, int meaningfulDigitCount, long scientificExponent, ReadOnlySpan<byte> maximumDigits, int maximumScientificExponent, ReadOnlySpan<byte> minimumDigits, int minimumScientificExponent)
    {
        if (scientificExponent > maximumScientificExponent)
            return false;

        if (scientificExponent == maximumScientificExponent &&
            CompareNormalizedSignificand(prefix, meaningfulDigitCount, maximumDigits) > 0)
            return false;

        if (scientificExponent < minimumScientificExponent)
            return false;

        return scientificExponent != minimumScientificExponent || CompareNormalizedSignificand(prefix, meaningfulDigitCount, minimumDigits) >= 0;
    }

    private static int CompareNormalizedSignificand(ReadOnlySpan<byte> prefix, int meaningfulLength, ReadOnlySpan<byte> boundary)
    {
        // Both operands are normalized digit strings at the same scientific exponent. The retained prefix covers
        // min(meaningfulLength, boundary.Length); token positions after meaningfulLength are known zeroes.
        int commonLength = Math.Min(meaningfulLength, boundary.Length);
        int comparison = prefix[..commonLength].SequenceCompareTo(boundary[..commonLength]);

        if (comparison != 0)
            return comparison;

        if (meaningfulLength == boundary.Length)
            return 0;

        if (meaningfulLength > boundary.Length)
            return 1;

        return boundary[meaningfulLength..].IndexOfAnyExcept((byte)'0') < 0 ? 0 : -1;
    }

    private static IntegerWidth LowerBoundFromLength(int digitCount, int maximum64BitDigits) => digitCount switch
    {
        <= 3 => IntegerWidth.Bits8,
        <= 5 => IntegerWidth.Bits16,
        <= 10 => IntegerWidth.Bits32,
        _ when digitCount <= maximum64BitDigits => IntegerWidth.Bits64,
        _ => IntegerWidth.OutOfRange
    };

    private static IntegerWidth RoundUpAtBoundary(ReadOnlySpan<byte> digits, int digitCount, IntegerWidth candidate, ReadOnlySpan<byte> limit)
    {
        if (digitCount < limit.Length || (digitCount == limit.Length && digits[..digitCount].SequenceCompareTo(limit) <= 0))
            return candidate;

        return candidate == IntegerWidth.Bits64 ? IntegerWidth.OutOfRange : candidate + 1;
    }

    private static StorageType MapSigned(IntegerWidth width) => width switch
    {
        IntegerWidth.Bits8 => StorageType.SByte,
        IntegerWidth.Bits16 => StorageType.Int16,
        IntegerWidth.Bits32 => StorageType.Int32,
        IntegerWidth.Bits64 => StorageType.Int64,
        _ => StorageType.None
    };

    private static StorageType MapUnsigned(IntegerWidth width) => width switch
    {
        IntegerWidth.Bits8 => StorageType.Byte,
        IntegerWidth.Bits16 => StorageType.UInt16,
        IntegerWidth.Bits32 => StorageType.UInt32,
        IntegerWidth.Bits64 => StorageType.UInt64,
        _ => StorageType.None
    };

    private static ReadOnlySpan<byte> SignedPositiveLimit(IntegerWidth width) => width switch
    {
        IntegerWidth.Bits8 => "127"u8,
        IntegerWidth.Bits16 => "32767"u8,
        IntegerWidth.Bits32 => "2147483647"u8,
        IntegerWidth.Bits64 => "9223372036854775807"u8,
        _ => throw new ArgumentOutOfRangeException(nameof(width))
    };

    private static ReadOnlySpan<byte> SignedNegativeMagnitudeLimit(IntegerWidth width) => width switch
    {
        IntegerWidth.Bits8 => "128"u8,
        IntegerWidth.Bits16 => "32768"u8,
        IntegerWidth.Bits32 => "2147483648"u8,
        IntegerWidth.Bits64 => "9223372036854775808"u8,
        _ => throw new ArgumentOutOfRangeException(nameof(width))
    };

    private static ReadOnlySpan<byte> UnsignedLimit(IntegerWidth width) => width switch
    {
        IntegerWidth.Bits8 => "255"u8,
        IntegerWidth.Bits16 => "65535"u8,
        IntegerWidth.Bits32 => "4294967295"u8,
        IntegerWidth.Bits64 => "18446744073709551615"u8,
        _ => throw new ArgumentOutOfRangeException(nameof(width))
    };
}