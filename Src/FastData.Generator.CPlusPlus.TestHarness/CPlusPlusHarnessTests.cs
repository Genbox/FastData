using Genbox.FastData.Generator.Harness.Testing;
using Xunit.Sdk;
using Xunit.v3;

[assembly: Parallelization(Mode = ParallelMode.All, MaxThreads = 4)]

namespace Genbox.FastData.Generator.CPlusPlus.TestHarness;

public sealed class CPlusPlusHarnessTests(NativeHarnessFixture fixture) : HarnessTests<CPlusPlusHarnessBackend>(fixture);