using Genbox.FastData.Generator.Helpers;

namespace Genbox.FastData.Generator.Tests;

public class IntegralTypeReducerTests
{
    public static TheoryData<Type, object, object, Type> GetCompositeCases() => new TheoryData<Type, object, object, Type>
    {
        { typeof(short), (short)-128, (short)127, typeof(sbyte) },
        { typeof(int), int.MinValue, int.MaxValue, typeof(int) },
        { typeof(ushort), (ushort)0, (ushort)255, typeof(byte) },
        { typeof(uint), 256U, 65_535U, typeof(ushort) },
        { typeof(char), (char)0, (char)255, typeof(byte) }
    };

    [Fact]
    public void GetSmallestNonNegativeStorageType_MismatchedElementType_ThrowsArgumentException() => Assert.Throws<ArgumentException>(() => IntegralTypeReducer.GetSmallestNonNegativeStorageType(typeof(int), new long[] { 0, 1 }));

    [Fact]
    public void GetSmallestNonNegativeStorageType_EmptyArray_ReturnsSourceType() => Assert.Equal(typeof(long), IntegralTypeReducer.GetSmallestNonNegativeStorageType(typeof(long), Array.Empty<long>()));

    [Theory]
    [InlineData(sbyte.MinValue, sbyte.MaxValue, typeof(sbyte))]
    [InlineData(-129L, sbyte.MaxValue, typeof(short))]
    [InlineData(sbyte.MinValue, 128L, typeof(short))]
    [InlineData(short.MinValue, short.MaxValue, typeof(short))]
    [InlineData(short.MinValue - 1L, short.MaxValue, typeof(int))]
    [InlineData(short.MinValue, short.MaxValue + 1L, typeof(int))]
    [InlineData(int.MinValue, int.MaxValue, typeof(int))]
    [InlineData(int.MinValue - 1L, int.MaxValue, typeof(long))]
    [InlineData(int.MinValue, int.MaxValue + 1L, typeof(long))]
    [InlineData(long.MinValue, long.MaxValue, typeof(long))]
    public void GetSmallestSignedStorageType_BoundaryValues_ReturnsNarrowestType(long minValue, long maxValue, Type expected) => Assert.Equal(expected, IntegralTypeReducer.GetSmallestSignedStorageType(minValue, maxValue));

    [Theory]
    [MemberData(nameof(GetCompositeCases))]
    public void GetSmallestStorageType_SupportedSourceType_ReturnsSmallestTypeWithSameSignedness(Type sourceType, object minValue, object maxValue, Type expected) => Assert.Equal(expected, IntegralTypeReducer.GetSmallestStorageType(sourceType, minValue, maxValue));

    [Theory]
    [InlineData(typeof(float))]
    [InlineData(typeof(string))]
    [InlineData(typeof(bool))]
    [InlineData(typeof(SampleEnum))]
    [InlineData(typeof(nint))]
    public void GetSmallestStorageType_UnsupportedSourceType_ThrowsArgumentException(Type sourceType) => Assert.Throws<ArgumentException>(() => IntegralTypeReducer.GetSmallestStorageType(sourceType, 0, 1));

    [Fact]
    public void GetSmallestStorageType_MismatchedBoxedTypes_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => IntegralTypeReducer.GetSmallestStorageType(typeof(int), (short)0, 1));
        Assert.Throws<ArgumentException>(() => IntegralTypeReducer.GetSmallestStorageType(typeof(int), 0, 1L));
    }

    [Theory]
    [InlineData(0UL, typeof(byte))]
    [InlineData(byte.MaxValue, typeof(byte))]
    [InlineData(byte.MaxValue + 1UL, typeof(ushort))]
    [InlineData(ushort.MaxValue, typeof(ushort))]
    [InlineData(ushort.MaxValue + 1UL, typeof(uint))]
    [InlineData(uint.MaxValue, typeof(uint))]
    [InlineData(uint.MaxValue + 1UL, typeof(ulong))]
    [InlineData(ulong.MaxValue, typeof(ulong))]
    public void GetSmallestUnsignedStorageType_BoundaryValues_ReturnsNarrowestType(ulong maxValue, Type expected) => Assert.Equal(expected, IntegralTypeReducer.GetSmallestUnsignedStorageType(maxValue));

    [Fact]
    public void GetSmallestNonNegativeStorageType_NegativeValue_ReturnsSourceType() => Assert.Equal(typeof(int), IntegralTypeReducer.GetSmallestNonNegativeStorageType(typeof(int), new[] { 0, -1 }));

    [Fact]
    public void GetSmallestNonNegativeStorageType_NonNegativeSignedArray_ReturnsUnsignedType()
    {
        int[] values = [0, 255];

        Assert.Equal(typeof(byte), IntegralTypeReducer.GetSmallestNonNegativeStorageType(typeof(int), values));
    }

    [Fact]
    public void GetSmallestNonNegativeStorageType_NullArray_ThrowsArgumentNullException() => Assert.Throws<ArgumentNullException>(() => IntegralTypeReducer.GetSmallestNonNegativeStorageType(typeof(int), null!));

    [Fact]
    public void GetSmallestStorageType_ReversedInterval_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => IntegralTypeReducer.GetSmallestSignedStorageType(1, 0));
        Assert.Throws<ArgumentException>(() => IntegralTypeReducer.GetSmallestStorageType(typeof(ulong), 1UL, 0UL));
    }

    [Fact]
    public void GetSmallestNonNegativeStorageType_UnsignedArray_ReturnsNarrowestUnsignedType()
    {
        Assert.Equal(typeof(byte), IntegralTypeReducer.GetSmallestNonNegativeStorageType(typeof(uint), new uint[] { 0, 255 }));
        Assert.Equal(typeof(ushort), IntegralTypeReducer.GetSmallestNonNegativeStorageType(typeof(ulong), new ulong[] { 256, 65_535 }));
        Assert.Equal(typeof(byte), IntegralTypeReducer.GetSmallestNonNegativeStorageType(typeof(char), new[] { (char)0, (char)255 }));
    }

    private enum SampleEnum {}
}