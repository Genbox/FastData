using Genbox.FastData.Generator.Harness.Testing;

namespace Genbox.FastData.Generator.Rust.TestHarness;

public sealed class RustHarnessTests(NativeHarnessFixture fixture) : HarnessTests<RustHarnessBackend>(fixture);