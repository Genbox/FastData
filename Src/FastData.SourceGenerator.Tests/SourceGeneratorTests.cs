using System.Globalization;
using Genbox.FastData.Library.Testing.Helpers;
using Genbox.FastData.SourceGenerator.Attributes;
using Microsoft.CodeAnalysis;

namespace Genbox.FastData.SourceGenerator.Tests;

public class SourceGeneratorTests
{
    // C# attributes are limited constants of the types included in .NET runtime.
    // For details, see https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/attributes#2224-attribute-parameter-types

    [Fact]
    public void GenericTest()
    {
        const string source = """
                              using Genbox.FastData.SourceGenerator.Attributes;

                              [assembly: FastData<string>("StaticData", ["item1", "item2", "item3"])]
                              """;

        string output = RunGenerator(source);
        Assert.Contains("StaticData", output, StringComparison.Ordinal); //It must contain the name we gave it

        //Compile the output to code and test
        Func<string, bool> func = CompilationHelper.GetDelegate<Func<string, bool>>(output, t => t[0], m => m.Single(x => x.Name == "Contains"), false);
        Assert.True(func("item1")); //It must return true for the 3 items we gave
        Assert.True(func("item2"));
        Assert.True(func("item3"));
        Assert.False(func("dontexist"));
    }

    [Fact]
    public void ValuesTest()
    {
        const string source = """
                              using Genbox.FastData.SourceGenerator.Attributes;

                              [assembly: FastDataKeyValue<string, int>("StaticData", ["item1", "item2", "item3"], [1, 2, 3])]
                              """;

        string output = RunGenerator(source);
        Assert.Contains("StaticData", output, StringComparison.Ordinal); //It must contain the name we gave it

        //Compile the output to code and test
        Func<string, bool> contains = CompilationHelper.GetDelegate<Func<string, bool>>(output, t => t[0], m => m.Single(x => x.Name == "Contains"), false);
        Assert.True(contains("item1")); //It must return true for the 3 items we gave
        Assert.True(contains("item2"));
        Assert.True(contains("item3"));
        Assert.False(contains("dontexist"));

        TryLookupDelegate tryLookup = CompilationHelper.GetDelegate<TryLookupDelegate>(output, t => t[0], m => m.Single(x => x.Name == "TryLookup"), false);
        Assert.True(tryLookup("item1", out int value) && value == 1);
        Assert.True(tryLookup("item2", out value) && value == 2);
        Assert.True(tryLookup("item3", out value) && value == 3);
        Assert.False(tryLookup("dontexist", out value));
        Assert.Equal(0, value);
    }

    [Theory]
    [InlineData(StructureType.Array)]
    [InlineData(StructureType.Conditional)]
    [InlineData(StructureType.BinarySearch)]
    [InlineData(StructureType.HashTable)]
    public async Task DataStructureTest(StructureType ds)
    {
        string source = $"""
                         using Genbox.FastData.SourceGenerator.Attributes;

                         [assembly: FastData<string>("StaticData", ["item1", "item2", "item3"], StructureType = StructureType.{ds}, AnalysisLevel = AnalysisLevel.Disabled)]
                         """;

        string output = RunGenerator(source);
        await Verify(output)
              .UseFileName($"{nameof(DataStructureTest)}-{ds}")
              .UseDirectory("Verify")
              .DisableDiff();
    }

    [Fact]
    public async Task NamespaceTest()
    {
        const string source = """
                              using Genbox.FastData.SourceGenerator.Attributes;

                              [assembly: FastData<string>("StaticData", ["item1", "item2", "item3"], Namespace = "MyNamespace", AnalysisLevel = AnalysisLevel.Disabled)]
                              """;

        string output = RunGenerator(source);
        await Verify(output)
              .UseFileName(nameof(NamespaceTest))
              .UseDirectory("Verify")
              .DisableDiff();
    }

    [Theory]
    [InlineData(ClassVisibility.Internal)]
    [InlineData(ClassVisibility.Public)]
    public async Task ClassVisibilityTest(ClassVisibility visibility)
    {
        string source = $"""
                         using Genbox.FastData.SourceGenerator.Attributes;

                         [assembly: FastData<string>("StaticData", ["item1", "item2", "item3"], ClassVisibility = ClassVisibility.{visibility}, AnalysisLevel = AnalysisLevel.Disabled)]
                         """;

        string output = RunGenerator(source);

        await Verify(output)
              .UseFileName($"{nameof(ClassVisibilityTest)}-{visibility}")
              .UseDirectory("Verify")
              .DisableDiff();
    }

    [Theory]
    [InlineData(ClassType.Static)]
    [InlineData(ClassType.Instance)]
    [InlineData(ClassType.Struct)]
    public async Task ClassTypeTest(ClassType type)
    {
        string source = $"""
                         using Genbox.FastData.SourceGenerator.Attributes;

                         [assembly: FastData<string>("StaticData", ["item1", "item2", "item3"], ClassType = ClassType.{type}, AnalysisLevel = AnalysisLevel.Disabled)]
                         """;

        string output = RunGenerator(source);

        await Verify(output)
              .UseFileName($"{nameof(ClassTypeTest)}-{type}")
              .UseDirectory("Verify")
              .DisableDiff();
    }

    [Theory]
    [InlineData(AnalysisLevel.Disabled)]
    [InlineData(AnalysisLevel.Fast)]
    [InlineData(AnalysisLevel.Balanced)]
    [InlineData(AnalysisLevel.Aggressive)]
    public void AnalysisLevelTest(AnalysisLevel al)
    {
        string source = $"""
                         using Genbox.FastData.SourceGenerator.Attributes;

                         [assembly: FastData<string>("StaticData", ["item1", "item2", "item3"], AnalysisLevel = AnalysisLevel.{al})]
                         """;

        string output = RunGenerator(source);

        Func<string, bool> contains = CompilationHelper.GetDelegate<Func<string, bool>>(output, t => t[0], m => m.Single(x => x.Name == "Contains"), false);
        Assert.True(contains("item1"));
        Assert.True(contains("item2"));
        Assert.True(contains("item3"));
        Assert.False(contains("dontexist"));
    }

    [Fact]
    public void UnsupportedValueTypeReportsDiagnostic()
    {
        const string source = """
                              using Genbox.FastData.SourceGenerator.Attributes;

                              [assembly: FastDataKeyValue<string, object>("StaticData", ["item1", "item2"], [1, 2])]
                              """;

        SourceGenHelper.RunSourceGenerator<FastDataSourceGenerator>(source, false, out _, out Diagnostic[] codeGenDiagnostics);

        Diagnostic diagnostic = Assert.Single(codeGenDiagnostics);
        Assert.Contains("does not support 'object' as value type", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private static string RunGenerator(string source)
    {
        string output = SourceGenHelper.RunSourceGenerator<FastDataSourceGenerator>(source, false, out Diagnostic[] compilerDiagnostics, out Diagnostic[] codeGenDiagnostics);
        Assert.Empty(compilerDiagnostics);
        Assert.Empty(codeGenDiagnostics);
        Assert.NotEmpty(output); //We test the source later to show diagnostics first

        return output;
    }

    private delegate bool TryLookupDelegate(string key, out int value);
}