using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Reports;
using Genbox.FastData.Library.TestData;

namespace Genbox.FastData.Library.Analysis.Tests.Misc;

internal static class AnalysisAssertions
{
    /// <summary>The lowest recognition score the generated model datasets must reach.</summary>
    public const double MinimumExpectedRecognitionScore = 0.85d;

    public static void AssertMergedRegion(IntMergedSegmentReport region, ModelType expectedModelType, int firstSegmentIndex, int segmentCount)
    {
        int lastSegmentIndex = (firstSegmentIndex + segmentCount) - 1;

        Assert.Equal(expectedModelType, region.ModelType);
        Assert.Equal(firstSegmentIndex, region.FirstSegmentIndex);
        Assert.Equal(lastSegmentIndex, region.LastSegmentIndex);
        Assert.Equal(firstSegmentIndex * DataGenerator.SegmentSize, region.StartIndex);
        Assert.Equal((lastSegmentIndex + 1) * DataGenerator.SegmentSize, region.EndIndex);
        Assert.Equal(segmentCount, region.SegmentCount);
        Assert.Equal(segmentCount * DataGenerator.SegmentSize, region.ValueCount);
        Assert.InRange(region.MinimumRecognitionScore, MinimumExpectedRecognitionScore, 1.0d);
    }
}