namespace Genbox.FastData.Library.Benchmarking.Tests;

// The cache owns the programs it returns and unloads them on eviction or disposal.
#pragma warning disable IDISP001, IDISP004

public class CompiledBenchmarkCacheTests
{
    private const string First = "public static class Lookup { public static bool Contains(int key) => key == 1; }";
    private const string Second = "public static class Lookup { public static bool Contains(int key) => key == 2; }";

    [Fact]
    public void GetOrCompile_CapacityExceeded_EvictsLeastRecentlyUsedProgram()
    {
        using CompiledBenchmarkCache cache = new CompiledBenchmarkCache(1);
        CompiledBenchmark<int> first = cache.GetOrCompile<int>(CreateRequest(First), TestContext.Current.CancellationToken);

        cache.GetOrCompile<int>(CreateRequest(Second), TestContext.Current.CancellationToken);
        CompiledBenchmark<int> recompiled = cache.GetOrCompile<int>(CreateRequest(First), TestContext.Current.CancellationToken);

        Assert.Equal(1, cache.Count);
        Assert.NotSame(first, recompiled);
    }

    [Fact]
    public void GetOrCompile_SameSource_ReusesProgram()
    {
        using CompiledBenchmarkCache cache = new CompiledBenchmarkCache();

        CompiledBenchmark<int> first = cache.GetOrCompile<int>(CreateRequest(First), TestContext.Current.CancellationToken);
        CompiledBenchmark<int> again = cache.GetOrCompile<int>(CreateRequest(First, BenchmarkWorkloadSettings()), TestContext.Current.CancellationToken);
        CompiledBenchmark<int> other = cache.GetOrCompile<int>(CreateRequest(Second), TestContext.Current.CancellationToken);

        Assert.Same(first, again);
        Assert.NotSame(first, other);
        Assert.Equal(2, cache.Count);
        Assert.Equal(1, first.Run([1, 2], 1, TestContext.Current.CancellationToken));
        Assert.Equal(1, other.Run([2, 3], 1, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ExecuteAsync_RepeatedRequestsForSameSource_ReturnsSameFoundCount()
    {
        await using BenchmarkExecutionQueue queue = new BenchmarkExecutionQueue();

        BenchmarkExecutionResult first = await queue.ExecuteAsync(CreateRequest(First), TestContext.Current.CancellationToken);
        BenchmarkExecutionResult second = await queue.ExecuteAsync(CreateRequest(First), TestContext.Current.CancellationToken);

        Assert.Equal(1, first.ActualFoundCount);
        Assert.Equal(1, second.ActualFoundCount);
    }

    private static BenchmarkRunSettings BenchmarkWorkloadSettings() => new BenchmarkRunSettings(1, 1, 1);

    private static BenchmarkExecutionRequest CreateRequest(string source, BenchmarkRunSettings? settings = null) => new BenchmarkExecutionRequest(source, "Lookup", new[] { 1, 2 }, [source == First, source == Second], false, settings ?? new BenchmarkRunSettings(1, 2, 1));
}