using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Library.Analysis.Abstracts;
using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Orchestration;
using Genbox.FastData.Library.TestData;

namespace Genbox.FastData.Library.Analysis.Benchmarks;

[MemoryDiagnoser]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "BenchmarkDotNet uses the public type from generated benchmark runners.")]
public class AnalyzerAnalysisServiceBenchmarks
{
    private const int SegmentSize = 4_096;
    private readonly AnalyzerAnalysisService _service = new AnalyzerAnalysisService();
    private ulong[] _source = null!;

    [Params(4_096, 65_536)]
    public int Count { get; set; }

    [Params(ModelType.Linear, ModelType.UniformRandom)]
    public ModelType Shape { get; set; }

    [GlobalSetup]
    public void Setup() => _source = DataGenerator.Generate(Shape, Count);

    [Benchmark]
    public AnalyzerAnalysisResult CloneAndAnalyzeValues() => _service.AnalyzeValues((ulong[])_source.Clone(), SegmentSize, CancellationToken.None);
}