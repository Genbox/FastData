using System.Globalization;
using System.Numerics;
using System.Text;
using Genbox.FastData.Library.Import.Config;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Models;
using Genbox.FastData.Library.Import.Tests.Code;
using static Genbox.FastData.Library.Import.Tests.Code.ParserResultAssertions;

namespace Genbox.FastData.Library.Import.Tests;

public class ParserTests
{
    private static readonly BigInteger SingleMaximum = ((BigInteger.One << 24) - BigInteger.One) << 104;
    private static readonly BigInteger SingleMinimumSubnormalDigits = BigInteger.Pow(5, 149);
    private static readonly BigInteger DoubleMaximum = ((BigInteger.One << 53) - BigInteger.One) << 971;
    private static readonly BigInteger DoubleMinimumSubnormalDigits = BigInteger.Pow(5, 1074);
    private static readonly ParserConfig LineLengthConfig = new ParserConfig { MaximumLineLength = 4 };
    private static readonly int[] LineLengthChunkSizes = [1, 2, 3, int.MaxValue];

    [Theory]
    [InlineData("0\n", StorageType.Byte)]
    [InlineData("-0\n", StorageType.SByte)]
    [InlineData("255\n", StorageType.Byte)]
    [InlineData("256\n", StorageType.UInt16)]
    [InlineData("-128\n", StorageType.SByte)]
    [InlineData("-129\n", StorageType.Int16)]
    [InlineData("65535\n", StorageType.UInt16)]
    [InlineData("65536\n", StorageType.UInt32)]
    [InlineData("-32768\n", StorageType.Int16)]
    [InlineData("-32769\n", StorageType.Int32)]
    [InlineData("4294967295\n", StorageType.UInt32)]
    [InlineData("4294967296\n", StorageType.UInt64)]
    [InlineData("-2147483648\n", StorageType.Int32)]
    [InlineData("-2147483649\n", StorageType.Int64)]
    [InlineData("18446744073709551615\n", StorageType.UInt64)]
    [InlineData("-9223372036854775808\n", StorageType.Int64)]
    [InlineData("00000000000000000127\n", StorageType.Byte)]
    [InlineData("+000255\n", StorageType.Byte)]
    [InlineData("-000128\n", StorageType.SByte)]
    [InlineData("-1\n200\n", StorageType.Int16)]
    [InlineData("-1\n40000\n", StorageType.Int32)]
    public void Parse_InfersNarrowestIntegerType(string contents, StorageType expected)
    {
        ParserResult result = Parse(contents);
        AssertSuccess(result, expected, contents.Count(static value => value == '\n'));
    }

    [Theory]
    [InlineData("1.0\n", StorageType.Single)]
    [InlineData("1e0\n", StorageType.Single)]
    [InlineData("1E+10\n", StorageType.Single)]
    [InlineData("-1.25e-10\n", StorageType.Single)]
    [InlineData("0e999999999999999999999\n", StorageType.Single)]
    [InlineData("1e00000000000000000000042\n", StorageType.Double)]
    [InlineData("16777217.0\n", StorageType.Double)]
    [InlineData("0.1\n", StorageType.Single)]
    [InlineData("1.500000\n", StorageType.Single)]
    [InlineData("123456.0\n", StorageType.Single)]
    [InlineData("1234567.0\n", StorageType.Double)]
    [InlineData("0.000001234567\n", StorageType.Double)]
    public void Parse_AcceptsFloatingGrammar(string contents, StorageType expected)
    {
        ParserResult result = Parse(contents);
        AssertSuccess(result, expected, 1);
    }

