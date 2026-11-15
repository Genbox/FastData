using Genbox.FastData.Enums;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.Generator.Harness.Execution;

internal sealed class EarlyExitCase<TKey>(EarlyExitTestData<TKey> data) : HarnessCase(data.Identifier, StructureType.None)
{
    public override GeneratedHarness Generate(HarnessBackend backend, bool benchmark, BenchmarkWorkload workload)
    {
        string source = data.Generate(new HarnessSourceGenerator(backend, emitter =>
        {
            IrArrayLiteralBase Pack(TKey[] keys) => (IrArrayLiteralBase)IrClrConverter.FromValue(keys, encoding: emitter.Lookup.Lookup.Program.TextEncoding);
            return backend.RenderTests(emitter, Pack(data.HitKeys), null, Pack(data.MissKeys));
        }));

        return new GeneratedHarness(source, data.HitKeys.Length + data.MissKeys.Length, data.HitKeys.Length, true);
    }
}