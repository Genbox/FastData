using System.Reflection;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Library.Testing.Helpers;

namespace Genbox.FastData.Generator.CSharp.TestHarness;

public class BackendApiTests
{
    [Theory]
    [InlineData(ClassType.Static, ClassVisibility.Public, BranchType.Switch)]
    [InlineData(ClassType.Instance, ClassVisibility.Public, BranchType.If)]
    [InlineData(ClassType.Struct, ClassVisibility.Internal, BranchType.Switch)]
    public void GeneratedApiSupportsConfiguredDeclaration(ClassType shape, ClassVisibility visibility, BranchType branch)
    {
        CSharpCodeGenerator generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup")
        {
            Namespace = "Generated", ClassType = shape, ClassVisibility = visibility, ConditionalBranchType = branch
        });

        string source = FastDataGenerator.GenerateKeyed(new[] { 2, 5, 9 }, new[] { 20, 50, 90 },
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
    public void HashEntriesUseContiguousValueStorage()
    {
        CSharpCodeGenerator generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup"));
        string source = FastDataGenerator.GenerateKeyed(new[] { 2, 5, 9 }, new[] { 20, 50, 90 },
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
    public void ArrayBackedEnumValuesKeepTheirUnderlyingValues()
    {
        CSharpCodeGenerator generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup"));
        string source = FastDataGenerator.GenerateKeyed(new[] { 2, 5 }, new[] { DayOfWeek.Monday, DayOfWeek.Friday },
            new NumericDataConfig { StructureTypeOverride = StructureType.Array }, generator).Source;
        Type type = CompilationHelper.GetAssembly(source, true).GetType("Lookup")!;
        object?[] arguments = [5, null];
        Assert.True((bool)type.GetMethod("TryLookup")!.Invoke(null, arguments)!);
        Assert.Equal((int)DayOfWeek.Friday, arguments[1]);
    }
}