    [Theory]
    [InlineData("1234\n", StorageType.UInt16, 1)]
    [InlineData("1234\r\n", StorageType.UInt16, 1)]
    [InlineData("1234\r", StorageType.UInt16, 1)]
    [InlineData("12.5\n", StorageType.Single, 1)]
    [InlineData("12\r3\n", StorageType.String, 1)]
    [InlineData("123x\n", StorageType.String, 1)]
    [InlineData("abc\r\r\n", StorageType.String, 1)]
    [InlineData("1\nabcd\n", StorageType.String, 2)]
    public void Parse_AcceptsLinesAtMaximumLength(string contents, StorageType expected, long expectedPhysicalLines)
    {
        foreach (int chunkSize in LineLengthChunkSizes)
            AssertSuccess(Parse(contents, LineLengthConfig, chunkSize), expected, expectedPhysicalLines);
    }

    [Theory]
    [InlineData("12345\n", 0, 1, 0)]
    [InlineData("12\r34\n", 0, 1, 0)]
    [InlineData("1234\r5\n", 0, 1, 0)]
    [InlineData("1234\r\r\n", 0, 1, 0)]
    [InlineData("12.50\n", 0, 1, 0)]
    [InlineData("1234x\n", 0, 1, 0)]
    [InlineData("abcd\r\r\n", 0, 1, 0)]
    [InlineData("abcde", 0, 1, 0)]
    [InlineData("1\nabcde\n", 1, 2, 1)]
    [InlineData("abc\n\n12345", 2, 3, 1)]
    public void Parse_ReturnsLineTooLongForLinesAboveMaximumLength(string contents, long expectedPhysicalLines, long expectedErrorLine, long expectedValues)
    {
        foreach (int chunkSize in LineLengthChunkSizes)
            AssertFailure(Parse(contents, LineLengthConfig, chunkSize), ParserStatus.LineTooLong, expectedPhysicalLines, expectedErrorLine, expectedValues);
    }

    [Theory]
    [InlineData("1.00000001\n1.00000002\n", StorageType.Double)]
    [InlineData("3.141592653589793\n", StorageType.Double)]
    [InlineData("1.5\n16777217\n", StorageType.Double)]
    [InlineData("16777217\n1.5\n", StorageType.Double)]
    [InlineData("0.5\n1.25\n", StorageType.Single)]
    [InlineData("1.5\n1.500000\n16777216\n", StorageType.Double)]
    [InlineData("1.5\n123456\n", StorageType.Single)]
    [InlineData("123456\n1.5\n", StorageType.Single)]
    public void Parse_SelectsSingleOnlyWhenEveryValueIsSinglePrecise(string contents, StorageType expected)
    {
        foreach (int chunkSize in new[] { 1, 3, int.MaxValue })
            AssertSuccess(Parse(contents, chunkSize: chunkSize), expected, contents.Count(static value => value == '\n'));
    }

    [Theory]
    [InlineData("1.5\n99999999999999999999999\n", StorageType.Double)]
    [InlineData("99999999999999999999999\n1.5\n", StorageType.Double)]
    [InlineData("99999999999999999999999\n1\n2\n1.5\n3\n", StorageType.Double)]
    [InlineData("-1\n18446744073709551615\n0.5\n", StorageType.Double)]
    [InlineData("0.5\n-1\n18446744073709551615\n", StorageType.Double)]
    public void Parse_AcceptsOutOfRangeIntegersInFloatingPointFilesInAnyOrder(string contents, StorageType expected)
    {
        foreach (int chunkSize in new[] { 1, 3, int.MaxValue })
            AssertSuccess(Parse(contents, chunkSize: chunkSize), expected, contents.Count(static value => value == '\n'));
    }

    [Theory]
    [InlineData("99999999999999999999999\n", 1, 1)]
    [InlineData("1\n99999999999999999999999\n", 2, 2)]
    [InlineData("1\n99999999999999999999999\n2\n18446744073709551616\n", 2, 4)]
    [InlineData("-1\n18446744073709551615\n", 2, 2)]
    public void Parse_ReturnsIntegerOutOfRangeAtFirstOffendingLineWithoutFloatingPointSyntax(string contents, long expectedErrorLine, long expectedLines)
    {
        foreach (int chunkSize in new[] { 1, 3, int.MaxValue })
            AssertFailure(Parse(contents, chunkSize: chunkSize), ParserStatus.IntegerOutOfRange, expectedLines, expectedErrorLine);
    }

