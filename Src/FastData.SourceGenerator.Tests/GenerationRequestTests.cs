namespace Genbox.FastData.SourceGenerator.Tests;

public class GenerationRequestTests
{
    public static TheoryData<Array> TypedArrays => new TheoryData<Array>
    {
        new[] { false, true },
        new[] { 'a', '\ud800', '\udfff' },
        new[] { sbyte.MinValue, sbyte.MaxValue },
        new[] { byte.MinValue, byte.MaxValue },
        new[] { short.MinValue, short.MaxValue },
        new[] { ushort.MinValue, ushort.MaxValue },
        new[] { int.MinValue, int.MaxValue },
        new[] { uint.MinValue, uint.MaxValue },
        new[] { long.MinValue, long.MaxValue },
        new[] { ulong.MinValue, ulong.MaxValue },
        new[] { float.MinValue, 1.25f, float.MaxValue },
        new[] { double.MinValue, 1.25d, double.MaxValue },
        new[] { "a\0b", "\ud800", "\ud83d\ude00" }
    };

    [Fact]
    public void Read_WrittenRequest_PreservesFloatingPointBitsAndConfiguration()
    {
        long[] bits = [long.MinValue, 0x7ff8000000000042L, 0x3ff0000000000001L];
        GenerationRequest request = new GenerationRequest
        {
            Keys = bits.Select(BitConverter.Int64BitsToDouble).ToArray(),
            ClassName = "Lookup",
            Namespace = "Example",
            StructureType = 3,
            RequiredCapability = 5,
            IgnoreCase = true,
            AnalysisLevel = 2,
            ClassVisibility = 2,
            ClassType = 3
        };

        using MemoryStream stream = new MemoryStream();
        request.Write(stream);
        stream.Position = 0;
        GenerationRequest received = GenerationRequest.Read(stream);

        Assert.Equal(bits, ((double[])received.Keys).Select(BitConverter.DoubleToInt64Bits));
        Assert.Null(received.Values);
        Assert.Equal("Lookup", received.ClassName);
        Assert.Equal("Example", received.Namespace);
        Assert.Equal(3, received.StructureType);
        Assert.Equal(5, received.RequiredCapability);
        Assert.True(received.IgnoreCase);
        Assert.Equal(2, received.AnalysisLevel);
        Assert.Equal(2, received.ClassVisibility);
        Assert.Equal(3, received.ClassType);
    }

    [Theory]
    [MemberData(nameof(TypedArrays))]
    public void Read_WrittenTypedArrays_PreservesElementTypesAndValues(Array values)
    {
        GenerationRequest request = new GenerationRequest { Keys = values, Values = values };
        using MemoryStream stream = new MemoryStream();
        request.Write(stream);
        stream.Position = 0;
        GenerationRequest received = GenerationRequest.Read(stream);

        Assert.Equal(values.GetType(), received.Keys.GetType());
        Assert.Equal(values.GetType(), received.Values!.GetType());
        Assert.Equal(values.Cast<object>(), received.Keys.Cast<object>());
        Assert.Equal(values.Cast<object>(), received.Values.Cast<object>());
    }
}