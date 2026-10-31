using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Harness.Features;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.Generator.Harness.Execution;

/// <summary>Runs a self-checking feature program natively: Find(i) hits exactly when call i matches the interpreter.</summary>
internal sealed class FeatureProgramCase(FeatureProgram program) : HarnessCase("Feature_" + program.Name, StructureType.None)
{
    public override GeneratedHarness Generate(HarnessBackend backend, bool benchmark, BenchmarkWorkload workload)
    {
        CodeGenerator generator = backend.Generator();
        FastDataProgram lookup = program.Build(Encoding(generator), generator.SupportedBuiltins);
        SourceEmitter emitter = generator.CreateEmitter(lookup);
        int checks = program.CheckCount(Encoding(generator), generator.SupportedBuiltins);
        IrArrayLiteralBase keys = (IrArrayLiteralBase)IrClrConverter.FromValue(Enumerable.Range(0, checks).ToArray());
        IrArrayLiteralBase misses = (IrArrayLiteralBase)IrClrConverter.FromValue(new[] { -1, checks });
        return new GeneratedHarness(backend.Compose(emitter.Emit(), backend.RenderTests(emitter, keys, null, misses)), checks + 2, checks, true);
    }

    public static IrTextEncoding Encoding(CodeGenerator generator) => generator.Encoding == GeneratorEncoding.Utf16CodeUnits ? IrTextEncoding.Utf16 : IrTextEncoding.Utf8;
}