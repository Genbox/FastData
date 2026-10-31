using Genbox.FastData.Generator.Harness.Execution;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.Generator.Harness.Benchmarks.Catalog;

internal sealed record Selection(Func<DockerManager, BenchmarkBase> Factory, ITestData[] Data);