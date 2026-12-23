namespace Genbox.FastData.Library.Benchmarking.Tests;

public class BenchmarkExecutorTests
{
    [Fact]
    public void Compile_HashTargetWithLengthMultiplier_PassesScaledLength()
    {
        const string source = "public static class Lookup { public static bool Contains(string key) => true; private static ulong Hash(string key, int length) => (ulong)length; }";
        using CompiledBenchmark<string> compiled = RoslynBenchmarkCompiler.Compile<string>(source, "Lookup", TestContext.Current.CancellationToken, new BenchmarkHashTarget("Hash", 2));
        Assert.Equal(16, compiled.Hash!(["abc", "d"], 2, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("Run")]
    [InlineData("Baseline")]
    [InlineData("RunHash")]
    [InlineData("Validate")]
    public void CompiledBenchmark_CancellationDuringLoop_ThrowsOperationCanceledException(string loop)
    {
        const string source = "public static class Lookup { public static bool Contains(int key) { System.Threading.Thread.Sleep(1); return true; } private static ulong Hash(int key) { System.Threading.Thread.Sleep(1); return 1; } }";
        using CompiledBenchmark<int> compiled = RoslynBenchmarkCompiler.Compile<int>(source, "Lookup", TestContext.Current.CancellationToken, new BenchmarkHashTarget("Hash"));
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        int[] queries = new int[4096];
        bool[] expected = new bool[queries.Length];
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(100));

        Assert.Throws<OperationCanceledException>(() =>
        {
            return loop switch
            {
                "Run" => compiled.Run(queries, int.MaxValue, cancellation.Token),
                "Baseline" => compiled.Baseline(queries, int.MaxValue, cancellation.Token),
                "RunHash" => compiled.Hash!(queries, int.MaxValue, cancellation.Token),
                _ => compiled.Validate(queries, expected, cancellation.Token).FalsePositives
            };
        });
    }

    [Theory]
    [InlineData(false, 2, 0)]
    [InlineData(true, 3, 1)]
    public void Execute_MembershipSource_CountsMatchesAndMeasuresTiming(bool approximate, int found, int falsePositives)
    {
        string source = approximate
            ? "namespace Example; public static class Lookup { public static bool Contains(int key) => key >= 1 && key <= 3; }"
            : "namespace Example; public static class Lookup { public static bool Contains(int key) => key == 1 || key == 3; }";

        int[] queries = [1, 2, 3, 4];
        BenchmarkRunSettings settings = new BenchmarkRunSettings(1, 3, 2);
        BenchmarkExecutionRequest request = new BenchmarkExecutionRequest(source, "Example.Lookup", queries, [true, false, true, false], approximate, settings);

        BenchmarkExecutionResult result = Execute(request);

        Assert.Equal(4, result.QueryCount);
        Assert.Equal(found, result.ActualFoundCount);
        Assert.Equal(falsePositives, result.FalsePositiveCount);
        Assert.Equal(3, result.Timing.SampleCount);
        Assert.Equal(3, result.Baseline.SampleCount);
        Assert.InRange(result.CorrectedNanosecondsPerQuery, 0, result.Timing.NanosecondsPerQuery);
        Assert.InRange(result.AverageNanosecondsPerQuery, 0, result.Timing.MeanNanoseconds / (queries.Length * settings.IterationsPerSample));
    }

    [Fact]
    public void Execute_HashTarget_MeasuresHash()
    {
        const string source = "namespace Example; public static class Lookup { public static bool Contains(ulong key) => key != 2; private static ulong Hash(ulong key) => key; }";
        ulong[] values = [1, 2, 3];
        BenchmarkHashTarget target = new BenchmarkHashTarget("Hash");
        BenchmarkExecutionRequest request = new BenchmarkExecutionRequest(source, "Example.Lookup", values, [true, false, true], false, new BenchmarkRunSettings(1, 3, 2), target);
        BenchmarkExecutionResult result = Execute(request);
        HashBenchmarkResult hash = Assert.IsType<HashBenchmarkResult>(result.Hash);

        Assert.Equal(3, hash.Timing.SampleCount);
        Assert.Equal(3, hash.Baseline.SampleCount);
        Assert.True(double.IsFinite(hash.CorrectedNanosecondsPerKey));
        Assert.True(hash.CorrectedNanosecondsPerKey >= 0);
        Assert.Equal(2, result.ActualFoundCount);

        using CompiledBenchmark<ulong> compiled = RoslynBenchmarkCompiler.Compile<ulong>(source, "Example.Lookup", TestContext.Current.CancellationToken, target);
        Assert.Equal(18, compiled.Hash!(values, 3, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Execute_StringQueries_CountsMatches()
    {
        const string source = "public static class Words { public static bool Contains(string key) => key == \"alpha\"; }";
        BenchmarkExecutionRequest request = new BenchmarkExecutionRequest(source, "Words", new[] { "alpha", "beta" }, [true, false], false, new BenchmarkRunSettings(1, 3, 1));

        BenchmarkExecutionResult result = Execute(request);

        Assert.Equal(1, result.ActualFoundCount);
        Assert.Equal(0, result.FalsePositiveCount);
    }

    private static BenchmarkExecutionResult Execute(BenchmarkExecutionRequest request)
    {
        using CompiledBenchmarkCache cache = new CompiledBenchmarkCache();
        return BenchmarkExecutor.Execute(request, cache, TestContext.Current.CancellationToken);
    }
}