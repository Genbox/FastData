using Genbox.FastData.Library.Analysis.Segments;

namespace Genbox.FastData.Library.Analysis.Tests;

public class SegmentPlannerTests
{
    [Theory]
    [InlineData(33_021, SegmentAnalysisConfig.MinimumSegmentSize - 1, 0)]
    [InlineData(33_022, SegmentAnalysisConfig.MinimumSegmentSize, 1)]
    public void Recommend_TailAroundMinimumSize_CountsOnlyFullTail(int valueCount, int expectedTailLength, int additionalSegmentCount)
    {
        SegmentSizeRecommendation recommendation = SegmentPlanner.Recommend(valueCount);

        Assert.Equal(expectedTailLength, valueCount % recommendation.SegmentSize);
        Assert.Equal((valueCount / recommendation.SegmentSize) + additionalSegmentCount, recommendation.SegmentCount);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(SegmentAnalysisConfig.MinimumSegmentSize - 1, 0)]
    [InlineData(SegmentAnalysisConfig.MinimumSegmentSize, 1)]
    public void Recommend_AtMostOneSegment_ReturnsMinimumSegmentSize(int valueCount, int expectedSegmentCount)
    {
        SegmentSizeRecommendation recommendation = SegmentPlanner.Recommend(valueCount);

        Assert.Equal(SegmentAnalysisConfig.MinimumSegmentSize, recommendation.SegmentSize);
        Assert.Equal(expectedSegmentCount, recommendation.SegmentCount);
    }
}