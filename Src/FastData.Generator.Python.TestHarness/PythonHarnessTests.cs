using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Harness.Testing;
using Xunit.Sdk;
using Xunit.v3;

[assembly: Parallelization(Mode = ParallelMode.All, MaxThreads = 2)]

namespace Genbox.FastData.Generator.Python.TestHarness;

public sealed class PythonHarnessTests(NativeHarnessFixture fixture) : HarnessTests<PythonHarnessBackend>(fixture)
{
    [Fact]
    public Task Generate_CythonVariant_MatchesSnapshot() => VerifyLookupAsync("Config_Cython", "Conditional_Int32", new PythonCodeGenerator(new CodeGeneratorConfig("LookupTable"), PythonVariant.Cython));

    [Theory]
    [InlineData(GeneratorEncoding.Utf16CodeUnits)]
    [InlineData(GeneratorEncoding.AsciiBytes)]
    public Task Generate_StringEncoding_MatchesSnapshot(GeneratorEncoding encoding) => VerifyLookupAsync($"Config_{encoding}", "Values_String", new PythonCodeGenerator(new CodeGeneratorConfig("LookupTable", encoding)));
}