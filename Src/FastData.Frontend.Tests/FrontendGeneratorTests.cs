using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Config;
using Genbox.FastData.Generator.CSharp;

namespace Genbox.FastData.Frontend.Tests;

public class FrontendGeneratorTests
{
    private static readonly CSharpCodeGenerator Generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup"));

    [Fact]
    public void Generate_ByteAndSByteKeys_DispatchesOnExactType()
    {
        // The runtime treats byte[] as sbyte[] in type tests, so a pattern-based dispatch would pick the wrong overload.
        string byteSource = FrontendGenerator.Generate(new byte[] { 1, 2, 3 }, null, new NumericDataConfig(), Generator);
        string sbyteSource = FrontendGenerator.Generate(new sbyte[] { 1, 2, 3 }, null, new NumericDataConfig(), Generator);

        Assert.DoesNotContain("sbyte", byteSource, StringComparison.Ordinal);
        Assert.Contains("sbyte", sbyteSource, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_ConfigForOtherKeyKind_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => FrontendGenerator.Generate(new[] { "a", "b" }, null, new NumericDataConfig(), Generator));
        Assert.Throws<ArgumentException>(() => FrontendGenerator.Generate(new[] { 1, 2 }, null, new StringDataConfig(), Generator));
    }

    [Fact]
    [SuppressMessage("Performance", "CA1814:Prefer jagged arrays over multidimensional", Justification = "The test passes multidimensional arrays on purpose.")]
    public void Generate_MultiDimensionalArray_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => FrontendGenerator.Generate(new int[2, 2], null, new NumericDataConfig(), Generator));
        Assert.Throws<ArgumentException>(() => FrontendGenerator.Generate(new[] { 1, 2 }, new int[1, 2], new NumericDataConfig(), Generator));
    }

    [Fact]
    public void Generate_UnsupportedElementType_ThrowsNotSupportedException()
    {
        Assert.Throws<NotSupportedException>(() => FrontendGenerator.Generate(new[] { 1m, 2m }, null, new NumericDataConfig(), Generator));
        Assert.Throws<NotSupportedException>(() => FrontendGenerator.Generate(new[] { 1, 2 }, new object[] { 1, 2 }, new NumericDataConfig(), Generator));
        Assert.Throws<NotSupportedException>(() => FrontendGenerator.Generate(new[] { DayOfWeek.Monday, DayOfWeek.Friday }, null, new NumericDataConfig(), Generator));
        Assert.Throws<NotSupportedException>(() => FrontendGenerator.Generate(new[] { 1, 2 }, new[] { DayOfWeek.Monday, DayOfWeek.Friday }, new NumericDataConfig(), Generator));
    }

    [Fact]
    public void Generate_NumericKeysWithStringValues_EmitsValues()
    {
        string source = FrontendGenerator.Generate(new[] { 1L, 5L, 9L }, new[] { "one", "five", "nine" }, new NumericDataConfig(), Generator);

        Assert.Contains("\"five\"", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_StringKeysWithBooleanValues_EmitsBooleanValueType()
    {
        string source = FrontendGenerator.Generate(new[] { "a", "bb", "ccc" }, new[] { true, false, true }, new StringDataConfig(), Generator);

        Assert.Contains("bool", source, StringComparison.Ordinal);
    }
}