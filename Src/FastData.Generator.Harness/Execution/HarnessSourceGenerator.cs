using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Prepared;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.Abstracts;

namespace Genbox.FastData.Generator.Harness.Execution;

internal sealed class HarnessSourceGenerator(HarnessBackend backend, Func<SourceEmitter, string> render, string? expectedHash = null) : ICodeGenerator
{
    private readonly CodeGenerator _generator = backend.Generator();
    private PreparedLookup? _lookup;
    public GeneratorEncoding Encoding => _generator.Encoding;

    public string Generate<TKey, TValue>(GeneratorConfigBase config, IContext context)
    {
        if (expectedHash != null && !string.Equals(config.HashFunction?.Name, expectedHash, StringComparison.Ordinal))
            throw new InvalidOperationException($"Expected hash '{expectedHash}', core selected '{config.HashFunction?.Name}'.");

        SourceEmitter emitter = _generator.CreateEmitter<TKey, TValue>(config, context);
        _lookup = emitter.Lookup;
        return backend.Compose(emitter.Emit(), render(emitter));
    }

    internal void ValidateFeatures(StructureCapability expected, bool keyed)
    {
        PreparedLookup lookup = _lookup ?? throw new InvalidOperationException("No lookup was prepared.");
        if (keyed && (lookup.Lookup.Contract.Values == null || !expected.HasFlag(StructureCapability.KeyValueLookup)))
            throw new InvalidOperationException("The keyed case did not retain its core value-lookup contract.");

        if (expected.HasFlag(StructureCapability.Enumeration) && lookup.Lookup.Contract.Enumeration == null)
            throw new InvalidOperationException("The backend dropped the core enumeration capability.");

        if (keyed && expected.HasFlag(StructureCapability.Enumeration) && lookup.Lookup.Contract.Enumeration?.ValueFunctionId == null)
            throw new InvalidOperationException("The backend dropped the core value-enumeration capability.");

        if (expected.HasFlag(StructureCapability.DirectAccess) && (lookup.KeyStorage == null || (lookup.Lookup.ValueType != null && lookup.ValueStorage == null)))
            throw new InvalidOperationException("The backend dropped the core direct-access capability.");
    }
}