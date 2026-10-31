using System.Diagnostics.CodeAnalysis;

namespace Genbox.FastData.Library.Benchmarking.Tests;

public class BenchmarkExecutionQueueTests
{
    [Fact]
    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The assertion observes a queued task created and canceled by this test; the queue runs on the thread pool.")]
    public async Task ExecuteAsync_SerializesWorkAndSkipsCanceledQueuedRequests()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        using ManualResetEventSlim releaseFirst = new ManualResetEventSlim();
        TaskCompletionSource firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> executed = new List<string>();
        int active = 0;
        int maximumActive = 0;

        await using BenchmarkExecutionQueue queue = new BenchmarkExecutionQueue((request, cancellation) =>
        {
            int concurrent = Interlocked.Increment(ref active);
            maximumActive = Math.Max(maximumActive, concurrent);

            try
            {
                executed.Add(request.LookupTypeName);

                if (request.LookupTypeName == "First")
                {
                    firstStarted.SetResult();
                    releaseFirst.Wait(cancellation);
                }

                BenchmarkTimingStatistics timing = new BenchmarkTimingStatistics(1, 1, 1, 1, 0, 1, 1);
                return new BenchmarkExecutionResult(1, 1, 0, timing, timing, 0, 0);
            }
            finally
            {
                Interlocked.Decrement(ref active);
            }
        });

        Task<BenchmarkExecutionResult> first = queue.ExecuteAsync(CreateRequest("First"), token);

        try
        {
            await firstStarted.Task.WaitAsync(token);
            using CancellationTokenSource canceled = CancellationTokenSource.CreateLinkedTokenSource(token);
            Task<BenchmarkExecutionResult> second = queue.ExecuteAsync(CreateRequest("Second"), canceled.Token);
            await canceled.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);

            Task<BenchmarkExecutionResult> third = queue.ExecuteAsync(CreateRequest("Third"), token);
            releaseFirst.Set();
            await Task.WhenAll(first, third);

            Assert.Equal(1, maximumActive);
            Assert.Equal(["First", "Third"], executed, StringComparer.Ordinal);
        }
        finally
        {
            releaseFirst.Set();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The test awaits work owned by its background queue.")]
    [SuppressMessage("Usage", "MA0042:Use an asynchronous method instead", Justification = "Exercises synchronous disposal used by desktop host shutdown.")]
    public async Task Cancellation_StopsActiveExecutionBeforeCompleting(bool shutdown)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        TaskCompletionSource started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool stopped = false;
        using ManualResetEventSlim wait = new ManualResetEventSlim();
        await using BenchmarkExecutionQueue queue = new BenchmarkExecutionQueue((_, cancellation) =>
        {
            started.SetResult();

            try
            {
                wait.Wait(cancellation);
                throw new InvalidOperationException("Execution should be canceled.");
            }
            finally
            {
                stopped = true;
            }
        });

        using CancellationTokenSource operation = CancellationTokenSource.CreateLinkedTokenSource(token);
        Task<BenchmarkExecutionResult> running = queue.ExecuteAsync(CreateRequest("Active"), operation.Token);
        await started.Task.WaitAsync(token);
        Task<BenchmarkExecutionResult>? pending = shutdown ? queue.ExecuteAsync(CreateRequest("Pending"), token) : null;

        if (shutdown)
            queue.Dispose();
        else
            await operation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        Assert.True(stopped);

        if (pending != null)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    private static BenchmarkExecutionRequest CreateRequest(string name) => new BenchmarkExecutionRequest("source", name, new[] { 1 }, [true], false, new BenchmarkRunSettings(1, 1, 1));
}