using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.Generator.Harness.Execution;

internal abstract class HarnessCase(string name, StructureType structure)
{
    public string Name { get; } = name;
    public StructureType Structure { get; } = structure;
    public abstract GeneratedHarness Generate(HarnessBackend backend, bool benchmark, BenchmarkWorkload workload);
}

internal abstract class HarnessCase<TKey, TValue>(string name, StructureType structure, TKey[] keys, TKey[] misses, TValue[]? values = null, bool ignoreCase = false, DataConfig? configuration = null, TKey[]? alternateKeys = null, string? expectedHash = null) : HarnessCase(name, structure)
{
    protected TKey[] Keys => keys;
    protected TValue[]? Values => values;

    // Bloom filters may report false positives, so misses are neither checked nor counted exactly.
    private bool Approximate => Structure == StructureType.BloomFilter;

    public override GeneratedHarness Generate(HarnessBackend backend, bool benchmark, BenchmarkWorkload workload)
    {
        TKey[] queries = SelectQueries(workload);
        int hits = workload == BenchmarkWorkload.Miss ? 0 : keys.Length;
        string source = GenerateSource(new HarnessSourceGenerator(backend, emitter => RenderHarness(backend, emitter, benchmark, queries), expectedHash));
        return new GeneratedHarness(source, queries.Length, hits, !Approximate);
    }

    private TKey[] SelectQueries(BenchmarkWorkload workload) => workload switch
    {
        BenchmarkWorkload.Hit => keys,
        BenchmarkWorkload.Miss => misses.Length > 0 ? misses : throw new InvalidOperationException($"{Name} has no miss queries."),
        BenchmarkWorkload.Mixed => misses.Length > 0 ? keys.Concat(misses).ToArray() : keys,
        _ => throw new ArgumentOutOfRangeException(nameof(workload), workload, null)
    };

    // Packs harness data with the prepared lookup's text encoding.
    private string RenderHarness(HarnessBackend backend, SourceEmitter emitter, bool benchmark, TKey[] queries)
    {
        if (benchmark)
            return backend.RenderBenchmark(emitter, Pack(queries));

        IrArrayLiteralBase? packedValues = values == null ? null : Pack(values);
        TKey[] missing = Approximate ? [] : misses;
        IrArrayLiteralBase? alternate = ignoreCase ? Pack(((string[])(object)keys).Select(key => key.ToLowerInvariant()).ToArray()) : null;
        if (alternateKeys != null)
            alternate = Pack(alternateKeys);

        return backend.RenderTests(emitter, Pack(keys), packedValues, Pack(missing), alternate);

        IrArrayLiteralBase Pack(Array array) => (IrArrayLiteralBase)new IrObjectConverter(null, emitter.Lookup.ClrRecords).Capture(array, array.GetType(), emitter.Lookup.Lookup.Program.TextEncoding);
    }

    private string GenerateSource(HarnessSourceGenerator generator)
    {
        DataConfig config = configuration ?? (keys is string[]
            ? new StringDataConfig { IgnoreCase = ignoreCase, StructureTypeOverride = Structure, AllowApproximation = Approximate, EarlyExitConfig = EarlyExitConfig.Default with { Disabled = true } }
            : new NumericDataConfig
            {
                StructureTypeOverride = Structure, AllowApproximation = Approximate,
                EarlyExitConfig = EarlyExitConfig.Default with { Disabled = true }
            });

        GenerationInfo info = Analyze(config, generator);
        string source = GenerateCode(config, generator);
        generator.ValidateFeatures(info.SupportedFeatures, values != null);
        return source;
    }

    protected abstract GenerationInfo Analyze(DataConfig config, HarnessSourceGenerator generator);
    protected abstract string GenerateCode(DataConfig config, HarnessSourceGenerator generator);
}