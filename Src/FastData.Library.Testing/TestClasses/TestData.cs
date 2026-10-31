using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;
using Xunit.Sdk;

namespace Genbox.FastData.Library.Testing.TestClasses;

internal class TestData<TKey>(StructureType structureType, TKey[] keys, BenchmarkWorkload workload, int warmupCount = 5, int minSampleCount = 10, int maxSampleCount = 10, int targetIterationTimeMs = 100, double maxErrorPercent = 2.0d) : ITestData, IXunitSerializable
{
    private readonly TypeCode _keyType = Type.GetTypeCode(typeof(TKey));

    public TKey[] Keys { get; private set; } = keys;
    public BenchmarkWorkload Workload { get; private set; } = workload;
    public StructureType StructureType { get; private set; } = structureType;

    private bool ValidateFoundCount => StructureType != StructureType.BloomFilter;
    public double MaxErrorPercent { get; } = maxErrorPercent;
    public int TargetIterationTimeMs { get; } = targetIterationTimeMs;
    public Type KeyType => typeof(TKey);
    public int QueryCount => Workload == BenchmarkWorkload.Mixed ? Math.Max(2, Keys.Length) : Math.Max(1, Keys.Length);
    public int WarmupCount { get; } = warmupCount;
    public int MinSampleCount { get; } = minSampleCount;
    public int MaxSampleCount { get; } = maxSampleCount;

    public string Identifier => $"{StructureType}_{_keyType}_{Keys.Length}_{Workload}";

    public string Generate(ICodeGenerator generator)
    {
        // Benchmark workloads should measure the selected structure, not optional analyzed early exits.
        // Mandatory structure exits still get emitted because they are part of correct operation.
        EarlyExitConfig earlyExitConfig = new EarlyExitConfig { Disabled = true };

        if (Keys is string[] strArr)
            return FastDataGenerator.Generate(strArr, new StringDataConfig { StructureTypeOverride = StructureType, EarlyExitConfig = earlyExitConfig }, generator).Source;

        return FastDataGenerator.Generate(Keys, new NumericDataConfig { StructureTypeOverride = StructureType, EarlyExitConfig = earlyExitConfig }, generator).Source;
    }

    public void Serialize(IXunitSerializationInfo info)
    {
        info.AddValue(nameof(StructureType), StructureType);
        info.AddValue(nameof(Keys), Keys);
        info.AddValue(nameof(Workload), Workload);
    }

    public void Deserialize(IXunitSerializationInfo info)
    {
        StructureType = info.GetValue<StructureType>(nameof(StructureType));
        Keys = info.GetValue<TKey[]>(nameof(Keys)) ?? throw new InvalidOperationException("The serialized keys are missing.");
        Workload = info.GetValue<BenchmarkWorkload>(nameof(Workload));
    }

    public override string ToString() => Identifier;

    private TKey[] CreateMissKeys()
    {
        HashSet<TKey> keySet = new HashSet<TKey>(Keys);
        TKey[] misses = new TKey[Math.Min(QueryCount, Math.Max(1, Keys.Length))];

        for (int i = 0; i < misses.Length; i++)
            misses[i] = BenchmarkMissKeyFactory<TKey>.Create(Keys[i % Keys.Length], keySet, i);

        return misses;
    }

    private TKey[] CreateHitKeys(Random rng, int hitCount)
    {
        TKey[] shuffledKeys = (TKey[])Keys.Clone();
        BenchmarkQueryHelper.Shuffle(shuffledKeys, rng);

        if (hitCount <= shuffledKeys.Length)
            return shuffledKeys[..hitCount];

        TKey[] hitKeys = new TKey[hitCount];
        for (int i = 0; i < hitKeys.Length; i++)
            hitKeys[i] = shuffledKeys[i % shuffledKeys.Length];

        return hitKeys;
    }

    public BenchmarkQueries GetBenchmarkQueries()
    {
        (TKey[] queries, int expected, bool exact) = GetQueries();
        return new BenchmarkQueries(queries, expected, exact);
    }

    public (TKey[] Keys, int ExpectedFoundCount, bool ValidateFoundCount) GetQueries()
    {
        int expectedFoundCount = BenchmarkQueryHelper.GetExpectedFoundCount(Workload, QueryCount);

        Random rng = new Random(42);
        TKey[] queryKeys = new TKey[QueryCount];
        bool[] hitQueries = BenchmarkQueryHelper.CreateHitQueries(Workload, QueryCount, expectedFoundCount, rng);
        TKey[] hitKeys = Workload == BenchmarkWorkload.Miss ? [] : CreateHitKeys(rng, expectedFoundCount);
        TKey[] missKeys = Workload == BenchmarkWorkload.Hit ? [] : CreateMissKeys();
        int hitIndex = 0;
        int missIndex = 0;

        for (int i = 0; i < queryKeys.Length; i++)
        {
            TKey key = hitQueries[i] ? hitKeys[hitIndex++ % hitKeys.Length] : missKeys[missIndex++ % missKeys.Length];
            queryKeys[i] = key;
        }

        return (queryKeys, expectedFoundCount, ValidateFoundCount);
    }
}