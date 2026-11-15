using Genbox.FastData.Enums;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.Generator.Harness.Execution;

internal sealed class BenchmarkCase<TKey>(ITestData data, Func<(TKey[] Keys, int ExpectedFoundCount, bool ValidateFoundCount)> queries) : HarnessCase(data.Identifier, StructureType.None)
{
    public override GeneratedHarness Generate(HarnessBackend backend, bool benchmark, BenchmarkWorkload workload)
    {
        (TKey[] keys, int expected, bool exact) = queries();
        string source = data.Generate(new HarnessSourceGenerator(backend, emitter =>
            backend.RenderBenchmark(emitter, (IrArrayLiteralBase)IrClrConverter.FromValue(keys, encoding: emitter.Lookup.Lookup.Program.TextEncoding))));

        return new GeneratedHarness(source, keys.Length, expected, exact);
    }
}