using System.Collections.Immutable;
using System.Globalization;
using Genbox.FastData.Library.Testing.Helpers;
using Genbox.FastData.SourceGenerator.Attributes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Genbox.FastData.SourceGenerator.Tests;

public class SourceGeneratorTests
{
    [Theory]
    [InlineData(AnalysisLevel.Disabled)]
    [InlineData(AnalysisLevel.Fast)]
    [InlineData(AnalysisLevel.Balanced)]
    [InlineData(AnalysisLevel.Aggressive)]
    public void Generate_AnalysisLevel_EmitsWorkingLookup(AnalysisLevel al)
    {
        string source = $"""
                         using Genbox.FastData.SourceGenerator.Attributes;

                         [assembly: FastData<string>("StaticData", ["item1", "item2", "item3"], AnalysisLevel = AnalysisLevel.{al})]
                         """;

        string output = RunGenerator(source);

        Func<string, bool> contains = CompilationHelper.GetDelegate<Func<string, bool>>(output, t => t[0], m => m.Single(x => x.Name == "Contains" && x.GetParameters()[0].ParameterType == typeof(string)), false);
        Assert.True(contains("item1"));
        Assert.True(contains("item2"));
        Assert.True(contains("item3"));
        Assert.False(contains("dontexist"));
    }

    [Theory]
    [InlineData(ClassType.Static)]
    [InlineData(ClassType.Instance)]
    [InlineData(ClassType.Struct)]
    public async Task Generate_ClassType_MatchesSnapshot(ClassType type)
    {
        string source = $"""
                         using Genbox.FastData.SourceGenerator.Attributes;

                         [assembly: FastData<string>("StaticData", ["item1", "item2", "item3"], ClassType = ClassType.{type}, AnalysisLevel = AnalysisLevel.Disabled)]
                         """;

        string output = RunGenerator(source);

        await Verify(output)
              .UseFileName($"{nameof(Generate_ClassType_MatchesSnapshot)}-{type}")
              .UseDirectory("Verify");
    }

    [Theory]
    [InlineData(ClassVisibility.Internal)]
    [InlineData(ClassVisibility.Public)]
    public async Task Generate_ClassVisibility_MatchesSnapshot(ClassVisibility visibility)
    {
        string source = $"""
                         using Genbox.FastData.SourceGenerator.Attributes;

                         [assembly: FastData<string>("StaticData", ["item1", "item2", "item3"], ClassVisibility = ClassVisibility.{visibility}, AnalysisLevel = AnalysisLevel.Disabled)]
                         """;

        string output = RunGenerator(source);

        await Verify(output)
              .UseFileName($"{nameof(Generate_ClassVisibility_MatchesSnapshot)}-{visibility}")
              .UseDirectory("Verify");
    }

    [Theory]
    [InlineData(StructureType.Array)]
    [InlineData(StructureType.Conditional)]
    [InlineData(StructureType.BinarySearch)]
    [InlineData(StructureType.HashTable)]
    public async Task Generate_StructureType_MatchesSnapshot(StructureType ds)
    {
        string source = $"""
                         using Genbox.FastData.SourceGenerator.Attributes;

                         [assembly: FastData<string>("StaticData", ["item1", "item2", "item3"], StructureType = StructureType.{ds}, AnalysisLevel = AnalysisLevel.Disabled)]
                         """;

        string output = RunGenerator(source);
        await Verify(output)
              .UseFileName($"{nameof(Generate_StructureType_MatchesSnapshot)}-{ds}")
              .UseDirectory("Verify");
    }

    // C# attributes are limited constants of the types included in .NET runtime.
    // For details, see https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/attributes#2224-attribute-parameter-types

