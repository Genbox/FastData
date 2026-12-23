using Genbox.FastData.Generator.Harness.Testing;
using Xunit.Sdk;
using Xunit.v3;

[assembly: Parallelization(Mode = ParallelMode.All, MaxThreads = 2)]

namespace Genbox.FastData.Generator.CSharp.TestHarness;

public sealed class CSharpHarnessTests(NativeHarnessFixture fixture) : HarnessTests<CSharpHarnessBackend>(fixture)
{
    [Theory]
    [InlineData(ClassType.Static, ClassVisibility.Internal, null)]
    [InlineData(ClassType.Instance, ClassVisibility.Public, "Generated.Lookups")]
    [InlineData(ClassType.Struct, ClassVisibility.Internal, null)]
    public Task Generate_ClassConfiguration_MatchesSnapshot(ClassType classType, ClassVisibility visibility, string? ns)
    {
        CSharpCodeGeneratorConfig config = new CSharpCodeGeneratorConfig("LookupTable") { ClassType = classType, ClassVisibility = visibility, Namespace = ns };
        return VerifyLookupAsync($"Config_{classType}_{visibility}{(ns == null ? "" : "_Namespace")}", "Conditional_Int32", new CSharpCodeGenerator(config));
    }
}