    [Fact]
    public void Parse_ReportsFloatingPointOutOfRangeAfterEarlierOutOfRangeInteger() =>
        AssertFailure(Parse("99999999999999999999999\n1e999\n"), ParserStatus.FloatingPointOutOfRange, 2, 2);

    public static TheoryData<string, StorageType> FloatingPointBoundaryPairs() => new TheoryData<string, StorageType>
    {
        // The exact boundary values carry far more than 6 digits, so even values inside the Single range need Double.
        { $"{Format(SingleMaximum)}.0\n{Format(SingleMinimumSubnormalDigits)}e-149\n", StorageType.Double },
        { $"{Format(SingleMaximum + BigInteger.One)}.0\n{Format(SingleMinimumSubnormalDigits - BigInteger.One)}e-149\n", StorageType.Double },
        { $"{Format(DoubleMaximum)}.0\n{Format(DoubleMinimumSubnormalDigits)}e-1074\n", StorageType.Double }
    };

    [Theory]
    [MemberData(nameof(FloatingPointBoundaryPairs))]
    public void Parse_ClassifiesFloatingPointBoundaryPairs(string contents, StorageType expectedType) => AssertSuccess(Parse(contents), expectedType, 2);

    [Theory]
    [InlineData("", 0)]
    [InlineData("\n\r\n\r", 3)]
    public void Parse_ReturnsEmptyInputForDocumentsWithoutValues(string contents, long expectedPhysicalLines) =>
        AssertFailure(Parse(contents), ParserStatus.EmptyInput, expectedPhysicalLines, 0, 0);

    [Theory]
    [InlineData("e1\n")]
    [InlineData("1.2.3\n")]
    [InlineData("1e2e3\n")]
    [InlineData("+-1\n")]
    [InlineData("--1\n")]
    [InlineData("1-2\n")]
    [InlineData("NaN\n")]
    [InlineData("Infinity\n")]
    [InlineData("1,000\n")]
    [InlineData("1 \n")]
    [InlineData(".5\n")]
    [InlineData("1.e2\n")]
    [InlineData("1e+\n")]
    public void Parse_ClassifiesInvalidAsciiNumericGrammarAsString(string contents)
    {
        ParserResult result = Parse(contents);
        AssertSuccess(result, StorageType.String, 1);
    }

    [Theory]
    [InlineData("plain text\n", 1, 1)]
    [InlineData("1\nplain text\n2", 3, 3)]
    [InlineData("caf\u00e9\r\n\u6771\u4eac\n", 2, 2)]
    [InlineData("\n\u03b2eta\r\n\r\nlast", 4, 2)]
    [InlineData("text\n18446744073709551616\n", 2, 2)]
    [InlineData("1\ntext\n1e999\n", 3, 3)]
    [InlineData("18446744073709551616x\n", 1, 1)]
    [InlineData("1\n+", 2, 2)]
    [InlineData("1e\r", 1, 1)]
    public void Parse_ClassifiesTextDocumentsAsString(string contents, long expectedPhysicalLines, long expectedValues)
    {
        ParserResult result = Parse(contents);
        AssertSuccess(result, StorageType.String, expectedPhysicalLines, expectedValues);
    }

