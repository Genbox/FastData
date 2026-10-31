namespace Genbox.FastData.Library.Benchmarking;

internal sealed record BenchmarkRunSettings(int WarmupCount = 2, int SampleCount = BenchmarkRunSettings.DefaultSampleCount, int IterationsPerSample = 8, int TimeoutSeconds = BenchmarkRunSettings.DefaultTimeoutSeconds)
{
    internal const int DefaultSampleCount = 7;
    internal const int DefaultTimeoutSeconds = 120;

    /// <summary>The limit for one request, from queueing to result.</summary>
    internal TimeSpan Timeout => TimeSpan.FromSeconds(TimeoutSeconds);
}