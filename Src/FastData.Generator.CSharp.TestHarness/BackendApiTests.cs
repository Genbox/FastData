using System.Reflection;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Library.Testing.Helpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Genbox.FastData.Generator.CSharp.TestHarness;

public class BackendApiTests
{
    private static readonly int[] Keys = [2, 5, 9];
    private static readonly int[] Values = [20, 50, 90];
    private static readonly int[] EnumKeys = [2, 5];
    private static readonly string[] TextValues = ["two", "five", "nine"];

    private static Diagnostic[] GetWarnings(string source)
    {
        CSharpCompilation compilation = CompilationHelper.CreateCompilation(source, true);
        return compilation.WithOptions(compilation.Options.WithWarningLevel(9999))
                          .GetDiagnostics(TestContext.Current.CancellationToken)
                          .Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning).ToArray();
    }

    [Theory]
    [InlineData(ClassType.Static, ClassVisibility.Public)]
    [InlineData(ClassType.Instance, ClassVisibility.Public)]
    [InlineData(ClassType.Struct, ClassVisibility.Internal)]
    public void GenerateKeyed_ConfiguredDeclaration_EmitsRequestedShapeAndVisibility(ClassType shape, ClassVisibility visibility)
    {
        CSharpCodeGenerator generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup")
        {
            Namespace = "Generated", ClassType = shape, ClassVisibility = visibility
        });

        string source = FastDataGenerator.GenerateKeyed(Keys, Values,
            new NumericDataConfig { StructureTypeOverride = StructureType.Conditional }, generator).Source;

        Type type = CompilationHelper.GetAssembly(source, true).GetType("Generated.Lookup")!;
        object? instance = shape == ClassType.Static ? null : Activator.CreateInstance(type);
        MethodInfo contains = type.GetMethod("Contains")!;
        Assert.Equal(visibility == ClassVisibility.Public, type.IsPublic);
        Assert.Equal(shape == ClassType.Struct, type.IsValueType);
        Assert.True(type.IsAutoLayout);
        Assert.Equal(shape == ClassType.Static, contains.IsStatic);
        Assert.True((bool)contains.Invoke(instance, [5])!);
        Assert.False((bool)contains.Invoke(instance, [7])!);
        object?[] arguments = [9, 0];
        Assert.True((bool)type.GetMethod("TryLookup")!.Invoke(instance, arguments)!);
        Assert.Equal(90, arguments[1]);
    }

    [Fact]
    public void GenerateKeyed_EnumValuesInArrayStructure_ReturnsUnderlyingValues()
    {
        CSharpCodeGenerator generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup"));
        string source = FastDataGenerator.GenerateKeyed(EnumKeys, new[] { DayOfWeek.Monday, DayOfWeek.Friday },
            new NumericDataConfig { StructureTypeOverride = StructureType.Array }, generator).Source;

        Type type = CompilationHelper.GetAssembly(source, true).GetType("Lookup")!;
        object?[] arguments = [5, null];
        Assert.True((bool)type.GetMethod("TryLookup")!.Invoke(null, arguments)!);
        Assert.Equal((int)DayOfWeek.Friday, arguments[1]);
    }

    [Fact]
    public void GenerateKeyed_HashTable_StoresValuesInContiguousStructEntries()
    {
        CSharpCodeGenerator generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup"));
        string source = FastDataGenerator.GenerateKeyed(Keys, Values,
            new NumericDataConfig { StructureTypeOverride = StructureType.HashTable }, generator).Source;

        Type type = CompilationHelper.GetAssembly(source, true).GetType("Lookup")!;
        Array entries = Assert.Single(type.GetFields(BindingFlags.NonPublic | BindingFlags.Static)
                                          .Select(field => field.GetValue(null)).OfType<Array>(), array => array.GetType().GetElementType()!.IsNested);

        Assert.True(entries.GetType().GetElementType()!.IsValueType);
        Assert.Equal(3, entries.Length);
        object?[] arguments = [5, 0];
        Assert.True((bool)type.GetMethod("TryLookup")!.Invoke(null, arguments)!);
        Assert.Equal(50, arguments[1]);
    }

    [Fact]
    public void Generate_EmptyNamespace_UsesGlobalNamespace()
    {
        // PowerShell passes an omitted string parameter as an empty string instead of null.
        CSharpCodeGenerator generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup") { Namespace = "" });
        string source = FastDataGenerator.Generate(Keys, new NumericDataConfig(), generator).Source;

        Assert.NotNull(CompilationHelper.GetAssembly(source, true).GetType("Lookup"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Generated.System")] // Hides the System namespace
    public void Generate_ReferenceValuesWithoutNulls_RaisesNoNullWarnings(string? ns)
    {
        CSharpCodeGenerator generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup") { Namespace = ns });
        string source = FastDataGenerator.GenerateKeyed(Keys, TextValues,
            new NumericDataConfig { StructureTypeOverride = StructureType.Array }, generator).Source;

        const string caller = """

                              internal static class Caller
                              {
                                  public static int Length()
                                  {
                                      int length = Lookup.TryLookup(5, out var value) ? value.Length : 0;
                                      foreach (var item in Lookup.Values) length += item.Length;
                                      foreach (var item in Lookup.ValueSpan) length += item.Length;
                                      return length;
                                  }
                              }
                              """;

        Assert.Empty(GetWarnings(source + caller));
    }
}