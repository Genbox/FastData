using Genbox.FastData.Generator.Harness.Testing;

namespace Genbox.FastData.Generator.CPlusPlus.TestHarness;

public sealed class CPlusPlusHarnessTests(NativeHarnessFixture fixture) : HarnessTests<CPlusPlusHarnessBackend>(fixture);