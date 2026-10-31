using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Data;
using Genbox.FastData.Library.TestData;

namespace Genbox.FastData.Library.Analysis.Benchmarks;

[MemoryDiagnoser]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "BenchmarkDotNet uses the public type from generated benchmark runners.")]
public class DatasetPreparerBenchmarks
{
    private int[] _source = null!;

    [Params(4_096, 65_536)]
    public int Count { get; set; }

    [Params(100, 50)]
    public int UniquePercent { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        int uniqueCount = (Count * UniquePercent) / 100;
        ulong[] uniqueValues = DataGenerator.Generate(ModelType.Linear, uniqueCount);
        _source = new int[Count];

        for (int i = 0; i < _source.Length; i++)
            _source[i] = int.CreateChecked(uniqueValues[i % uniqueCount]);

        new Random(42).Shuffle(_source);
    }

    [Benchmark]
    public PreparedDataset<int> CopyAndPrepare() => DatasetPreparer.Prepare((int[])_source.Clone(), token: CancellationToken.None);
}