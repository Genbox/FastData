namespace Genbox.FastData.Analyzer.Execution;

internal interface IBenchmarkRunner
{
    Task<BenchmarkExecutionResult> ExecuteAsync(BenchmarkExecutionRequest request, CancellationToken token = default);
}