    [Fact]
    public void Generate_StringKeys_EmitsWorkingLookup()
    {
        const string source = """
                              using Genbox.FastData.SourceGenerator.Attributes;

                              [assembly: FastData<string>("StaticData", ["item1", "item2", "item3"])]
                              """;

        string output = RunGenerator(source);
        Assert.Contains("StaticData", output, StringComparison.Ordinal); //It must contain the name we gave it

        //Compile the output to code and test
        Func<string, bool> func = CompilationHelper.GetDelegate<Func<string, bool>>(output, t => t[0], m => m.Single(x => x.Name == "Contains" && x.GetParameters()[0].ParameterType == typeof(string)), false);
        Assert.True(func("item1")); //It must return true for the 3 items we gave
        Assert.True(func("item2"));
        Assert.True(func("item3"));
        Assert.False(func("dontexist"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Generate_IncrementalAttributeChanges_PreservesCodeUnits(bool characterValues)
    {
        string[] values = characterValues
            ? ["\ud800", "\ud801", "\udc00", "\udc01", "\ufffd", "\ud800"]
            : ["\ud800", "\ud801", "\udc00", "\udc01", "\ufffd", "\ud83d\ude00", "a\0b", "\ud800"];

        string Source(string value)
        {
            string escaped = string.Concat(value.Select(character => "\\u" + ((int)character).ToString("X4", CultureInfo.InvariantCulture)));
            string literal = characterValues ? "'" + escaped + "'" : "\"" + escaped + "\"";
            return $$"""
                     using Genbox.FastData.SourceGenerator.Attributes;
                     [assembly: FastDataKeyValue<int, {{(characterValues ? "char" : "string")}}>("IncrementalLookup", [1], [{{literal}}], StructureType = StructureType.Array)]
                     """;
        }

        CSharpCompilation compilation = CompilationHelper.CreateCompilation(Source(values[0]), false, typeof(FastDataSourceGenerator));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new FastDataSourceGenerator());

        foreach (string value in values)
        {
            compilation = compilation.ReplaceSyntaxTree(Assert.Single(compilation.SyntaxTrees), CSharpSyntaxTree.ParseText(Source(value), cancellationToken: TestContext.Current.CancellationToken));
            driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out ImmutableArray<Diagnostic> diagnostics,
                TestContext.Current.CancellationToken);

            Assert.Empty(diagnostics);
            Assert.DoesNotContain(output.GetDiagnostics(TestContext.Current.CancellationToken), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            string source = Assert.Single(Assert.Single(driver.GetRunResult().Results).GeneratedSources).SourceText.ToString();
            Type type = CompilationHelper.GetAssembly(source, false).GetType("IncrementalLookup")!;
            object?[] arguments = [1, null];
            Assert.True((bool)type.GetMethod("TryLookup")!.Invoke(null, arguments)!);
            Assert.Equal(characterValues ? value[0] : value, arguments[1]);
        }
    }

    [Fact]
    public async Task Generate_Namespace_MatchesSnapshot()
    {
        const string source = """
                              using Genbox.FastData.SourceGenerator.Attributes;

                              [assembly: FastData<string>("StaticData", ["item1", "item2", "item3"], Namespace = "MyNamespace", AnalysisLevel = AnalysisLevel.Disabled)]
                              """;

        string output = RunGenerator(source);
        await Verify(output)
              .UseFileName(nameof(Generate_Namespace_MatchesSnapshot))
              .UseDirectory("Verify");
    }

    [Theory]
    [InlineData("Catalog", "A", "Catalog", "B")]
    [InlineData("Catalog", "A", "catalog", "A")]
    [InlineData("@class", "A", "Catalog", "A")]
    public void Generate_QualifiedIdentifiers_EmitsDistinctUsableTypes(string first, string firstNamespace, string second, string secondNamespace)
    {
        string input = $$"""
                         using Genbox.FastData.SourceGenerator.Attributes;
                         [assembly: FastData<int>("{{first}}", [1], Namespace = "{{firstNamespace}}")]
                         [assembly: FastData<int>("{{second}}", [2], Namespace = "{{secondNamespace}}")]
                         public static class Consumer
                         {
                             public static bool Read() => {{firstNamespace}}.{{first}}.Contains(1) && {{secondNamespace}}.{{second}}.Contains(2);
                         }
                         """;

        string source = SourceGenHelper.RunSourceGenerator<FastDataSourceGenerator>(input, true, out Diagnostic[] compiler, out Diagnostic[] generator);
        Assert.Empty(generator);
        Assert.DoesNotContain(compiler, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Contains("class " + first, source, StringComparison.Ordinal);
        Assert.Contains("class " + second, source, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_UnsupportedValueType_ReportsDiagnostic()
    {
        const string source = """
                              using Genbox.FastData.SourceGenerator.Attributes;

                              [assembly: FastDataKeyValue<string, object>("StaticData", ["item1", "item2"], [1, 2])]
                              """;

        SourceGenHelper.RunSourceGenerator<FastDataSourceGenerator>(source, false, out _, out Diagnostic[] codeGenDiagnostics);

        Diagnostic diagnostic = Assert.Single(codeGenDiagnostics);
        Assert.Contains("does not support 'object' as value type", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_KeyValuePairs_EmitsWorkingTryLookup()
    {
        const string source = """
                              using Genbox.FastData.SourceGenerator.Attributes;

                              [assembly: FastDataKeyValue<string, int>("StaticData", ["item1", "item2", "item3"], [1, 2, 3])]
                              """;

        string output = RunGenerator(source);
        Assert.Contains("StaticData", output, StringComparison.Ordinal); //It must contain the name we gave it

        //Compile the output to code and test
        Func<string?, bool> contains = CompilationHelper.GetDelegate<Func<string?, bool>>(output, t => t[0], m => m.Single(x => x.Name == "Contains" && x.GetParameters()[0].ParameterType == typeof(string)), false);
        Assert.True(contains("item1")); //It must return true for the 3 items we gave
        Assert.True(contains("item2"));
        Assert.True(contains("item3"));
        Assert.False(contains("dontexist"));
        Assert.False(contains(null));

        TryLookupDelegate tryLookup = CompilationHelper.GetDelegate<TryLookupDelegate>(output, t => t[0], m => m.Single(x => x.Name == "TryLookup" && x.GetParameters()[0].ParameterType == typeof(string)), false);
        Assert.True(tryLookup("item1", out int value) && value == 1);
        Assert.True(tryLookup("item2", out value) && value == 2);
        Assert.True(tryLookup("item3", out value) && value == 3);
        Assert.False(tryLookup("dontexist", out value));
        Assert.Equal(0, value);
        Assert.False(tryLookup(null, out value));
        Assert.Equal(0, value);
    }

    private static string RunGenerator(string source)
    {
        string output = SourceGenHelper.RunSourceGenerator<FastDataSourceGenerator>(source, false, out Diagnostic[] compilerDiagnostics, out Diagnostic[] codeGenDiagnostics);
        Assert.Empty(compilerDiagnostics);
        Assert.Empty(codeGenDiagnostics);
        Assert.NotEmpty(output); //We test the source later to show diagnostics first

        return output;
    }

    private delegate bool TryLookupDelegate(string? key, out int value);
}