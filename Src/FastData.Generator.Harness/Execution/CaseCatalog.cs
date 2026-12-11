using System.Numerics;
using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Harness.Features;
using Genbox.FastData.Library.Testing.Helpers;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.Generator.Harness.Execution;

internal static class CaseCatalog
{
    public static IEnumerable<HarnessCase> All()
    {
        foreach (ITestVector vector in TestVectorHelper.GetValueTestVectors())
            yield return Membership((dynamic)vector);

        foreach (ITestVector vector in TestVectorHelper.GetKeyValueTestVectors())
            yield return Keyed((dynamic)vector);

        foreach (ITestData data in TestVectorHelper.GetEarlyExitBenchmarkData(benchmarkSize: 16))
            yield return EarlyExit((dynamic)data);

        foreach (HarnessCase feature in FeatureCases.All())
            yield return feature;

        foreach (HarnessCase rrr in RrrCases.All())
            yield return rrr;

        foreach (FeatureProgram program in FeaturePrograms.All)
            yield return new FeatureProgramCase(program);

        foreach (StructureType structure in new[] { StructureType.Array, StructureType.BinarySearch, StructureType.HashTable })
            yield return new StringHarnessCase<string>("Utf8Values_" + structure, structure, ["plain", "é", "😀", "a\0b"], ["x", "è"], ["empty", "accent", "emoji", "zero"]);

        foreach (StructureType structure in new[] { StructureType.BinarySearch, StructureType.HashTable })
            yield return new StringHarnessCase<int>("Folded_" + structure, structure, ["A", "Z", "[", "_", "aB"], ["!", "missing"], [1, 2, 3, 4, 5], true);
    }

    public static IEnumerable<HarnessCase> Benchmarks(int size, int keyLengthSize, BenchmarkWorkload workload)
    {
        BenchmarkWorkload shared = SharedWorkload(workload);
        foreach (ITestData data in TestVectorHelper.GetBenchmarkData(benchmarkSize: size, keyLengthBenchmarkSize: keyLengthSize, workload: shared)
                                                   .Concat(TestVectorHelper.GetEarlyExitBenchmarkData(benchmarkSize: size, workload: shared)))
            yield return Benchmark((dynamic)data);
    }

    private static BenchmarkWorkload SharedWorkload(BenchmarkWorkload workload) => workload switch
    {
        BenchmarkWorkload.Hit => BenchmarkWorkload.Hit,
        BenchmarkWorkload.Miss => BenchmarkWorkload.Miss,
        BenchmarkWorkload.Mixed => BenchmarkWorkload.Mixed,
        _ => throw new ArgumentOutOfRangeException(nameof(workload))
    };

    private static BenchmarkCase<TKey> Benchmark<TKey>(TestData<TKey> data) => new BenchmarkCase<TKey>(data, data.GetQueries);
    private static BenchmarkCase<TKey> Benchmark<TKey>(EarlyExitTestData<TKey> data) => new BenchmarkCase<TKey>(data, data.GetQueries);
    private static EarlyExitCase<TKey> EarlyExit<TKey>(EarlyExitTestData<TKey> data) => new EarlyExitCase<TKey>(data);

    private static HarnessCase<TKey, byte> Membership<TKey>(TestVector<TKey> vector) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey> => new NumericHarnessCase<TKey, byte>("Membership_" + vector.Identifier, vector.StructureType, vector.Keys, vector.NotPresent);
    private static HarnessCase<string, byte> Membership(TestVector<string> vector) => new StringHarnessCase<byte>("Membership_" + vector.Identifier, vector.StructureType, vector.Keys, vector.NotPresent);
    private static HarnessCase<TKey, TValue> Keyed<TKey, TValue>(TestVector<TKey, TValue> vector) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey> => new NumericHarnessCase<TKey, TValue>("Keyed_" + vector.Identifier + "_" + typeof(TValue).Name, vector.StructureType, vector.Keys, vector.NotPresent, vector.Values);
    private static HarnessCase<string, TValue> Keyed<TValue>(TestVector<string, TValue> vector) => new StringHarnessCase<TValue>("Keyed_" + vector.Identifier + "_" + typeof(TValue).Name, vector.StructureType, vector.Keys, vector.NotPresent, vector.Values);
}