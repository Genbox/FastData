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
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;
using Genbox.FastData.Library.Ir.Visiting;

namespace Genbox.FastData.Generator;

/// <summary>Prepares a lookup and renders it through a language backend.</summary>
public abstract class CodeGenerator(CodeGeneratorConfig config) : ICodeGenerator
{
    protected CodeGeneratorConfig Config { get; } = config;

    /// <summary>Cooperative cancellation for preparation and source emission by this generator.</summary>
    public CancellationToken CancellationToken { get; init; }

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

        CancellationToken.ThrowIfCancellationRequested();
        LoweredLookup lowered = ContextLowerer.Lower<TKey, TValue>(config, context, TextEncoding);
        bool conditionalLookup = context is ConditionalContext<TKey, TValue>;
        bool optimizeBitmapCursor = context is BitSetContext<TValue> { HasOccupancy: true };
        return Prepare(lowered, config.StructureType, optimizeEarlyExits: config.EarlyExits.Optimize, optimizeBitmapCursor: optimizeBitmapCursor, conditionalLookup: conditionalLookup);
    }

    /// <summary>Prepares a validated lookup using the target's text encoding and builtin support.</summary>
    protected PreparedLookup Prepare(FastDataProgram lookup)
    {
        if (lookup.Program.TextEncoding != TextEncoding)
            throw new ArgumentException("Program and backend text encodings must match.", nameof(lookup));

        return Prepare(new LoweredLookup(lookup, null, null));
    }

    private PreparedLookup Prepare(LoweredLookup lowered, StructureType? frontendStructure = null, bool optimizeEarlyExits = false, bool optimizeBitmapCursor = false, bool conditionalLookup = false)
    {
        CancellationToken.ThrowIfCancellationRequested();
        bool frontendLookup = frontendStructure.HasValue;
        IrProgram raw = lowered.Lookup.Program;
        List<IrCallable>? callables = null;
        if (lowered.EmissionFind is {} find)
        {
            callables = new List<IrCallable>(raw.Callables);
            callables[lowered.Lookup.Contract.FindFunctionId.Value] = find;
        }

        IrShortAsciiPrefixBuiltins? prefix = optimizeEarlyExits ? PreparePrefixBuiltins(raw, ref callables) : null;
        IrFunctionId? trailingZeroCount = optimizeBitmapCursor ? FindOrDeclareBuiltin(raw, IrBuiltinOperation.TrailingZeroCount, ref callables) : null;
        IrPackedStringScan.Bindings? packedScan = frontendStructure is StructureType.Array or StructureType.KeyLengthBuckets ? PreparePackedScan(raw, lowered, ref callables) : null;
        if (callables != null)
            raw = new IrProgram(callables.ToArray(), raw.Data, raw.Records, raw.TextEncoding);

        IrOptimizerOptions options = new IrOptimizerOptions
        {
            FuseAdjacentReturns = optimizeEarlyExits,
            RotateBitmapIndexes = frontendLookup && lowered.Lookup.KeyType == IrType.String,
            BitmapTrailingZeroCount = trailingZeroCount,
            XorUnitBitmap = optimizeEarlyExits,
            ShortAsciiPrefixBuiltins = prefix,
            ConditionalLookup = conditionalLookup ? (lowered.Lookup.Contract.FindFunctionId, lowered.Lookup.Contract.Values == null) : null,
            PackedStringScan = packedScan,
            BoundedBitmapMasks = optimizeEarlyExits && frontendStructure != StructureType.KeyLengthBuckets,
            FixedLengthHash = lowered.StringHashFunctionId is {} hash ? (lowered.Lookup.Contract.FindFunctionId, hash) : null,
            FunctionEffects = id => raw.ResolveCallable(id) is IrExternalFunction external && IrBuiltins.TryGetOperation(external.Symbol, out _)
                ? IrFunctionEffects.Pure
                : IrFunctionEffects.None
        };

        IrProgram optimized = IrOptimizer.Optimize(raw, options);
        CancellationToken.ThrowIfCancellationRequested();
        FastDataProgram emissionLookup = FastDataValidator.Validate(optimized, lowered.Lookup.Contract);
        IrFunctionId? replacedHash = optimized.Callables.Count > raw.Callables.Count ? options.FixedLengthHash?.Hash : null;
        IReadOnlySet<int>? unusedCallables = UnusedCallables(optimized, prefix, trailingZeroCount, replacedHash, packedScan);
        (IReadOnlyList<PreparedFunction> functions, IReadOnlyList<PreparedCall> calls, IrBuiltinOperation required) =
            FunctionPreparation.Run(emissionLookup.Program, "fdFunction", SupportedBuiltins, unusedCallables);
        return new PreparedLookup(lowered.Lookup, emissionLookup, functions, calls, required, frontendStructure?.ToString() ?? "Custom", Encoding, InlineArrayElements, lowered.KeyStorage, lowered.ValueStorage, lowered.InlineRecords, lowered.ClrRecords, lowered.ValuesMayBeNull, frontendLookup: frontendLookup, cancellationToken: CancellationToken);
    }

    private static IrShortAsciiPrefixBuiltins? PreparePrefixBuiltins(IrProgram program, ref List<IrCallable>? callables)
    {
        if (program.TextEncoding != IrTextEncoding.Utf8 || FindBuiltin(program.Callables, IrBuiltinOperation.TextEqualsAt) is not {} equalsAt)
            return null;

        IrFunctionId length = FindOrDeclareBuiltin(program, IrBuiltinOperation.TextLength, ref callables);
        IrFunctionId unitAt = FindOrDeclareBuiltin(program, IrBuiltinOperation.TextUnitAt, ref callables);
        IrFunctionId readU16 = FindOrDeclareBuiltin(program, IrBuiltinOperation.ReadU16LittleEndian, ref callables);
        return new IrShortAsciiPrefixBuiltins(length, unitAt, equalsAt, readU16);
    }

    private static IrPackedStringScan.Bindings? PreparePackedScan(IrProgram program, LoweredLookup lookup, ref List<IrCallable>? callables)
    {
        if (program.TextEncoding != IrTextEncoding.Utf16 || lookup.Lookup.KeyType != IrType.String || lookup.KeyStorage is not {} keys || FindBuiltin(program.Callables, IrBuiltinOperation.TextLength) is not {} length)
            return null;

        IrFunctionId readU16 = FindOrDeclareBuiltin(program, IrBuiltinOperation.ReadU16LittleEndian, ref callables);
        IrFunctionId readU32 = FindOrDeclareBuiltin(program, IrBuiltinOperation.ReadU32LittleEndian, ref callables);
        IrFunctionId readU64 = FindOrDeclareBuiltin(program, IrBuiltinOperation.ReadU64LittleEndian, ref callables);
        return new IrPackedStringScan.Bindings(lookup.Lookup.Contract.FindFunctionId, keys, length, readU16, readU32, readU64);
    }

    private static IrFunctionId FindOrDeclareBuiltin(IrProgram program, IrBuiltinOperation operation, ref List<IrCallable>? callables)
    {
        if (FindBuiltin(callables ?? program.Callables, operation) is {} existing)
            return existing;

        callables ??= new List<IrCallable>(program.Callables);
        IrFunctionSignature signature = IrBuiltins.GetSignature(operation, program.TextEncoding);
        IrFunctionId id = new IrFunctionId(callables.Count, signature.ReturnType);
        callables.Add(new IrExternalFunction(IrBuiltins.GetSymbol(operation), signature));
        return id;
    }

    private static IrFunctionId? FindBuiltin(IReadOnlyList<IrCallable> callables, IrBuiltinOperation operation)
    {
        string symbol = IrBuiltins.GetSymbol(operation);
        for (int i = 0; i < callables.Count; i++)
        {
            if (callables[i] is IrExternalFunction external && external.Symbol == symbol)
                return new IrFunctionId(i, external.Signature.ReturnType);
        }

        return null;
    }

    private static HashSet<int>? UnusedCallables(IrProgram program, IrShortAsciiPrefixBuiltins? prefix, IrFunctionId? trailingZeroCount, IrFunctionId? replacedHash, IrPackedStringScan.Bindings? packedScan)
    {
        if (prefix == null && trailingZeroCount == null && replacedHash == null && packedScan == null)
            return null;

        // Keep callable IDs in the IR while omitting declarations left unused by a rewrite.
        HashSet<int> unused = prefix is {} builtins ? [builtins.Length.Value, builtins.UnitAt.Value, builtins.EqualsAt.Value, builtins.ReadU16.Value] : [];

        if (trailingZeroCount is {} bitmap)
            unused.Add(bitmap.Value);

        if (replacedHash is {} hash)
            unused.Add(hash.Value);

        if (packedScan is {} scan)
        {
            unused.Add(scan.ReadU16.Value);
            unused.Add(scan.ReadU32.Value);
            unused.Add(scan.ReadU64.Value);
        }

        CallableReferences references = new CallableReferences(unused);
        foreach (IrFunction function in program.Callables.OfType<IrFunction>())
            references.Visit(function);

        return unused;
    }

    private sealed class CallableReferences(HashSet<int> unused) : IrWalker
    {
        public override void VisitCall(IrFunctionCallExpression call)
        {
            unused.Remove(call.FunctionId.Value);
            base.VisitCall(call);
        }
    }
}