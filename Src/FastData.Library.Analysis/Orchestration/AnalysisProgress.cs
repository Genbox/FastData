namespace Genbox.FastData.Library.Analysis.Orchestration;

/// <summary>
/// Reports analysis progress as a fraction from 0 to 1: preparation (sorting and deduplication) is the first 30%, segment analysis
/// up to 90%, the overall analysis up to 95%, and merging and summaries the rest. Reports only move forward, in steps of at least 1%.
/// </summary>
internal sealed class AnalysisProgress(IProgress<double>? progress)
{
    internal const double Prepared = 0.30d;
    internal const double SegmentsDone = 0.90d;
    internal const double Analyzed = 0.95d;
    internal const double Completed = 1.0d;

    private readonly Lock _lock = new Lock();
    private int _completedSegments;
    private double _reported;
    private int _segmentCount;

    internal void Report(double fraction)
    {
        if (progress == null)
            return;

        lock (_lock)
        {
            if (fraction < Completed && fraction - _reported < 0.01d)
                return;

            if (fraction <= _reported)
                return;

            _reported = fraction;
            progress.Report(fraction);
        }
    }

    internal void StartSegments(int segmentCount) => _segmentCount = segmentCount;

    internal void SegmentCompleted()
    {
        int completed = Interlocked.Increment(ref _completedSegments);
        Report(Prepared + (((SegmentsDone - Prepared) * completed) / Math.Max(1, _segmentCount)));
    }
}