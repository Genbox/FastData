using System.Buffers;
using System.Text;

namespace Genbox.FastData.Library.Import.Tests;

public class ValueParserTests
{
    [Theory]
    [InlineData("a", 'a')]
    [InlineData("é", 'é')]
    [InlineData("東", '東')]
    [InlineData("\0", '\0')]
    public void Parse_Character_ReturnsChar(string input, char expected) => AssertParses(input, expected);

    [Theory]
    [InlineData("1.5", 1.5d)]
    [InlineData("-2.25e2", -225.0d)]
    [InlineData("3E-3", 0.003d)]
    public void Parse_FloatingPointText_ReturnsValue(string input, double expected) => AssertParses(input, expected);

    [Theory]
    [InlineData("-128", sbyte.MinValue)]
    [InlineData("255", byte.MaxValue)]
    [InlineData("-32768", short.MinValue)]
    [InlineData("65535", ushort.MaxValue)]
    [InlineData("-2147483648", int.MinValue)]
    [InlineData("4294967295", uint.MaxValue)]
    [InlineData("-9223372036854775808", long.MinValue)]
    [InlineData("18446744073709551615", ulong.MaxValue)]
    public void Parse_IntegerText_ReturnsValue<T>(string input, T expected) => AssertParses(input, expected);

    [Fact]
    public void Parse_MultiSegmentSequence_ReturnsValue()
    {
        BufferSegment first = new BufferSegment("123"u8.ToArray());
        BufferSegment last = first.Append("456"u8.ToArray());
        ReadOnlySequence<byte> sequence = new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);

        int value = ValueParser.Parse<int>(sequence, 1);

        Assert.Equal(123456, value);
    }

    [Fact]
    public void Parse_UnicodeText_ReturnsString() => AssertParses("alpha 😀", "alpha 😀");

    private static void AssertParses<T>(string input, T expected) => Assert.Equal(expected, Parse<T>(input, 1));

    private static T Parse<T>(string input, long lineNumber)
    {
        ReadOnlySequence<byte> sequence = new ReadOnlySequence<byte>(Encoding.UTF8.GetBytes(input));
        return ValueParser.Parse<T>(sequence, lineNumber);
    }

    private sealed class BufferSegment : ReadOnlySequenceSegment<byte>
    {
        internal BufferSegment(ReadOnlyMemory<byte> memory)
        {
            Memory = memory;
        }

        internal BufferSegment Append(ReadOnlyMemory<byte> memory)
        {
            BufferSegment segment = new BufferSegment(memory) { RunningIndex = RunningIndex + Memory.Length };
            Next = segment;
            return segment;
        }
    }
}