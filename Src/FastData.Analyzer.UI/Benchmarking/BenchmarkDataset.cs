using Genbox.FastData.Config;
using Genbox.FastData.Enums;

namespace Genbox.FastData.Analyzer.UI.Benchmarking;

/// <summary>Sorted unique keys retained by the Analyzer for generation and workload preparation.</summary>
/// <remarks>The benchmark service serializes all generation, so the analysis cache needs no lock.</remarks>
internal sealed record BenchmarkDataset(TypeCode DataType, Array Keys)
{
    // Mirrors the structures implemented by the core string and numeric structure factories.
    private static readonly StructureType[] StringCandidates =
    [
        StructureType.Array, StructureType.BinarySearch, StructureType.BloomFilter, StructureType.Conditional, StructureType.ConstMap, StructureType.HashTable,
        StructureType.HashTableCompact, StructureType.HashTablePerfect, StructureType.Hyble, StructureType.KeyLength, StructureType.KeyLengthBuckets, StructureType.SingleValue
    ];

    private static readonly StructureType[] NumericCandidates =
    [
        StructureType.Array, StructureType.BinarySearch, StructureType.BinarySearchInterpolation, StructureType.BitSet, StructureType.BloomFilter, StructureType.Conditional,
        StructureType.ConstMap, StructureType.EliasFano, StructureType.HashTable, StructureType.HashTableCompact, StructureType.HashTablePerfect, StructureType.Hyble,
        StructureType.Pgm, StructureType.Range, StructureType.RrrBitVector, StructureType.SingleValue
    ];

    private readonly Dictionary<(GeneratorEncoding Encoding, bool AllowApproximation), GenerationInfo> _analysis = new Dictionary<(GeneratorEncoding Encoding, bool AllowApproximation), GenerationInfo>();
    private (BenchmarkWorkloadSpec Spec, GeneratedBenchmarkWorkload Data)? _workload;
    internal Dictionary<(GeneratedLanguage Language, StructureType Structure), GeneratedFastDataSource> Programs { get; } = new Dictionary<(GeneratedLanguage Language, StructureType Structure), GeneratedFastDataSource>();

    internal IReadOnlyList<StructureType> CandidateStructures => DataType == TypeCode.String ? StringCandidates : NumericCandidates;

    // All candidates in a batch read the same queries. Retain at most the latest workload for this dataset.
    internal GeneratedBenchmarkWorkload GetWorkload(BenchmarkWorkloadSpec spec, CancellationToken token)
    {
        if (_workload is {} cached && cached.Spec == spec)
            return cached.Data;

        GeneratedBenchmarkWorkload data = BenchmarkWorkloadGenerator.Generate(this, spec, token);
        _workload = (spec, data);
        return data;
    }

    internal BenchmarkPlanResult Plan(StructureType structure, CancellationToken token)
    {
        if (Programs.TryGetValue((GeneratedLanguage.CSharp, structure), out GeneratedFastDataSource? generated))
            return generated.Plan;

        GenerationInfo info;

        try
        {
            info = Analyze(structure, GeneratorEncoding.Utf16CodeUnits, token);
        }
        catch (InvalidOperationException exception)
        {
            return BenchmarkPlanResult.Inapplicable(structure, exception.Message);
        }

        return BenchmarkPlanResult.Create(structure, info);
    }

    internal GenerationInfo Analyze(StructureType structure, GeneratorEncoding encoding, CancellationToken token)
    {
        // Approximate structures must be allowed explicitly, but allowing them would also let automatic selection choose one.
        bool allowApproximation = structure == StructureType.BloomFilter;

        if (!_analysis.TryGetValue((encoding, allowApproximation), out GenerationInfo? info))
        {
            info = AnalyzeKeys(encoding, allowApproximation, token);
            _analysis.Add((encoding, allowApproximation), info);
        }

        GenerationInfo candidate = FastDataGenerator.Analyze(info, structure, token);
        BenchmarkLimits.CheckGeneration(candidate);
        return candidate;
    }

    private GenerationInfo AnalyzeKeys(GeneratorEncoding encoding, bool allowApproximation, CancellationToken token)
    {
        NumericDataConfig numeric = new NumericDataConfig { StructureTypeOverride = StructureType.Array, AllowApproximation = allowApproximation };

        return DataType switch
        {
            TypeCode.String => FastDataGenerator.Analyze(((string[])Keys).AsMemory(), new StringDataConfig { StructureTypeOverride = StructureType.Array, AllowApproximation = allowApproximation }, encoding, token),
            TypeCode.SByte => FastDataGenerator.Analyze((sbyte[])Keys, numeric, token),
            TypeCode.Byte => FastDataGenerator.Analyze((byte[])Keys, numeric, token),
            TypeCode.Int16 => FastDataGenerator.Analyze((short[])Keys, numeric, token),
            TypeCode.UInt16 => FastDataGenerator.Analyze((ushort[])Keys, numeric, token),
            TypeCode.Int32 => FastDataGenerator.Analyze((int[])Keys, numeric, token),
            TypeCode.UInt32 => FastDataGenerator.Analyze((uint[])Keys, numeric, token),
            TypeCode.Int64 => FastDataGenerator.Analyze((long[])Keys, numeric, token),
            TypeCode.UInt64 => FastDataGenerator.Analyze((ulong[])Keys, numeric, token),
            TypeCode.Single => FastDataGenerator.Analyze((float[])Keys, numeric, token),
            TypeCode.Double => FastDataGenerator.Analyze((double[])Keys, numeric, token),
            _ => throw new NotSupportedException($"{DataType} is not a supported analyzer key type.")
        };
    }
}