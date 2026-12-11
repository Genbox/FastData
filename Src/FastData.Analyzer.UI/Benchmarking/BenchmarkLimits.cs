using Genbox.FastData.Analyzer.UI.Analysis;

namespace Genbox.FastData.Analyzer.UI.Benchmarking;

internal static class BenchmarkLimits
{
    public const int DefaultQueryCount = 4_096;
    public const int MaximumGeneratedQueryByteCount = 32 * 1024 * 1024;
}