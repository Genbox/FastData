using Genbox.FastData.Generator.Harness.Testing;
using Xunit.Sdk;
using Xunit.v3;

[assembly: Parallelization(Mode = ParallelMode.All, MaxThreads = 2)]

namespace Genbox.FastData.Generator.CSharp.TestHarness;

public sealed class CSharpHarnessTests(NativeHarnessFixture fixture) : HarnessTests<CSharpHarnessBackend>(fixture)
{
    [Theory]
    [InlineData(ClassType.Static, ClassVisibility.Internal, null, BranchType.Switch)]
    [InlineData(ClassType.Instance, ClassVisibility.Public, "Generated.Lookups", BranchType.Switch)]
    [InlineData(ClassType.Struct, ClassVisibility.Internal, null, BranchType.If)]
    public Task ConfigurationSnapshotAsync(ClassType classType, ClassVisibility visibility, string? ns, BranchType branch)
    {
        CSharpCodeGeneratorConfig config = new CSharpCodeGeneratorConfig("LookupTable") { ClassType = classType, ClassVisibility = visibility, Namespace = ns, ConditionalBranchType = branch };
        return VerifyLookupAsync($"Config_{classType}_{visibility}_{branch}{(ns == null ? "" : "_Namespace")}", "Conditional_Int32", new CSharpCodeGenerator(config));
    }
}