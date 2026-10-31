using System.ComponentModel.DataAnnotations;
using System.Runtime.ExceptionServices;
using Genbox.FastData.Library.Analysis.Abstracts;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Segments;

namespace Genbox.FastData.Library.Analysis;

/// <summary>Runs fixed-size segment analysis using a domain-specific analyzer implementation.</summary>
public static class DataAnalyzer
{
    /// <summary>Runs ordered fixed-size segment analysis over an indexable data set.</summary>
    /// <remarks>
    /// Segments run through <see cref="Parallel.For(int, int, ParallelOptions, Action{int})" /> when the configuration allows it, and sequentially otherwise. Each
    /// report is written to its own slot of a preallocated array, so the output order does not depend on scheduling.
    /// </remarks>
    public static TSegmentReport[] Analyze<TValue, TSegmentReport>(ReadOnlyMemory<TValue> values, IDataAnalyzer<TValue, TSegmentReport> analyzer, SegmentAnalysisConfig? config = null, CancellationToken token = default) =>
        Analyze(values, analyzer, config, null, token);

    /// <summary>Runs ordered fixed-size segment analysis and calls <paramref name="segmentCompleted" /> after each segment, possibly from several threads at once.</summary>
    public static TSegmentReport[] Analyze<TValue, TSegmentReport>(ReadOnlyMemory<TValue> values, IDataAnalyzer<TValue, TSegmentReport> analyzer, SegmentAnalysisConfig? config, Action? segmentCompleted, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(analyzer);
        config ??= new SegmentAnalysisConfig();
        Validator.ValidateObject(config, new ValidationContext(config), true);

        int segmentCount = SegmentPlanner.GetSegmentCount(values.Length, config.SegmentSize);

        TSegmentReport[] segments = new TSegmentReport[segmentCount];

        // Dispatch independent segments in parallel only when both the input and configuration permit it.
        if (values.Length >= config.MinValuesForParallelAnalysis && segmentCount > 1 && config.MaxDegreeOfParallelism != 1)
        {
            ParallelOptions parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = config.MaxDegreeOfParallelism, CancellationToken = token };

            try
            {
                Parallel.For(0, segmentCount, parallelOptions, AnalyzeSegment);
            }
            catch (AggregateException ex) when (ex.InnerExceptions.Count == 1)
            {
                ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
                throw;
            }
        }
        else
        {
            for (int segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
            {
                CancellationHelper.ThrowIfCancellationRequested(segmentIndex, token);
                AnalyzeSegment(segmentIndex);
            }
        }

        return segments;

        void AnalyzeSegment(int segmentIndex)
        {
            int startIndex = config.SegmentSize * segmentIndex;
            int length = segmentIndex == segmentCount - 1 ? values.Length - startIndex : config.SegmentSize;
            segments[segmentIndex] = analyzer.AnalyzeSegment(values, segmentIndex, startIndex, length, token);
            segmentCompleted?.Invoke();
        }
    }
}