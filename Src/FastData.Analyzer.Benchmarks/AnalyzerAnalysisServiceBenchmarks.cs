using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Analyzer.Abstracts;
using Genbox.FastData.Analyzer.Analysis.Enums;
using Genbox.FastData.Analyzer.Orchestration;
using Genbox.FastData.Analyzer.Shared;

namespace Genbox.FastData.Analyzer.Benchmarks;

[MemoryDiagnoser]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "BenchmarkDotNet uses the public type from generated benchmark runners.")]
public class AnalyzerAnalysisServiceBenchmarks
{
    private const int SegmentSize = 4_096;
    private AnalyzerAnalysisService _service = null!;
    private ulong[] _source = null!;

    [Params(4_096, 65_536)]
    public int Count { get; set; }

    [Params(ModelType.Linear, ModelType.UniformRandom)]
    public ModelType Shape { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _service = new AnalyzerAnalysisService();
        _source = DataGenerator.Generate(Shape, Count);
    }

    [Benchmark]
    public AnalyzerAnalysisResult CloneAndAnalyzeValues()
    {
        ulong[] values = (ulong[])_source.Clone();
        return _service.AnalyzeValues(values, SegmentSize, CancellationToken.None);
    }
}