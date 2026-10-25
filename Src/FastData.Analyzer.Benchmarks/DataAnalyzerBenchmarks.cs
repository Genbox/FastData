using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Analyzer.Analysis;
using Genbox.FastData.Analyzer.Analysis.Enums;
using Genbox.FastData.Analyzer.Analysis.Reports;
using Genbox.FastData.Analyzer.Segments;
using Genbox.FastData.Analyzer.Shared;

namespace Genbox.FastData.Analyzer.Benchmarks;

[MemoryDiagnoser]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "BenchmarkDotNet uses the public type from generated benchmark runners.")]
public class DataAnalyzerBenchmarks
{
    private const int SegmentSize = 4096;

    private static readonly SegmentAnalysisConfig SequentialConfig = new SegmentAnalysisConfig
    {
        SegmentSize = SegmentSize,
        MaxDegreeOfParallelism = 1
    };

    private ulong[] _values = null!;

    [Params(SegmentSize, SegmentSize * 16)]
    public int Count { get; set; }

    [Params(ModelType.Linear, ModelType.PiecewiseLinear, ModelType.Exponential, ModelType.PowerLaw, ModelType.UniformRandom, ModelType.BitPattern, ModelType.DenseRanges, ModelType.PeriodicGaps)]
    public ModelType Shape { get; set; }

    [GlobalSetup]
    public void Setup() => _values = DataGenerator.GenerateSegments([Shape], SegmentSize, Count / SegmentSize).Values;

    [Benchmark]
    public IntSegmentReport<ulong>[] AnalyzeSequential() => DataAnalyzer.Analyze(_values, new IntAnalyzer<ulong>(), SequentialConfig, CancellationToken.None);
}