using System.Numerics;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Internal;

namespace Genbox.FastData;

public static partial class FastDataGenerator
{
    /// <summary>Analyzes an owned copy of numeric keys using immutable settings without rendering source. Automatic selection constructs the chosen structure to confirm it is buildable; an explicitly requested structure is constructed on first render.</summary>
    public static GenerationInfo<TKey> Analyze<TKey>(ReadOnlyMemory<TKey> keys, NumericDataConfig config) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
    {
        ArgumentNullException.ThrowIfNull(config);
        ReadOnlyMemory<TKey> owned = keys.ToArray();
        NumericAnalysis<TKey> analysis = new NumericAnalysis<TKey>();
        Dictionary<StructureType, GenerationInfo<TKey>> candidates = new Dictionary<StructureType, GenerationInfo<TKey>>();
        return AnalyzeCandidate(config.StructureTypeOverride);

        GenerationInfo<TKey> AnalyzeCandidate(StructureType structure)
        {
            lock (analysis)
            {
                if (candidates.TryGetValue(structure, out GenerationInfo<TKey>? existing))
                    return existing;

                NumericDataConfig candidate = config.StructureTypeOverride == structure ? config : config with { StructureTypeOverride = structure };
                PreparedGeneration<TKey, byte> prepared = PrepareNumeric(owned, ReadOnlyMemory<byte>.Empty, false, candidate, analysis: analysis);
                GenerationInfo<TKey> info = prepared.ToInfo(AnalyzeCandidate, analysis);
                candidates.Add(structure, info);
                return info;
            }
        }
    }

    /// <summary>Analyzes numeric keys, copying the input.</summary>
    public static GenerationInfo<TKey> Analyze<TKey>(TKey[] keys, NumericDataConfig config) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey> => Analyze((ReadOnlyMemory<TKey>)keys, config);

    /// <summary>Analyzes an owned copy of string keys using immutable settings for the specified encoding.</summary>
    public static GenerationInfo<string> Analyze(ReadOnlyMemory<string> keys, StringDataConfig config, GeneratorEncoding encoding = GeneratorEncoding.Utf16CodeUnits)
    {
        ArgumentNullException.ThrowIfNull(config);
        ReadOnlyMemory<string> owned = keys.ToArray();
        StringAnalysis analysis = new StringAnalysis();
        Dictionary<StructureType, GenerationInfo<string>> candidates = new Dictionary<StructureType, GenerationInfo<string>>();
        return AnalyzeCandidate(config.StructureTypeOverride);

        GenerationInfo<string> AnalyzeCandidate(StructureType structure)
        {
            lock (analysis)
            {
                if (candidates.TryGetValue(structure, out GenerationInfo<string>? existing))
                    return existing;

                StringDataConfig candidate = config.StructureTypeOverride == structure ? config : config with { StructureTypeOverride = structure };
                PreparedGeneration<string, byte> prepared = PrepareString(owned, ReadOnlyMemory<byte>.Empty, false, candidate, encoding, analysis: analysis);
                GenerationInfo<string> info = prepared.ToInfo(AnalyzeCandidate, analysis);
                candidates.Add(structure, info);
                return info;
            }
        }
    }

    /// <summary>Describes another structure while reusing the input analysis and compatible hash results.</summary>
    public static GenerationInfo Analyze(GenerationInfo info, StructureType structure) => info.AnalyzeCandidate(structure);

    /// <summary>Describes another structure while retaining the key type.</summary>
    public static GenerationInfo<TKey> Analyze<TKey>(GenerationInfo<TKey> info, StructureType structure) => (GenerationInfo<TKey>)info.AnalyzeCandidate(structure);

    /// <summary>Generates a membership lookup using prepared analysis. Repeated calls reuse constructed tables.</summary>
    public static GenerationResult Generate(GenerationInfo info, ICodeGenerator generator)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(generator);
        return new GenerationResult(info.Render(generator), info);
    }
}