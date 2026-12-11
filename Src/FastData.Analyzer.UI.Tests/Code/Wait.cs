using Avalonia.Threading;

namespace Genbox.FastData.Analyzer.UI.Tests.Code;

internal static class Wait
{
    /// <summary>Polls <paramref name="condition" /> until it holds.</summary>
    /// <param name="condition">The condition to wait for.</param>
    /// <param name="runUiJobs">
    /// Runs pending UI jobs between polls. Only headless tests on the UI thread may pass <see langword="true" />; other tests must not touch the
    /// dispatcher.
    /// </param>
    internal static async Task UntilAsync(Func<bool> condition, bool runUiJobs = false)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);

        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("The condition was not met within 30 seconds.");

            await Task.Delay(20, TestContext.Current.CancellationToken).ConfigureAwait(true);

            if (runUiJobs)
                Dispatcher.UIThread.RunJobs();
        }
    }
}