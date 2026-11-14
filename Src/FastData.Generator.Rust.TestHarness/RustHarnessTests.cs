using Genbox.FastData.Generator.Harness.Testing;
using Xunit.Sdk;
using Xunit.v3;

[assembly: Parallelization(Mode = ParallelMode.All, MaxThreads = 2)]

namespace Genbox.FastData.Generator.Rust.TestHarness;

public sealed class RustHarnessTests(NativeHarnessFixture fixture) : HarnessTests<RustHarnessBackend>(fixture);