    [Theory]
    [InlineData("-128\n0\n127", StorageType.SByte)]
    [InlineData("+128\r\n255\n", StorageType.Byte)]
    [InlineData("-129\n256\n", StorageType.Int16)]
    [InlineData("+32768\n65535\n", StorageType.UInt16)]
    [InlineData("-32769\n65536\n", StorageType.Int32)]
    [InlineData("+2147483648\n4294967295\n", StorageType.UInt32)]
    [InlineData("-2147483649\n4294967296\n", StorageType.Int64)]
    [InlineData("+9223372036854775808\n18446744073709551615\n", StorageType.UInt64)]
    [InlineData("-1.25e-10\n0.5\n1E+10\n", StorageType.Single)]
    [InlineData("1e100\n-2.5E-100\n", StorageType.Double)]
    public async Task Parse_SuccessfulInvariantScanLoadsEveryValueWithSelectedType(string contents, StorageType expectedType)
    {
        byte[] data = Encoding.ASCII.GetBytes(contents);
        ParserResult scan = Parse(data, chunkSize: 3);

        Assert.Equal(ParserStatus.Success, scan.Status);
        Assert.Equal(expectedType, scan.StorageType);

        await (expectedType switch
        {
            StorageType.SByte => AssertLoadsAsync<sbyte>(data, scan),
            StorageType.Byte => AssertLoadsAsync<byte>(data, scan),
            StorageType.Int16 => AssertLoadsAsync<short>(data, scan),
            StorageType.UInt16 => AssertLoadsAsync<ushort>(data, scan),
            StorageType.Int32 => AssertLoadsAsync<int>(data, scan),
            StorageType.UInt32 => AssertLoadsAsync<uint>(data, scan),
            StorageType.Int64 => AssertLoadsAsync<long>(data, scan),
            StorageType.UInt64 => AssertLoadsAsync<ulong>(data, scan),
            StorageType.Single => AssertLoadsAsync<float>(data, scan),
            StorageType.Double => AssertLoadsAsync<double>(data, scan),
            _ => throw new InvalidOperationException($"Unexpected selected storage type {expectedType}.")
        });
    }

    [Fact]
    public void Parse_IntegerClassificationMatchesPrimitiveParserContract()
    {
        Random random = new Random(0x1a2b3c);

        for (int iteration = 0; iteration < 128; iteration++)
        {
            int count = random.Next(1, 12);
            string[] values = new string[count];

            for (int i = 0; i < values.Length; i++)
            {
                byte[] magnitudeBytes = new byte[random.Next(1, 11)];
                random.NextBytes(magnitudeBytes);
                BigInteger value = new BigInteger(magnitudeBytes, true);

                if (random.Next(2) == 0)
                    value = -value;

                string sign = value.Sign >= 0 && random.Next(3) == 0 ? "+" : string.Empty;
                string magnitude = BigInteger.Abs(value).ToString(CultureInfo.InvariantCulture);
                string zeros = new string('0', random.Next(0, 6));
                values[i] = value.Sign < 0 ? $"-{zeros}{magnitude}" : $"{sign}{zeros}{magnitude}";
            }

            string contents = string.Join('\n', values) + '\n';
            StorageType expected = GetExpectedIntegerType(values);
            ParserResult result = Parse(Encoding.UTF8.GetBytes(contents));

            if (expected == StorageType.None)
                Assert.Equal(ParserStatus.IntegerOutOfRange, result.Status);
            else
                Assert.Equal(expected, result.StorageType);
        }
    }

    [Fact]
    public void Parse_FloatingClassificationMatchesExactBigIntegerOracle()
    {
        Random random = new Random(0x71f10a7);

        for (int iteration = 0; iteration < 256; iteration++)
        {
            int digitCount = random.Next(2, 97);
            char[] digitCharacters = new char[digitCount];
            digitCharacters[0] = iteration % 16 == 0 ? '0' : (char)('1' + random.Next(9));

            for (int i = 1; i < digitCharacters.Length; i++)
                digitCharacters[i] = (char)('0' + random.Next(10));

            string digits = new string(digitCharacters);
            int decimalIndex = random.Next(1, digits.Length);
            int explicitExponent = random.Next(-1200, 401);
            string token = $"{digits[..decimalIndex]}.{digits[decimalIndex..]}e{explicitExponent.ToString(CultureInfo.InvariantCulture)}\n";
            BigInteger significand = BigInteger.Parse(digits, CultureInfo.InvariantCulture);
            int decimalPower = explicitExponent - (digits.Length - decimalIndex);
            bool fitsSingle = FitsExactRange(significand, decimalPower, SingleMaximum, SingleMinimumSubnormalDigits, 149);
            bool fitsDouble = FitsExactRange(significand, decimalPower, DoubleMaximum, DoubleMinimumSubnormalDigits, 1074);
            ParserResult result = Parse(Encoding.ASCII.GetBytes(token));

            if (fitsSingle && HasAtMostSingleDigits(digits))
                AssertSuccess(result, StorageType.Single, 1);
            else if (fitsDouble || fitsSingle)
                AssertSuccess(result, StorageType.Double, 1);
            else
                AssertFailure(result, ParserStatus.FloatingPointOutOfRange, 1, 1);
        }
    }

