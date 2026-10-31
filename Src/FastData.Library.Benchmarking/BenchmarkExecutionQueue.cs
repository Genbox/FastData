using System.Diagnostics.CodeAnalysis;

namespace Genbox.FastData.Library.Benchmarking;

/// <summary>Compiles and measures one supplied program at a time on a background thread.</summary>
[SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP002:Dispose member", Justification = "The gate owns no wait handle, and the cache is disposed once the last execution has released the gate.")]
[SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP006:Implement IDisposable", Justification = "Disposal waits for the active execution before releasing the cache.")]
internal sealed class BenchmarkExecutionQueue : IBenchmarkRunner, IDisposable, IAsyncDisposable
{
    private readonly CompiledBenchmarkCache? _cache;
    private readonly Func<BenchmarkExecutionRequest, CancellationToken, BenchmarkExecutionResult> _execute;
    private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
    private readonly CancellationTokenSource _shutdown = new CancellationTokenSource();
    private volatile bool _disposed;

    /// <summary>Executes with a cache of recently compiled programs, so repeated runs of one source compile it once.</summary>
    internal BenchmarkExecutionQueue() : this(new CompiledBenchmarkCache()) {}

    internal BenchmarkExecutionQueue(Func<BenchmarkExecutionRequest, CancellationToken, BenchmarkExecutionResult> execute)
    {
        _execute = execute;
    }

    private BenchmarkExecutionQueue(CompiledBenchmarkCache cache) : this((request, token) => BenchmarkExecutor.Execute(request, cache, token))
    {
        _cache = cache;
    }

    public async Task<BenchmarkExecutionResult> ExecuteAsync(BenchmarkExecutionRequest request, CancellationToken token = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        TimeSpan limit = request.Settings.Timeout;
        using CancellationTokenSource timeout = new CancellationTokenSource(limit);
        using CancellationTokenSource operation = CancellationTokenSource.CreateLinkedTokenSource(token, timeout.Token, _shutdown.Token);

        try
        {
            await _gate.WaitAsync(operation.Token).ConfigureAwait(false);

            try
            {
                BenchmarkExecutionResult result = await Task.Run(() => _execute(request, operation.Token), operation.Token).ConfigureAwait(false);
                operation.Token.ThrowIfCancellationRequested();
                return result;
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (OperationCanceledException exception) when (!token.IsCancellationRequested && timeout.IsCancellationRequested)
        {
            throw new TimeoutException($"The benchmark exceeded the {limit.TotalSeconds:N0}-second timeout. Execution was canceled.", exception);
        }
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;
        await _shutdown.CancelAsync().ConfigureAwait(false);

        // The active execution observes the shutdown token and releases the gate; its program must stay loaded until then.
        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        _cache?.Dispose();
        _shutdown.Dispose();
    }
}