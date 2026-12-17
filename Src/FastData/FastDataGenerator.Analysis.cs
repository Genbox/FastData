using System.Numerics;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Internal;

namespace Genbox.FastData;

public static partial class FastDataGenerator
{
    /// <summary>Analyzes an owned copy of numeric keys using immutable settings without rendering source. Automatic selection constructs the chosen structure to confirm it is buildable; an explicitly requested structure is constructed on first render.</summary>
    public static GenerationInfo<TKey> Analyze<TKey>(ReadOnlyMemory<TKey> keys, NumericDataConfig config) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey> =>
        Analyze(keys, config, CancellationToken.None);

    /// <summary>Analyzes numeric keys with cancellation scoped to this request.</summary>
    public static GenerationInfo<TKey> Analyze<TKey>(ReadOnlyMemory<TKey> keys, NumericDataConfig config, CancellationToken token) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
    {
        ArgumentNullException.ThrowIfNull(config);
        token.ThrowIfCancellationRequested();
        ReadOnlyMemory<TKey> owned = keys.ToArray();
        NumericAnalysis<TKey> analysis = new NumericAnalysis<TKey>();
        Dictionary<StructureType, GenerationInfo<TKey>> candidates = new Dictionary<StructureType, GenerationInfo<TKey>>();
        return AnalyzeCandidate(config.StructureTypeOverride, token);

        GenerationInfo<TKey> AnalyzeCandidate(StructureType structure, CancellationToken requestToken)
        {
            lock (analysis)
            {
                requestToken.ThrowIfCancellationRequested();
                if (candidates.TryGetValue(structure, out GenerationInfo<TKey>? existing))
                    return existing;

                NumericDataConfig candidate = config.StructureTypeOverride == structure ? config : config with { StructureTypeOverride = structure };
                PreparedGeneration<TKey, byte> prepared = PrepareNumeric(owned, ReadOnlyMemory<byte>.Empty, false, candidate, analysis: analysis, token: requestToken);
                GenerationInfo<TKey> info = prepared.ToInfo(AnalyzeCandidate, analysis);
                requestToken.ThrowIfCancellationRequested();
                candidates.Add(structure, info);
                return info;
            }
        }
    }

    /// <summary>Analyzes numeric keys, copying the input.</summary>
    public static GenerationInfo<TKey> Analyze<TKey>(TKey[] keys, NumericDataConfig config) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey> => Analyze((ReadOnlyMemory<TKey>)keys, config);

    /// <summary>Analyzes numeric keys with cancellation, copying the input.</summary>
    public static GenerationInfo<TKey> Analyze<TKey>(TKey[] keys, NumericDataConfig config, CancellationToken token) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey> => Analyze((ReadOnlyMemory<TKey>)keys, config, token);

    /// <summary>Analyzes an owned copy of string keys using immutable settings for the specified encoding.</summary>
    public static GenerationInfo<string> Analyze(ReadOnlyMemory<string> keys, StringDataConfig config, GeneratorEncoding encoding = GeneratorEncoding.Utf16CodeUnits) =>
        Analyze(keys, config, encoding, CancellationToken.None);

    /// <summary>Analyzes string keys for the specified encoding with cancellation scoped to this request.</summary>
    public static GenerationInfo<string> Analyze(ReadOnlyMemory<string> keys, StringDataConfig config, GeneratorEncoding encoding, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(config);
        token.ThrowIfCancellationRequested();
        ReadOnlyMemory<string> owned = keys.ToArray();
        StringAnalysis analysis = new StringAnalysis();
        Dictionary<StructureType, GenerationInfo<string>> candidates = new Dictionary<StructureType, GenerationInfo<string>>();
        return AnalyzeCandidate(config.StructureTypeOverride, token);

        GenerationInfo<string> AnalyzeCandidate(StructureType structure, CancellationToken requestToken)
        {
            lock (analysis)
            {
                requestToken.ThrowIfCancellationRequested();
                if (candidates.TryGetValue(structure, out GenerationInfo<string>? existing))
                    return existing;

                StringDataConfig candidate = config.StructureTypeOverride == structure ? config : config with { StructureTypeOverride = structure };
                PreparedGeneration<string, byte> prepared = PrepareString(owned, ReadOnlyMemory<byte>.Empty, false, candidate, encoding, analysis: analysis, token: requestToken);
                GenerationInfo<string> info = prepared.ToInfo(AnalyzeCandidate, analysis);
                requestToken.ThrowIfCancellationRequested();
                candidates.Add(structure, info);
                return info;
            }
        }
    }

    /// <summary>Describes another structure while reusing the input analysis and compatible hash results.</summary>
    public static GenerationInfo Analyze(GenerationInfo info, StructureType structure) => Analyze(info, structure, CancellationToken.None);

    /// <summary>Analyzes another structure without tying the shared analysis to this request's token.</summary>
    public static GenerationInfo Analyze(GenerationInfo info, StructureType structure, CancellationToken token) => info.AnalyzeCandidate(structure, token);

    /// <summary>Describes another structure while retaining the key type.</summary>
    public static GenerationInfo<TKey> Analyze<TKey>(GenerationInfo<TKey> info, StructureType structure) => Analyze(info, structure, CancellationToken.None);

    /// <summary>Analyzes another structure with cancellation while retaining the key type.</summary>
    public static GenerationInfo<TKey> Analyze<TKey>(GenerationInfo<TKey> info, StructureType structure, CancellationToken token) => (GenerationInfo<TKey>)info.AnalyzeCandidate(structure, token);

    /// <summary>Generates a membership lookup using prepared analysis. Repeated calls reuse constructed tables.</summary>
    public static GenerationResult Generate(GenerationInfo info, ICodeGenerator generator) => Generate(info, generator, CancellationToken.None);

    /// <summary>Generates a membership lookup using prepared analysis, observing cancellation while the structure is constructed.</summary>
    public static GenerationResult Generate(GenerationInfo info, ICodeGenerator generator, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(generator);
        return new GenerationResult(info.Render(generator, token), info);
    }
}