    private static ParserResult Parse(string contents, ParserConfig? config = null, int chunkSize = int.MaxValue) =>
        Parse(Encoding.UTF8.GetBytes(contents), config, chunkSize);

    private static ParserResult Parse(byte[] contents, ParserConfig? config = null, int chunkSize = int.MaxValue) =>
        ParserTestHelper.Parse(contents, config, chunkSize);

    private static StorageType GetExpectedIntegerType(string[] values)
    {
        (StorageType Signed, StorageType Unsigned)[] widths =
        [
            (StorageType.SByte, StorageType.Byte),
            (StorageType.Int16, StorageType.UInt16),
            (StorageType.Int32, StorageType.UInt32),
            (StorageType.Int64, StorageType.UInt64)
        ];
        bool requiresSignedStorage = false;

        for (int i = 0; i < values.Length; i++)
            requiresSignedStorage |= values[i][0] == '-';

        // Equal-width candidates prefer unsigned storage, so unsigned is tried first when no value is negative.
        foreach ((StorageType signed, StorageType unsigned) in widths)
        {
            if (!requiresSignedStorage && AllValuesFit(values, unsigned))
                return unsigned;

            if (AllValuesFit(values, signed))
                return signed;
        }

        return StorageType.None;
    }

    private static bool HasAtMostSingleDigits(string digits) => digits.Trim('0').Length <= 6;

    private static bool FitsExactRange(BigInteger significand, int decimalPower, BigInteger maximum, BigInteger minimumDigits, int minimumScale)
    {
        if (significand.IsZero)
            return true;

        bool fitsMaximum = decimalPower >= 0
            ? significand * BigInteger.Pow(10, decimalPower) <= maximum
            : significand <= maximum * BigInteger.Pow(10, -decimalPower);

        if (!fitsMaximum)
            return false;

        int minimumPower = decimalPower + minimumScale;
        return minimumPower >= 0
            ? significand * BigInteger.Pow(10, minimumPower) >= minimumDigits
            : significand >= minimumDigits * BigInteger.Pow(10, -minimumPower);
    }

    private static bool AllValuesFit(string[] values, StorageType type)
    {
        for (int i = 0; i < values.Length; i++)
        {
            if (!TryParse(values[i], type))
                return false;
        }

        return true;
    }

    private static bool TryParse(string value, StorageType type) => type switch
    {
        StorageType.SByte => sbyte.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        StorageType.Byte => byte.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        StorageType.Int16 => short.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        StorageType.UInt16 => ushort.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        StorageType.Int32 => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        StorageType.UInt32 => uint.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        StorageType.Int64 => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        StorageType.UInt64 => ulong.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        _ => false
    };

    private static async Task AssertLoadsAsync<T>(byte[] contents, ParserResult scan)
    {
        await using MemoryStream stream = new MemoryStream(contents, false);
        List<T> values = [];
        DataLoaderResult load = await DataLoader.ReadLinesAsync(stream, (line, lineNumber) => values.Add(ValueParser.Parse<T>(line, lineNumber)), new DataLoaderConfig(), TestContext.Current.CancellationToken);

        Assert.Equal(scan.PhysicalLineCount, load.PhysicalLineCount);
        Assert.Equal(scan.ValueCount, load.ValueCount);
        Assert.Equal(scan.ValueCount, values.Count);
    }

    private static string Format(BigInteger value) => value.ToString(CultureInfo.InvariantCulture);
}