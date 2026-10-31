namespace Genbox.FastData.Library.Analysis.Segments;

/// <summary>Plans fixed-size segmentation and recommends segment sizes for a known value count.</summary>
public static class SegmentPlanner
{
    public const int MaximumSegmentSize = 1_048_576;
    private const int MinimumRecommendedSegmentCount = 8;
    private const int MaximumRecommendedSegmentCount = 128;

    /// <summary>Gets the number of segments produced for a value count and fixed segment size.</summary>
    /// <remarks>
    /// A remainder of at least <see cref="SegmentAnalysisConfig.MinimumSegmentSize" /> values becomes its own tail segment; a shorter remainder joins the last
    /// segment. Zero values retain the analysis pipeline's single empty segment contract; recommendation treats zero as insufficient for segment analysis.
    /// </remarks>
    public static int GetSegmentCount(int valueCount, int segmentSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(valueCount);
        ArgumentOutOfRangeException.ThrowIfLessThan(segmentSize, SegmentAnalysisConfig.MinimumSegmentSize);

        int segmentCount = Math.DivRem(valueCount, segmentSize, out int tailLength);

        if (segmentCount == 0)
            return 1;

        return tailLength >= SegmentAnalysisConfig.MinimumSegmentSize ? segmentCount + 1 : segmentCount;
    }

    /// <summary>Recommends a bounded segment size and estimates the resulting segment count, or zero segments when there are too few values for segment analysis.</summary>
    /// <remarks>Targets about √n segments, clamped to 8–128, then rounds the size up and clamps it to the supported segment sizes.</remarks>
    public static SegmentSizeRecommendation Recommend(int valueCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(valueCount);

        if (valueCount < SegmentAnalysisConfig.MinimumSegmentSize)
            return new SegmentSizeRecommendation(SegmentAnalysisConfig.MinimumSegmentSize, 0);

        double roundedTargetSegments = Math.Round(Math.Sqrt(valueCount), MidpointRounding.ToEven);
        int targetSegments = (int)Math.Clamp(roundedTargetSegments, MinimumRecommendedSegmentCount, MaximumRecommendedSegmentCount);
        int segmentSize = valueCount / targetSegments;

        if (valueCount % targetSegments != 0)
            segmentSize++;

        segmentSize = Math.Clamp(segmentSize, SegmentAnalysisConfig.MinimumSegmentSize, MaximumSegmentSize);
        int segmentCount = GetSegmentCount(valueCount, segmentSize);
        return new SegmentSizeRecommendation(segmentSize, segmentCount);
    }
}