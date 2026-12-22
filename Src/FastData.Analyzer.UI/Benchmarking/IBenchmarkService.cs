using Genbox.FastData.Enums;
using Genbox.FastData.Library.Benchmarking;

namespace Genbox.FastData.Analyzer.UI.Benchmarking;

internal interface IBenchmarkService
{
    Task<BenchmarkPlanResult> PlanAsync(BenchmarkDataset dataset, StructureType structure, CancellationToken token = default);
    Task<BenchmarkResult> BenchmarkAsync(BenchmarkDataset dataset, StructureType structure, BenchmarkWorkloadSpec workload, BenchmarkRunSettings settings, CancellationToken token = default);
    Task<GeneratedFastDataSource> GetSourceAsync(BenchmarkDataset dataset, StructureType structure, GeneratedLanguage language, CancellationToken token = default);
}