using System.Reflection;
using System.Text;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Building;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Testing.Helpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generator.CSharp.TestHarness;

public class BackendApiTests
{
    private static readonly int[] Keys = [2, 5, 9];
    private static readonly int[] Values = [20, 50, 90];
    private static readonly int[] EnumKeys = [2, 5];
    private static readonly string[] TextValues = ["two", "five", "nine"];
    private static readonly string[] TextKeys = ["alpha", "beta", "gamma"];

    private static Func<byte[]?, bool> GetByteContains(string source) => CompilationHelper.GetAssembly(source, true).GetType("Lookup")!.GetMethod("Contains", [typeof(byte[])])!.CreateDelegate<Func<byte[]?, bool>>();

    private static Diagnostic[] GetWarnings(string source)
    {
        CSharpCompilation compilation = CompilationHelper.CreateCompilation(source, true);
        SyntaxTree tree = Assert.Single(compilation.SyntaxTrees);

        // Diagnose reports undocumented public members, as a project that generates documentation does.
        compilation = compilation.ReplaceSyntaxTree(tree, tree.WithRootAndOptions(tree.GetRoot(TestContext.Current.CancellationToken), new CSharpParseOptions(documentationMode: DocumentationMode.Diagnose)));
        return compilation.WithOptions(compilation.Options.WithWarningLevel(9999))
                          .GetDiagnostics(TestContext.Current.CancellationToken)
                          .Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning).ToArray();
    }

    [Theory]
    [InlineData(GeneratorEncoding.Utf8Bytes, false)]
    [InlineData(GeneratorEncoding.AsciiBytes, true)]
    public void Contains_ByteTextConditional_DoesNotAllocate(GeneratorEncoding encoding, bool ignoreCase)
    {
        CSharpCodeGenerator generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup") { Encoding = encoding });
        string source = FastDataGenerator.Generate(TextKeys, new StringDataConfig { StructureTypeOverride = StructureType.Conditional, IgnoreCase = ignoreCase }, generator).Source;
        Func<byte[]?, bool> contains = GetByteContains(source);
        byte[] hit = "gamma"u8.ToArray();
        byte[] otherCase = "GAMMA"u8.ToArray();
        byte[] miss = "gamme"u8.ToArray();

        Assert.True(contains(hit));
        Assert.Equal(ignoreCase, contains(otherCase));
        Assert.False(contains(miss));
        Assert.False(contains(null));

        long before = GC.GetAllocatedBytesForCurrentThread();
        _ = contains(hit);
        _ = contains(miss);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    [Fact]
    public void Contains_ByteTextLiteralComparison_DistinguishesNullFromEmpty()
    {
        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrType.String, IrTextEncoding.Utf8);
        CSharpCodeGenerator generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup") { Encoding = GeneratorEncoding.Utf8Bytes });
        Func<byte[]?, bool> contains = GetByteContains(generator.CreateEmitter(builder.Build(Block(
            If(Equal(Read(builder.KeyParameterId), new IrStringLiteral("")), Return(I32(0))),
            If(Less(Read(builder.KeyParameterId), new IrStringLiteral("b")), Return(I32(-1))),
            Return(I32(1))))).Emit());

        Assert.False(contains(null));
        Assert.True(contains([]));
        Assert.False(contains("a"u8.ToArray()));
        Assert.True(contains(Encoding.UTF8.GetBytes("ø")));
    }

    [Theory]
    [InlineData(StructureType.SingleValue, ClassType.Static)]
    [InlineData(StructureType.Array, ClassType.Instance)]
    [InlineData(StructureType.Conditional, ClassType.Struct)]
    [InlineData(StructureType.BinarySearch, ClassType.Static)]
    [InlineData(StructureType.HashTable, ClassType.Instance)]
    [InlineData(StructureType.HashTableCompact, ClassType.Struct)]
    [InlineData(StructureType.HashTablePerfect, ClassType.Static)]
    [InlineData(StructureType.Hyble, ClassType.Instance)]
    [InlineData(StructureType.ConstMap, ClassType.Struct)]
    [InlineData(StructureType.KeyLength, ClassType.Static)]
    [InlineData(StructureType.KeyLengthBuckets, ClassType.Instance)]
    public void Contains_SpanKey_MatchesStringKey(StructureType structure, ClassType shape)
    {
        // KeyLength leaves the slot for four units empty.
        string[] keys = structure == StructureType.SingleValue ? ["alpha"] : ["alpha", "ab", "abc"];
        int[] values = Enumerable.Range(1, keys.Length).ToArray();

        foreach (GeneratorEncoding encoding in new[] { GeneratorEncoding.Utf16CodeUnits, GeneratorEncoding.Utf8Bytes })
        {
            foreach (bool ignoreCase in new[] { false, true })
            {
                CSharpCodeGenerator generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup") { Encoding = encoding, ClassType = shape });
                string source = FastDataGenerator.GenerateKeyed(keys, values,
                    new StringDataConfig { StructureTypeOverride = structure, IgnoreCase = ignoreCase, EarlyExitConfig = EarlyExitConfig.Default with { Disabled = true } }, generator).Source;

                string suffix = encoding == GeneratorEncoding.Utf16CodeUnits ? "" : "u8";
                string lookup = shape == ClassType.Static ? "Lookup" : "new Lookup()";
                string caller = $$"""

                                  public static class Caller
                                  {
                                      public static bool Check(bool ignoreCase) =>
                                          {{lookup}}.Contains("xalphax"{{suffix}}.Slice(1, 5)) && {{lookup}}.TryLookup("xalphax"{{suffix}}.Slice(1, 5), out int value) && value == 1 &&
                                          {{lookup}}.Contains("ALPHA"{{suffix}}.Slice(0)) == ignoreCase && !{{lookup}}.TryLookup("alphx"{{suffix}}.Slice(0), out _) &&
                                          !{{lookup}}.Contains("four"{{suffix}}.Slice(0)) && !{{lookup}}.Contains("alphabet"{{suffix}}.Slice(0)) && !{{lookup}}.Contains(default(ReadOnlySpan<{{(suffix.Length == 0 ? "char" : "byte")}}>)) &&
                                          !{{lookup}}.Contains(null) && !{{lookup}}.TryLookup(null, out _);
                                  }
                                  """;

                if (suffix.Length == 0)
                    caller = caller.Replace(".Slice(", ".AsSpan(", StringComparison.Ordinal);

                Type type = CompilationHelper.GetAssembly(source + caller, true).GetType("Caller")!;
                Assert.True(type.GetMethod("Check")!.CreateDelegate<Func<bool, bool>>()(ignoreCase), $"{encoding}, ignore case: {ignoreCase}");
            }
        }
    }

    [Fact]
    public void Contains_StringArgument_SelectsStringOverload()
    {
        CSharpCodeGenerator generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup"));
        string source = FastDataGenerator.GenerateKeyed(TextKeys, Values, new StringDataConfig { StructureTypeOverride = StructureType.BinarySearch }, generator).Source;

        const string caller = """

                              public static class Caller
                              {
                                  public static bool[] Use(string[] keys) =>
                                      [Lookup.Contains("alpha"), Lookup.Contains(null), Lookup.TryLookup("alpha", out _), System.Linq.Enumerable.Any(keys, Lookup.Contains)];
                              }
                              """;

        CSharpCompilation compilation = CompilationHelper.CreateCompilation(source + caller, true);
        SyntaxTree tree = Assert.Single(compilation.SyntaxTrees);
        SemanticModel model = compilation.GetSemanticModel(tree);
        IMethodSymbol[] methods = tree.GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                                      .Where(static access => access.Expression.ToString() == "Lookup")
                                      .Select(access => (IMethodSymbol)model.GetSymbolInfo(access, TestContext.Current.CancellationToken).Symbol!).ToArray();

        Assert.Equal(4, methods.Length);
        Assert.All(methods, static method => Assert.Equal(SpecialType.System_String, method.Parameters[0].Type.SpecialType));
    }

    [Fact]
    public void Emit_NonAsciiLiteralInAsciiMode_Throws()
    {
        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrType.String, IrTextEncoding.Utf8);
        CSharpCodeGenerator generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup") { Encoding = GeneratorEncoding.AsciiBytes });
        FastDataProgram program = builder.Build(Block(If(Equal(Read(builder.KeyParameterId), new IrStringLiteral("ø")), Return(I32(0))), Return(I32(-1))));

        Assert.Throws<EncoderFallbackException>(() => generator.CreateEmitter(program).Emit());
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
    [InlineData(StructureType.BloomFilter)] // Tests for NaN by comparing the key with itself
    [InlineData(StructureType.Pgm)] // Leaves a local that is assigned but never read
    public void Generate_PublicLookup_RaisesNoWarnings(StructureType structure)
    {
        CSharpCodeGenerator generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup") { ClassVisibility = ClassVisibility.Public });
        string source = FastDataGenerator.Generate(Enumerable.Range(0, 60).Select(static i => i * 1.5).ToArray(),
            new NumericDataConfig { StructureTypeOverride = structure, AllowApproximation = true }, generator).Source;

        Assert.Empty(GetWarnings(source));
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