using Genbox.FastData.Generator.Rust.TestHarness;
using Genbox.FastData.Library.Testing.Harness;
using Genbox.FastData.TestHarness.Runner.Code.Abstracts;

namespace Genbox.FastData.TestHarness.Runner.Tests.Rust;

[Collection("Docker-Rust")]
public sealed class RustVectorTests(DockerRustFixture fixture) : VectorTestsBase
{
    private protected override TestBase Harness { get; } = new RustTest(fixture.DockerManager);
}