using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Numerics;
using System.Reflection;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.EarlyExits;
using Genbox.FastData.Generators.Expressions;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis;
using Genbox.FastData.Internal.Analysis.Properties;
using Genbox.FastData.Internal.Misc;
using Genbox.FastData.Internal.Structures;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Genbox.FastData;

/// <summary>Generates source code for static lookup data structures.</summary>
[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters")]
[SuppressMessage("Major Code Smell", "S4136:Method overloads should be grouped together", Justification = "The public overloads are grouped by numeric and string generation workflows, which keeps the related documentation and implementations together.")]
public static partial class FastDataGenerator
{
    /// <summary>Generates source code for a membership lookup over numeric keys. The lookup is exact unless <see cref="DataConfig.AllowApproximation" /> is enabled.</summary>
    /// <typeparam name="TKey">The numeric key type.</typeparam>
    /// <param name="keys">The keys to include in the generated lookup.</param>
    /// <param name="fdCfg">The numeric data configuration.</param>
    /// <param name="generator">The target-language code generator.</param>
    /// <param name="factory">Optional logger factory used to report generation decisions.</param>
    /// <returns>The generated source code and the selected structure and early exits.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is <see langword="null" />.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the input is empty, contains unsupported values, or uses an unsupported key type.</exception>
    public static NumericGenerationResult Generate<TKey>(ReadOnlyMemory<TKey> keys, NumericDataConfig fdCfg, ICodeGenerator generator, ILoggerFactory? factory = null) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
    {
        ArgumentNullException.ThrowIfNull(fdCfg);
        ArgumentNullException.ThrowIfNull(generator);

        return GenerateNumericInternal(keys, ReadOnlyMemory<byte>.Empty, false, fdCfg, generator, factory);
    }

    /// <summary>Generates source code for a membership lookup over numeric keys. The lookup is exact unless <see cref="DataConfig.AllowApproximation" /> is enabled.</summary>
    /// <typeparam name="TKey">The numeric key type.</typeparam>
    /// <param name="keys">The keys to include in the generated lookup.</param>
    /// <param name="fdCfg">The numeric data configuration.</param>
    /// <param name="generator">The target-language code generator.</param>
    /// <param name="factory">Optional logger factory used to report generation decisions.</param>
    /// <returns>The generated source code and the selected structure and early exits.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is <see langword="null" />.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the input is empty, contains unsupported values, or uses an unsupported key type.</exception>
    public static NumericGenerationResult Generate<TKey>(TKey[] keys, NumericDataConfig fdCfg, ICodeGenerator generator, ILoggerFactory? factory = null) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(fdCfg);
        ArgumentNullException.ThrowIfNull(generator);

        return GenerateNumericInternal((ReadOnlyMemory<TKey>)keys, ReadOnlyMemory<byte>.Empty, false, fdCfg, generator, factory);
    }

    /// <summary>Generates source code for an exact key/value lookup over numeric keys.</summary>
    /// <typeparam name="TKey">The numeric key type.</typeparam>
    /// <typeparam name="TValue">The value type returned for matching keys.</typeparam>
    /// <param name="keys">The keys to include in the generated lookup.</param>
    /// <param name="values">The values associated with <paramref name="keys" />.</param>
    /// <param name="fdCfg">The numeric data configuration.</param>
    /// <param name="generator">The target-language code generator.</param>
    /// <param name="factory">Optional logger factory used to report generation decisions.</param>
    /// <returns>The generated source code and the selected structure and early exits.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is <see langword="null" />.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the input is empty, key/value counts differ, contains unsupported values, or uses an unsupported key type.</exception>
    public static NumericGenerationResult GenerateKeyed<TKey, TValue>(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values, NumericDataConfig fdCfg, ICodeGenerator generator, ILoggerFactory? factory = null) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
    {
        ArgumentNullException.ThrowIfNull(fdCfg);
        ArgumentNullException.ThrowIfNull(generator);

        return GenerateNumericInternal(keys, values, true, fdCfg, generator, factory);
    }

    /// <summary>Generates source code for an exact key/value lookup over numeric keys.</summary>
    /// <typeparam name="TKey">The numeric key type.</typeparam>
    /// <typeparam name="TValue">The value type returned for matching keys.</typeparam>
    /// <param name="keys">The keys to include in the generated lookup.</param>
    /// <param name="values">The values associated with <paramref name="keys" />.</param>
    /// <param name="fdCfg">The numeric data configuration.</param>
    /// <param name="generator">The target-language code generator.</param>
    /// <param name="factory">Optional logger factory used to report generation decisions.</param>
    /// <returns>The generated source code and the selected structure and early exits.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is <see langword="null" />.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the input is empty, key/value counts differ, contains unsupported values, or uses an unsupported key type.</exception>
    public static NumericGenerationResult GenerateKeyed<TKey, TValue>(TKey[] keys, TValue[] values, NumericDataConfig fdCfg, ICodeGenerator generator, ILoggerFactory? factory = null) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(fdCfg);
        ArgumentNullException.ThrowIfNull(generator);

        return GenerateNumericInternal((ReadOnlyMemory<TKey>)keys, (ReadOnlyMemory<TValue>)values, true, fdCfg, generator, factory);
    }

    /// <summary>Generates source code for a membership lookup over string keys. The lookup is exact unless <see cref="DataConfig.AllowApproximation" /> is enabled.</summary>
    /// <param name="keys">The string keys to include in the generated lookup.</param>
    /// <param name="fdCfg">The string data configuration.</param>
    /// <param name="generator">The target-language code generator.</param>
    /// <param name="factory">Optional logger factory used to report generation decisions.</param>
    /// <returns>The generated source code and the selected structure and early exits.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is <see langword="null" />.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the input is empty, contains null or empty strings, or is incompatible with the generator encoding.</exception>
    public static StringGenerationResult Generate(ReadOnlyMemory<string> keys, StringDataConfig fdCfg, ICodeGenerator generator, ILoggerFactory? factory = null)
    {
        ArgumentNullException.ThrowIfNull(fdCfg);
        ArgumentNullException.ThrowIfNull(generator);

        return GenerateStringInternal(keys, ReadOnlyMemory<byte>.Empty, false, fdCfg, generator, factory);
    }

    /// <summary>Generates source code for a membership lookup over string keys. The lookup is exact unless <see cref="DataConfig.AllowApproximation" /> is enabled.</summary>
    /// <param name="keys">The string keys to include in the generated lookup.</param>
    /// <param name="fdCfg">The string data configuration.</param>
    /// <param name="generator">The target-language code generator.</param>
    /// <param name="factory">Optional logger factory used to report generation decisions.</param>
    /// <returns>The generated source code and the selected structure and early exits.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is <see langword="null" />.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the input is empty, contains null or empty strings, or is incompatible with the generator encoding.</exception>
    public static StringGenerationResult Generate(string[] keys, StringDataConfig fdCfg, ICodeGenerator generator, ILoggerFactory? factory = null)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(fdCfg);
        ArgumentNullException.ThrowIfNull(generator);

        return GenerateStringInternal(new ReadOnlyMemory<string>(keys), ReadOnlyMemory<byte>.Empty, false, fdCfg, generator, factory);
    }

    /// <summary>Generates source code for an exact key/value lookup over string keys.</summary>
    /// <typeparam name="TValue">The value type returned for matching keys.</typeparam>
    /// <param name="keys">The string keys to include in the generated lookup.</param>
    /// <param name="values">The values associated with <paramref name="keys" />.</param>
    /// <param name="fdCfg">The string data configuration.</param>
    /// <param name="generator">The target-language code generator.</param>
    /// <param name="factory">Optional logger factory used to report generation decisions.</param>
    /// <returns>The generated source code and the selected structure and early exits.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is <see langword="null" />.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the input is empty, key/value counts differ, contains null or empty strings, or is incompatible with the generator encoding.</exception>
    public static StringGenerationResult GenerateKeyed<TValue>(ReadOnlyMemory<string> keys, ReadOnlyMemory<TValue> values, StringDataConfig fdCfg, ICodeGenerator generator, ILoggerFactory? factory = null)
    {
        ArgumentNullException.ThrowIfNull(fdCfg);
        ArgumentNullException.ThrowIfNull(generator);

        return GenerateStringInternal(keys, values, true, fdCfg, generator, factory);
    }

    /// <summary>Generates source code for an exact key/value lookup over string keys.</summary>
    /// <typeparam name="TValue">The value type returned for matching keys.</typeparam>
    /// <param name="keys">The string keys to include in the generated lookup.</param>
    /// <param name="values">The values associated with <paramref name="keys" />.</param>
    /// <param name="fdCfg">The string data configuration.</param>
    /// <param name="generator">The target-language code generator.</param>
    /// <param name="factory">Optional logger factory used to report generation decisions.</param>
    /// <returns>The generated source code and the selected structure and early exits.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is <see langword="null" />.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the input is empty, key/value counts differ, contains null or empty strings, or is incompatible with the generator encoding.</exception>
    public static StringGenerationResult GenerateKeyed<TValue>(string[] keys, TValue[] values, StringDataConfig fdCfg, ICodeGenerator generator, ILoggerFactory? factory = null)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(fdCfg);
        ArgumentNullException.ThrowIfNull(generator);

        return GenerateStringInternal(new ReadOnlyMemory<string>(keys), (ReadOnlyMemory<TValue>)values, true, fdCfg, generator, factory);
    }

    private static StringGenerationResult GenerateStringInternal<TValue>(ReadOnlyMemory<string> keys, ReadOnlyMemory<TValue> values, bool hasValues, StringDataConfig cfg, ICodeGenerator generator, ILoggerFactory? factory = null)
    {
        PreparedGeneration<string, TValue> prepared = PrepareString(keys, values, hasValues, cfg, generator.Encoding, factory);
        return new StringGenerationResult(prepared.Render(generator), prepared.EarlyExitNames, prepared.StringHashName, prepared.Configuration.StructureType);
    }

    private static PreparedGeneration<string, TValue> PrepareString<TValue>(ReadOnlyMemory<string> keys, ReadOnlyMemory<TValue> values, bool hasValues, StringDataConfig cfg, GeneratorEncoding encoding, ILoggerFactory? factory = null, StringAnalysis? analysis = null)
    {
        if (keys.Length == 0)
            throw new InvalidOperationException("No data provided. Please provide at least one item to generate code for.");

        if (hasValues && keys.Length != values.Length)
            throw new InvalidOperationException("The number of values does not match the number of keys.");

        StructureCapability requiredCapabilities = GetRequiredCapabilities(cfg, hasValues);

        factory ??= NullLoggerFactory.Instance;

        ILogger logger = factory.CreateLogger(typeof(FastDataGenerator));

        // Validate keys before deduplication so failures identify the original input.
        foreach (string? key in keys.Span)
        {
            if (key == null)
                throw new InvalidOperationException("Keys cannot contain null values.");

            if (key.Length == 0)
                throw new InvalidOperationException("Keys cannot contain empty strings.");
        }

        StringComparer comparer = cfg.IgnoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        IComparer<string> sortComparer = comparer;

        // Sort in the same order as the generated lookup: UTF-8 byte order differs from .NET's
        // UTF-16 ordinal order for supplementary characters, and ASCII lowercase folding changes punctuation ordering.
        if (encoding == GeneratorEncoding.Utf8Bytes)
            sortComparer = cfg.IgnoreCase ? Utf8StringComparer.AsciiIgnoreCase : Utf8StringComparer.Ordinal;

        int oldCount = keys.Length;

        if (analysis?.Keys is ReadOnlyMemory<string> preparedKeys)
            keys = preparedKeys;
        else
        {
            Deduplication.DeduplicateStringKeys(cfg, ref keys, ref values, comparer, sortComparer);
            analysis?.Keys = keys;
        }

        int newCount = keys.Length;

        if (oldCount == newCount)
            LogNumberOfKeys(logger, oldCount);
        else
            LogNumberOfUniqueKeys(logger, oldCount, newCount);

        LogKeyType(logger, nameof(String));

        StringAnalysis state = analysis ?? new StringAnalysis();
        StringKeyProperties props = state.Properties ??= KeyAnalyzer.GetStringProperties(keys.Span, cfg.IgnoreCase, encoding);

        if (cfg.IgnoreCase && !props.CharacterData.AllAscii)
            throw new InvalidOperationException("IgnoreCase is only supported for ASCII string keys.");

        if (!props.CharacterData.AllAscii && encoding == GeneratorEncoding.AsciiBytes)
            throw new InvalidOperationException("Your data has non-ASCII in it, and the generator is set to produce an ASCII API. That's not supported.");

        LogMinMaxLength(logger, props.LengthData.MinByteLength, props.LengthData.MaxByteLength);

        StringHashInfo? cacheHashInfo = null;
        IEnumerable<IEarlyExit> cacheHashExits = [];
        string? stringHashName = null;

        (StructureType structureType, IStructure<string, TValue, IContext> structure, StructureInfo structureInfo, IContext? res) = cfg.StructureTypeOverride != StructureType.Auto ? CreateSelectedStringStructure(cfg.StructureTypeOverride) : CreateBestStringStructure();
        LogStructureType(logger, structureType.ToString());

        IEarlyExit[] analysisExits = StringEarlyExits.GetExits(structureType, props, cfg.EarlyExitConfig, cfg.IgnoreCase, (uint)keys.Length);
        List<IEarlyExit> mandatoryExits = new List<IEarlyExit>();

        // Hash analysis populates mandatory exits during structure selection.
        mandatoryExits.AddRange(cacheHashExits); // From hash functions
        mandatoryExits.AddRange(structureInfo.MandatoryExits); // From the structure

        List<IEarlyExit> earlyExits = EarlyExitPipeline.CombineAndDedup(mandatoryExits, analysisExits);

        if (cfg.EarlyExitConfig.Optimize)
            EarlyExitPipeline.Optimize(earlyExits);

        UsedFunctionVisitor usedVisitor = new UsedFunctionVisitor();

        ParameterExpression inputKey = Parameter(typeof(string), "key");

        // All exits use "key" - length and char exits are adjusted to work on the original key
        AnnotatedExpr[] exprs = EarlyExitPipeline.Annotate(earlyExits, inputKey, usedVisitor);

        // Only emit the length allocation when it is actually referenced: either by an early exit that uses Length(), or by a hash function that takes length as a parameter.
        // We don't have any system-wide mandatory early exits, and only some structures are hash based. It makes this the path of least resistance.
        bool needsLength = usedVisitor.Functions.HasFlag(GeneratorFunction.Length) || cacheHashInfo != null;
        AnnotatedExpr[] mandatoryExprs = needsLength ? GetMandatoryExpressions(inputKey).ToArray() : [];

        // Now we transform the expressions into more efficient representations
        AnnotatedExpr[] combinedExprs = mandatoryExprs.Concat(exprs).ToArray();
        AnnotatedExpr[] transformed = ExpressionHelper.Transform(combinedExprs,
        [
            new AllocationGatherTransform(),
            new DeduplicateAllocationTransform()
        ]).ToArray();

        if (cfg.EarlyExitConfig.Optimize)
            EarlyExitPipeline.OptimizeExpressions(transformed);

        foreach (AnnotatedExpr expr in transformed)
            usedVisitor.Visit(expr.Expression);

        // Visit the hash expression so that ReadU8/U16/U32/U64 helpers used by the hash are included in the generated source
        if (cacheHashInfo != null)
            usedVisitor.Visit(cacheHashInfo.Expression);

        StringGeneratorConfig genCfg = new StringGeneratorConfig(structureType, (uint)keys.Length, props.LengthData.LengthRanges.Min, props.LengthData.LengthRanges.Max, cfg.IgnoreCase, props.CharacterData.CharacterClasses, encoding, transformed, cfg.TypeReductionEnabled, cacheHashInfo, usedVisitor.Functions, requiredCapabilities) { ValuesMayBeNull = ContainsNull(values.Span) };
        string[] earlyExitNames = earlyExits.Select(x => x.GetType().Name).ToArray();
        return new PreparedGeneration<string, TValue>(keys, genCfg, structureInfo, res, earlyExitNames, stringHashName, () => structure.Create(keys, values), KeyStorageInfo.Strings(keys.Span));

        IEnumerable<AnnotatedExpr> GetMandatoryExpressions(ParameterExpression key)
        {
            // This produces an allocation for length: int length = key.Length;
            // It is needed for length-based early exits and for hash functions, where length is passed as a parameter.
            // The caller guards this so it is only invoked when length is actually referenced.

            MethodInfo methodInfo = typeof(GeneratorFunctions).GetMethod(nameof(GeneratorFunctions.Length), [typeof(string)])!;
            ParameterExpression length = Variable(typeof(int), "length");
            return [AnnotatedExpr.Allocation(Assign(length, Call(methodInfo, key)))];
        }

        (StructureType StructureType, IStructure<string, TValue, IContext> Structure, StructureInfo Info, IContext? Context) CreateSelectedStringStructure(StructureType selectedType)
        {
            IStructure<string, TValue, IContext> selectedStructure = StringStructureFactory<TValue>(selectedType, props, () => EnsureHashData(keys.Span, selectedType), encoding);
            StructureInfo info = selectedStructure.GetInfo(keys);
            ValidateCapabilities(selectedType, info, requiredCapabilities);

            if (!info.IsSuccess)
                throw new InvalidOperationException(string.Join(Environment.NewLine, info.Errors));

            IContext? selectedContext = analysis == null ? selectedStructure.Create(keys, values) : null;
            if (analysis == null && selectedContext == null)
                throw new InvalidOperationException($"Could not construct the requested structure {selectedType}.");

            return (selectedType, selectedStructure, info, selectedContext);
        }

        (StructureType StructureType, IStructure<string, TValue, IContext> Structure, StructureInfo Info, IContext? Context) CreateBestStringStructure()
        {
            StructureConfig structureConfig = cfg.StructureConfig;

            while (true)
            {
                StructureType selectedType = StringStructures.GetBest(keys, hasValues, props.LengthData.LengthRanges.Min, props.LengthData.LengthRanges.Max, cfg.AllowApproximation, props.LengthData.UniqueLengths, structureConfig, x => EnsureHashData(x.Span));
                IStructure<string, TValue, IContext> selectedStructure = StringStructureFactory<TValue>(selectedType, props, () => EnsureHashData(keys.Span, selectedType), encoding);
                StructureInfo info = selectedStructure.GetInfo(keys);

                if (info.IsSuccess && (info.Capabilities & requiredCapabilities) == requiredCapabilities)
                {
                    IContext? selectedContext = selectedStructure.Create(keys, values);
                    if (selectedContext != null)
                        return (selectedType, selectedStructure, info, selectedContext);
                }

                structureConfig = structureConfig.WithoutStructure(selectedType);
            }
        }

        HashData EnsureHashData(ReadOnlySpan<string> keySpan, StructureType selectedType = StructureType.HashTable)
        {
            if (!state.Hashes.TryGetValue(selectedType, out StringHashAnalysis? hash))
            {
                hash = GetStringHash(keySpan, selectedType);
                state.AddHash(selectedType, hash);
            }

            cacheHashInfo = hash.Info;
            cacheHashExits = hash.MandatoryExits;
            stringHashName = hash.ImplementationName;
            return state.GetHashData(hash, cfg);
        }

        StringHashAnalysis GetStringHash(ReadOnlySpan<string> keySpan, StructureType selectedType)
        {
            Candidate candidate;

            if (selectedType == StructureType.BloomFilter)
                candidate = new Candidate(new Djb2StringHash(encoding, cfg.IgnoreCase), 0, 0);
            else if (selectedType == StructureType.ConstMap)
                candidate = new Candidate(XxHash64StringHash.GetInstance(encoding, cfg.IgnoreCase), 0, 0);
            else if (cfg.StringAnalyzerConfig != null)
            {
                candidate = HashBenchmark.GetBestHash(keySpan, props, cfg.StringAnalyzerConfig, factory, encoding, cfg.StringAnalyzerConfig.IncludeDefaultHash, cfg.IgnoreCase);
                LogStringHashFitness(logger, candidate.Fitness);
            }
            else
            {
                // When string analysis is disabled, we still produce an expression that needs compilation. This is because the hashes are produced in FastData's core
                // and the generated code's hash function must match, otherwise the generated hashes will be different from the runtime's hashes.
                candidate = new Candidate(DefaultStringHash.GetInstance(encoding, cfg.IgnoreCase), 0, 0);
            }

            IStringHash stringHash = candidate.StringHash;
            Expression<StringHashFunc> expression = candidate.Expression;
            StringHashFunc hashFunc = candidate.GetHashFunc();
            IEarlyExit[] hashExits = stringHash.GetMandatoryExits().ToArray();

            byte[] buffer = new byte[props.LengthData.MaxByteLength];

            ulong[] hashCodes = new ulong[keySpan.Length];

            for (int i = 0; i < keySpan.Length; i++)
            {
                int byteCount = StringHelper.GetBytes(keySpan[i], buffer, encoding);
                hashCodes[i] = hashFunc(buffer, byteCount);
            }

            return new StringHashAnalysis(hashFunc, new StringHashInfo(expression, stringHash.AdditionalData, stringHash.Name), hashExits, stringHash.GetType().Name, hashCodes);
        }
    }

    private static IStructure<string, TValue, IContext> StringStructureFactory<TValue>(StructureType type, StringKeyProperties props, Func<HashData> getHashData, GeneratorEncoding encoding) => type switch
    {
        StructureType.Array => new ArrayStructure<string, TValue>(),
        StructureType.BinarySearch => new BinarySearchStructure<string, TValue>(),
        StructureType.BloomFilter => new BloomFilterStructure<string, TValue>(getHashData()),
        StructureType.Conditional => new ConditionalStructure<string, TValue>(),
        StructureType.ConstMap => new ConstMapStructure<string, TValue>(getHashData()),
        StructureType.HashTable => new HashTableStructure<string, TValue>(getHashData(), false),
        StructureType.HashTableCompact => new HashTableCompactStructure<string, TValue>(getHashData(), false),
        StructureType.HashTablePerfect => new HashTablePerfectStructure<string, TValue>(getHashData(), false),
        StructureType.Hyble => new HybleStructure<string, TValue>(getHashData(), true),
        StructureType.KeyLength => new KeyLengthStructure<TValue>(props.LengthData.LengthRanges.Min, props.LengthData.LengthRanges.Max, encoding),
        StructureType.SingleValue => new SingleValueStructure<string, TValue>(),
        _ => throw new InvalidOperationException($"Unsupported DataStructure {type}")
    };

    private static NumericGenerationResult GenerateNumericInternal<TKey, TValue>(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values, bool hasValues, NumericDataConfig cfg, ICodeGenerator generator, ILoggerFactory? factory = null) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
    {
        PreparedGeneration<TKey, TValue> prepared = PrepareNumeric(keys, values, hasValues, cfg, factory);
        return new NumericGenerationResult(prepared.Render(generator), prepared.EarlyExitNames, prepared.Configuration.StructureType);
    }

    private static PreparedGeneration<TKey, TValue> PrepareNumeric<TKey, TValue>(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values, bool hasValues, NumericDataConfig cfg, ILoggerFactory? factory = null, NumericAnalysis<TKey>? analysis = null) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
    {
        if (keys.IsEmpty)
            throw new InvalidOperationException("No data provided. Please provide at least one item to generate code for.");

        if (hasValues && keys.Length != values.Length)
            throw new InvalidOperationException("The number of values does not match the number of keys.");

        StructureCapability requiredCapabilities = GetRequiredCapabilities(cfg, hasValues);

        Type type = typeof(TKey);

        if (type != typeof(char) && type != typeof(sbyte) && type != typeof(byte) && type != typeof(short) && type != typeof(ushort) && type != typeof(int) && type != typeof(uint) && type != typeof(long) && type != typeof(ulong) && type != typeof(float) && type != typeof(double))
            throw new InvalidOperationException($"Unsupported data type: {type.Name}");

        foreach (TKey key in keys.Span)
        {
            if (!TKey.IsFinite(key))
                throw new InvalidOperationException("Keys cannot contain NaN or Infinity values.");
        }

        factory ??= NullLoggerFactory.Instance;
        ILogger logger = factory.CreateLogger(typeof(FastDataGenerator));
        LogKeyType(logger, type.Name);

        int oldCount = keys.Length;

        if (analysis?.Keys is ReadOnlyMemory<TKey> preparedKeys)
            keys = preparedKeys;
        else
        {
            Deduplication.DeduplicateNumericKeys(cfg, ref keys, ref values);
            if (analysis != null)
                analysis.Keys = keys;
        }

        int newCount = keys.Length;

        if (oldCount == newCount) // No duplicates removed
            LogNumberOfKeys(logger, oldCount);
        else // Duplicates removed
            LogNumberOfUniqueKeys(logger, oldCount, newCount);

        NumericAnalysis<TKey> state = analysis ?? new NumericAnalysis<TKey>();
        NumericKeyProperties<TKey> props = state.Properties ??= KeyAnalyzer.GetNumericProperties(keys);
        LogMinMaxValues(logger, props.DataRanges.Min, props.DataRanges.Max);

        (StructureType structureType, IStructure<TKey, TValue, IContext> structure, StructureInfo structureInfo, IContext? ctx) = cfg.StructureTypeOverride != StructureType.Auto ? CreateSelectedNumericStructure(cfg.StructureTypeOverride) : CreateBestNumericStructure();
        LogStructureType(logger, structureType.ToString());

        // Early exits are generated from numeric properties and then merged with checks required by the structure itself.
        IEarlyExit[] exitsAnalyzed = NumericEarlyExits<TKey>.GetExits(structureType, keys, props.DataRanges, props.Range, props.BitMask, (uint)keys.Length, cfg.EarlyExitConfig);
        List<IEarlyExit> exits = EarlyExitPipeline.CombineAndDedup(structureInfo.MandatoryExits, exitsAnalyzed);

        if (cfg.EarlyExitConfig.Optimize)
            EarlyExitPipeline.Optimize(exits);

        // Convert the early exits into a set of annotated expressions. We assume the input is called "key".
        ParameterExpression inputKey = Parameter(typeof(TKey), "key");
        AnnotatedExpr[] exprs = EarlyExitPipeline.Annotate(exits, inputKey);

        if (cfg.EarlyExitConfig.Optimize)
            EarlyExitPipeline.OptimizeExpressions(exprs);

        string[] earlyExitNames = exits.Select(x => x.GetType().Name).ToArray();

        // NaN must miss even when optional early exits are disabled, before ordering or interpolation.
        if ((type == typeof(float) || type == typeof(double)) && structureType is not (StructureType.HashTable or StructureType.HashTableCompact or StructureType.HashTablePerfect))
        {
            Expression reject = NotEqual(inputKey, inputKey);

            // PGM's predicted position must not overflow on infinity or distant finite queries.
            if (structureType == StructureType.Pgm)
                reject = OrElse(reject, OrElse(LessThan(inputKey, Constant(props.DataRanges.Min, type)), GreaterThan(inputKey, Constant(props.DataRanges.Max, type))));
            exprs = [AnnotatedExpr.EarlyExit(reject), .. exprs];
            earlyExitNames = [structureType == StructureType.Pgm ? "NaNOrOutOfRangeEarlyExit" : "NaNEarlyExit", .. earlyExitNames];
        }

        NumericGeneratorConfig genCfg = NumericGeneratorConfigFactory.Create(structureType, (uint)keys.Length, props.DataRanges.Min, props.DataRanges.Max, exprs, cfg.TypeReductionEnabled, props.HasZero, requiredCapabilities, ContainsNull(values.Span));
        return new PreparedGeneration<TKey, TValue>(keys, genCfg, structureInfo, ctx, earlyExitNames, null, () => structure.Create(keys, values), KeyStorageInfo.Numeric<TKey>());

        (StructureType StructureType, IStructure<TKey, TValue, IContext> Structure, StructureInfo Info, IContext? Context) CreateSelectedNumericStructure(StructureType selType)
        {
            IStructure<TKey, TValue, IContext> selStruct = NumericStructureFactory<TKey, TValue>(cfg, selType, props, () => EnsureNumericHash(keys.Span, selType));
            StructureInfo info = selStruct.GetInfo(keys);
            ValidateCapabilities(selType, info, requiredCapabilities);
            if (!info.IsSuccess)
                throw new InvalidOperationException(string.Join(Environment.NewLine, info.Errors));
            IContext? selCtx = analysis == null ? selStruct.Create(keys, values) : null;
            if (analysis == null && selCtx == null)
                throw new InvalidOperationException($"Could not construct the requested structure {selType}.");

            return (selType, selStruct, info, selCtx);
        }

        (StructureType StructureType, IStructure<TKey, TValue, IContext> Structure, StructureInfo Info, IContext? Context) CreateBestNumericStructure()
        {
            StructureConfig structureConfig = cfg.StructureConfig;

            while (true)
            {
                StructureType selType = NumericStructures<TKey>.GetBest(keys, hasValues, props.Density, cfg.AllowApproximation, props.DataRanges.Ranges.Count, props.Range,
                    cfg.StructureSettings.DenseIntegralValueMaxRangeFactor, structureConfig, x => EnsureNumericHash(x.Span));
                IStructure<TKey, TValue, IContext> selStruct = NumericStructureFactory<TKey, TValue>(cfg, selType, props, () => EnsureNumericHash(keys.Span, selType));
                StructureInfo info = selStruct.GetInfo(keys);

                if (info.IsSuccess && (info.Capabilities & requiredCapabilities) == requiredCapabilities)
                {
                    IContext? selCtx = selStruct.Create(keys, values);
                    if (selCtx != null)
                        return (selType, selStruct, info, selCtx);
                }

                structureConfig = structureConfig.WithoutStructure(selType);
            }
        }

        HashData EnsureNumericHash(ReadOnlySpan<TKey> keySpan, StructureType selectedType = StructureType.HashTable)
        {
            if (!state.Hashes.TryGetValue(selectedType, out NumericHashAnalysis? hash))
            {
                NumericHashInfo? info = selectedType == StructureType.BloomFilter ? AvalancheNumericHash.Info : null;
                ulong[] hashCodes = info == null
                    ? NumericHashing.Compute<TKey, DefaultNumericHash>(keySpan, props.HasZero)
                    : NumericHashing.Compute<TKey, AvalancheNumericHash>(keySpan, props.HasZero);
                hash = new NumericHashAnalysis(info, info?.Name ?? DefaultNumericHash.GetName(typeof(TKey)), hashCodes);
                state.AddHash(selectedType, hash);
            }

            return state.GetHashData(hash, cfg);
        }
    }

    private static IStructure<TKey, TValue, IContext> NumericStructureFactory<TKey, TValue>(DataConfig cfg, StructureType type, NumericKeyProperties<TKey> props, Func<HashData> getHashData) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey> => type switch
    {
        StructureType.Array => new ArrayStructure<TKey, TValue>(),
        StructureType.BinarySearch => new BinarySearchStructure<TKey, TValue>(),
        StructureType.BinarySearchInterpolation => new BinarySearchInterpolationStructure<TKey, TValue>(),
        StructureType.BitSet => new BitSetStructure<TKey, TValue>(props),
        StructureType.BloomFilter => new BloomFilterStructure<TKey, TValue>(getHashData()),
        StructureType.Conditional => new ConditionalStructure<TKey, TValue>(),
        StructureType.ConstMap => new ConstMapStructure<TKey, TValue>(getHashData()),
        StructureType.EliasFano => new EliasFanoStructure<TKey, TValue>(props.DataRanges.Min, props.DataRanges.Max, cfg.StructureSettings.EliasFanoSkipQuantum),
        StructureType.HashTable => new HashTableStructure<TKey, TValue>(getHashData(), NumericType<TKey>.IsInteger),
        StructureType.HashTableCompact => new HashTableCompactStructure<TKey, TValue>(getHashData(), NumericType<TKey>.IsInteger),
        StructureType.HashTablePerfect => new HashTablePerfectStructure<TKey, TValue>(getHashData(), NumericType<TKey>.IsInteger),
        StructureType.Hyble => new HybleStructure<TKey, TValue>(getHashData(), false),
        StructureType.Range => new RangeStructure<TKey, TValue>(props.DataRanges),
        StructureType.RrrBitVector => new RrrBitVectorStructure<TKey, TValue>(props.DataRanges.Min, props.DataRanges.Max, cfg.TypeReductionEnabled),
        StructureType.SingleValue => new SingleValueStructure<TKey, TValue>(),
        StructureType.Pgm => new PgmStructure<TKey, TValue>(cfg.StructureSettings.PgmEpsilon, cfg.StructureSettings.PgmEpsilonRecursive),
        _ => throw new InvalidOperationException($"Unsupported DataStructure {type}")
    };

    private static StructureCapability GetRequiredCapabilities(DataConfig cfg, bool hasValues)
    {
        if (!hasValues && cfg.RequiredCapability.HasFlag(StructureCapability.KeyValueLookup))
            throw new InvalidOperationException("KeyValueLookup requires values. Use GenerateKeyed or provide a values file.");

        StructureCapability capabilities = cfg.RequiredCapability | StructureCapability.Membership;

        if (hasValues)
            capabilities |= StructureCapability.KeyValueLookup;

        return capabilities;
    }

    private static void ValidateCapabilities(StructureType structureType, StructureInfo info, StructureCapability requiredCapabilities)
    {
        if ((info.Capabilities & requiredCapabilities) == requiredCapabilities)
            return;

        StructureCapability capabilities = info.Capabilities;
        throw new InvalidOperationException($"Structure {structureType} does not support the required functions {requiredCapabilities}. Supported functions: {capabilities}.");
    }

    private static bool ContainsNull<T>(ReadOnlySpan<T> values)
    {
        foreach (T value in values)
        {
            if (value is null)
                return true;
        }

        return false;
    }

    private sealed class UsedFunctionVisitor : ExpressionVisitor
    {
        internal GeneratorFunction Functions { get; private set; }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (!Enum.TryParse(node.Method.Name, false, out GeneratorFunction value))
                throw new InvalidOperationException($"The method '{node.Method.Name}' is unknown.");

            Functions |= value;

            // Every generator implements UnitAtAsciiLower on top of UnitAt, so the helper must be emitted too.
            if (value == GeneratorFunction.UnitAtAsciiLower)
                Functions |= GeneratorFunction.UnitAt;

            return base.VisitMethodCall(node);
        }
    }
}