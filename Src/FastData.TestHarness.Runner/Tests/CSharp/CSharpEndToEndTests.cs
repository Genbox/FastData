using Genbox.FastData.Generator.CSharp.TestHarness;
using Genbox.FastData.Library.Testing.Harness;
using Genbox.FastData.TestHarness.Runner.Code.Abstracts;

namespace Genbox.FastData.TestHarness.Runner.Tests.CSharp;

[Collection("Docker-CSharp")]
public sealed class CSharpEndToEndTests(DockerCSharpFixture fixture) : EndToEndTestsBase
{
    private protected override TestBase Harness { get; } = new CSharpTest(fixture.DockerManager);
}