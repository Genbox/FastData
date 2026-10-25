using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Analyzer.Analysis;
using Genbox.FastData.Analyzer.Analysis.Enums;
using Genbox.FastData.Analyzer.Analysis.Reports;
using Genbox.FastData.Analyzer.Shared;

namespace Genbox.FastData.Analyzer.Benchmarks;

[MemoryDiagnoser]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "BenchmarkDotNet uses the public type from generated benchmark runners.")]
public class FloatAnalyzerBenchmarks
{
    private double[] _values = null!;

    [Params(4096, 65536)]
    public int Count { get; set; }

    [Params(ModelType.Linear, ModelType.Exponential, ModelType.PowerLaw, ModelType.UniformRandom)]
    public ModelType Shape { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _values = Shape switch
        {
            ModelType.Linear => DataGenerator.GenerateLinear<double>(Count),
            ModelType.Exponential => DataGenerator.GenerateShiftedExponential(Count, -5.0d),
            ModelType.PowerLaw => DataGenerator.GeneratePowerLaw(Count, 2.5d),
            ModelType.UniformRandom => DataGenerator.GenerateUniformRandom(Count),
            _ => throw new InvalidOperationException($"No floating-point workload for {Shape}.")
        };
    }

    [Benchmark]
    public FloatAnalysisReport<double> Analyze() => FloatAnalyzer<double>.Analyze(_values, CancellationToken.None);
}