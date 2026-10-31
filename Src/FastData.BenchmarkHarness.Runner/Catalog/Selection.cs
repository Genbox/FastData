using Genbox.FastData.Library.Testing.Harness;
using Genbox.FastData.Library.Testing.Helpers;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.BenchmarkHarness.Runner.Catalog;

internal sealed record Selection(Func<DockerManager, BenchmarkBase> Factory, ITestData[] Data);