using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Lowering;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Generator.Preparation;
using Genbox.FastData.Generator.Prepared;
using Genbox.FastData.Generator.Validation;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Generator;

/// <summary>Prepares a lookup and renders it through a language backend.</summary>
public abstract class CodeGenerator(CodeGeneratorConfig config) : ICodeGenerator
{
    protected CodeGeneratorConfig Config { get; } = config;
    public abstract IrBuiltinOperation SupportedBuiltins { get; }

    /// <summary>The corresponding portable text representation. Frontend positions must count code units.</summary>
    internal IrTextEncoding TextEncoding => Encoding switch
    {
        GeneratorEncoding.AsciiBytes or GeneratorEncoding.Utf8Bytes => IrTextEncoding.Utf8,
        GeneratorEncoding.Utf16CodeUnits => IrTextEncoding.Utf16,
        _ => throw new NotSupportedException($"Frontend encoding '{Encoding}' has no supported IR code-unit mapping.")
    };

    public GeneratorEncoding Encoding => Config.Encoding;

    public string Generate<TKey, TValue>(GeneratorConfigBase genCfg, IContext context) => CreateEmitter<TKey, TValue>(genCfg, context).Emit();

    public SourceEmitter CreateEmitter<TKey, TValue>(GeneratorConfigBase genCfg, IContext context) => CreateEmitter(Prepare<TKey, TValue>(genCfg, context));

    /// <summary>Prepares a directly built lookup and creates its language renderer.</summary>
    public SourceEmitter CreateEmitter(FastDataProgram lookup) => CreateEmitter(Prepare(lookup));

    /// <summary>Creates a language renderer for a prepared lookup.</summary>
    protected abstract SourceEmitter CreateEmitter(PreparedLookup lookup);

    /// <summary>Whether the backend inlines array elements in the initializer.</summary>
    protected virtual bool InlineArrayElements(IrArrayLiteral array, IReadOnlyList<PreparedRecord> records) => false;

    /// <summary>Builds a prepared lookup for the supplied backend, preserving a validated core program for reference execution.</summary>
    protected PreparedLookup Prepare<TKey, TValue>(GeneratorConfigBase config, IContext context)
    {
        if (config is StringGeneratorConfig text && text.Encoding != Encoding)
            throw new ArgumentException("Frontend and backend text encodings must match.", nameof(config));

        LoweredLookup lowered = ContextLowerer.Lower<TKey, TValue>(config, context, TextEncoding);
        return Prepare(lowered, config.StructureType.ToString());
    }

    /// <summary>Prepares a validated lookup using the target's text encoding and builtin support.</summary>
    protected PreparedLookup Prepare(FastDataProgram lookup)
    {
        if (lookup.Program.TextEncoding != TextEncoding)
            throw new ArgumentException("Program and backend text encodings must match.", nameof(lookup));

        return Prepare(new LoweredLookup(lookup, null, null), "Custom");
    }

    private PreparedLookup Prepare(LoweredLookup lowered, string structureName)
    {
        IrProgram raw = lowered.Lookup.Program;
        IrOptimizerOptions options = new IrOptimizerOptions
        {
            FunctionEffects = id => raw.ResolveCallable(id) is IrExternalFunction external && IrBuiltins.TryGetOperation(external.Symbol, out _)
                ? IrFunctionEffects.Pure
                : IrFunctionEffects.None
        };

        IrProgram optimized = IrOptimizer.Optimize(raw, options);
        FastDataProgram emissionLookup = FastDataValidator.Validate(optimized, lowered.Lookup.Contract);
        (IReadOnlyList<PreparedFunction> functions, IReadOnlyList<PreparedCall> calls, IrBuiltinOperation required) = FunctionPreparation.Run(emissionLookup.Program, "fdFunction", SupportedBuiltins);
        return new PreparedLookup(lowered.Lookup, functions, calls, required, structureName, Encoding, InlineArrayElements, lowered.KeyStorage, lowered.ValueStorage, lowered.InlineRecords, lowered.ClrRecords, lowered.ValuesMayBeNull);
    }
}