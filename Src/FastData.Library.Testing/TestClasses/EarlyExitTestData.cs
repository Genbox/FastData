using Genbox.FastData.Generators;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.EarlyExits;
using Xunit.Sdk;

namespace Genbox.FastData.Library.Testing.TestClasses;

internal sealed class EarlyExitTestData<TKey>(
    IEarlyExit[] exits,
    TKey[] hitKeys,
    TKey[] missKeys,
    string exitName,
    BenchmarkWorkload workload,
    int warmupCount = 5,
    int minSampleCount = 10,
    int maxSampleCount = 10,
    int targetIterationTimeMs = 100,
    double maxErrorPercent = 2.0d) : ITestData, IXunitSerializable
{
    private readonly TypeCode _keyType = Type.GetTypeCode(typeof(TKey));

    public IEarlyExit[] Exits { get; private set; } = exits;
    public TKey[] HitKeys { get; private set; } = hitKeys;
    public TKey[] MissKeys { get; private set; } = missKeys;
    public string ExitName { get; private set; } = exitName;
    public BenchmarkWorkload Workload { get; private set; } = workload;
    public double MaxErrorPercent { get; } = maxErrorPercent;
    public int TargetIterationTimeMs { get; } = targetIterationTimeMs;
    public Type KeyType => typeof(TKey);
    public int QueryCount => Workload == BenchmarkWorkload.Mixed ? Math.Max(2, HitKeys.Length) : Math.Max(1, HitKeys.Length);
    public int WarmupCount { get; } = warmupCount;
    public int MinSampleCount { get; } = minSampleCount;
    public int MaxSampleCount { get; } = maxSampleCount;

    public string Identifier => $"EarlyExit_{ExitName}_{_keyType}_{HitKeys.Length}_{Workload}";

    public string Generate(ICodeGenerator generator)
    {
        // Run exits through the pipeline
        List<IEarlyExit> exitList = EarlyExitPipeline.CombineAndDedup([], Exits);
        EarlyExitPipeline.Optimize(exitList);

        EarlyExitPlan plan = new EarlyExitPlan(exitList.ToArray(), false);
        EarlyExitOnlyGeneratorConfig config = new EarlyExitOnlyGeneratorConfig(plan);
        return generator.Generate<TKey, byte>(config, new EarlyExitOnlyContext());
    }

    public BenchmarkQueries GetBenchmarkQueries()
    {
        (TKey[] keys, int expected, bool exact) = GetQueries();
        return new BenchmarkQueries(keys, expected, exact);
    }

    // Serialization is partial: Exits are not serializable and are
    // only available when the instance is constructed directly. This matches the pattern
    // used by TestData<TKey> where serialization supports display names, not full round-trips.

    public void Serialize(IXunitSerializationInfo info)
    {
        info.AddValue(nameof(ExitName), ExitName);
        info.AddValue(nameof(HitKeys), HitKeys);
        info.AddValue(nameof(MissKeys), MissKeys);
        info.AddValue(nameof(Workload), Workload);
    }

    public void Deserialize(IXunitSerializationInfo info)
    {
        ExitName = info.GetValue<string>(nameof(ExitName)) ?? throw new InvalidOperationException("The serialized exit name is missing.");
        HitKeys = info.GetValue<TKey[]>(nameof(HitKeys)) ?? throw new InvalidOperationException("The serialized hit keys are missing.");
        MissKeys = info.GetValue<TKey[]>(nameof(MissKeys)) ?? throw new InvalidOperationException("The serialized miss keys are missing.");
        Workload = info.GetValue<BenchmarkWorkload>(nameof(Workload));
        Exits = [];
    }

    public (TKey[] Keys, int ExpectedFoundCount, bool ValidateFoundCount) GetQueries()
    {
        int expectedFoundCount = BenchmarkQueryHelper.GetExpectedFoundCount(Workload, QueryCount);

        Random rng = new Random(42);
        TKey[] queryKeys = new TKey[QueryCount];
        bool[] hitQueries = BenchmarkQueryHelper.CreateHitQueries(Workload, QueryCount, expectedFoundCount, rng);
        int hitIndex = 0;
        int missIndex = 0;

        for (int i = 0; i < queryKeys.Length; i++)
        {
            TKey key = hitQueries[i] ? HitKeys[hitIndex++ % HitKeys.Length] : MissKeys[missIndex++ % MissKeys.Length];
            queryKeys[i] = key;
        }

        return (queryKeys, expectedFoundCount, true);
    }

    public override string ToString() => Identifier;
}