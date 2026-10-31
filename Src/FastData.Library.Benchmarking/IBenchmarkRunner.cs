namespace Genbox.FastData.Library.Benchmarking;

internal interface IBenchmarkRunner
{
    Task<BenchmarkExecutionResult> ExecuteAsync(BenchmarkExecutionRequest request, CancellationToken token = default);
}