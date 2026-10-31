using Genbox.FastData.Library.Analysis.Abstracts;
using Genbox.FastData.Library.Analysis.Analysis;
using Genbox.FastData.Library.Analysis.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Library.TestData;
using Genbox.FastData.Library.Analysis.Tests.Misc;

namespace Genbox.FastData.Library.Analysis.Tests;

public class DataAnalyzerTests
{
    [Fact]
    public void AnalyzeAndMerge_FindsEachGeneratedStatisticalModelRegion()
    {
        const int SegmentsPerModel = 2;

        CompositeModelDataSet data = DataGenerator.GenerateSegments(DataGenerator.AllModelTypes, segmentsPerModel: SegmentsPerModel);
        IntSegmentReport<ulong>[] segments = DataAnalyzer.Analyze(data.Values, new IntAnalyzer<ulong>(), AnalysisTestConfig.DefaultAnalysis, TestContext.Current.CancellationToken);

        Assert.Equal(data.SegmentModelTypes.Length, segments.Length);

        for (int i = 0; i < segments.Length; i++)
        {
            Assert.Equal(i, segments[i].SegmentIndex);
            Assert.Equal(i * DataGenerator.SegmentSize, segments[i].StartIndex);
            Assert.Equal((i + 1) * DataGenerator.SegmentSize, segments[i].EndIndex);
            Assert.Equal(data.SegmentModelTypes[i], segments[i].SelectedModel.Type);
            Assert.InRange(segments[i].SelectedModel.RecognitionScore, AnalysisAssertions.MinimumExpectedRecognitionScore, 1.0d);
        }

        IReadOnlyList<IntMergedSegmentReport> merged = SegmentMerger.Merge(segments, AnalysisTestConfig.DefaultMerge, TestContext.Current.CancellationToken);

        Assert.Equal(data.MergedModelTypes.Length, merged.Count);

        for (int i = 0; i < merged.Count; i++)
        {
            int firstSegmentIndex = i * SegmentsPerModel;
            AnalysisAssertions.AssertMergedRegion(merged[i], data.MergedModelTypes[i], firstSegmentIndex, SegmentsPerModel);
        }
    }

    [Theory]
    [InlineData(SegmentAnalysisConfig.MinimumSegmentSize, (SegmentAnalysisConfig.MinimumSegmentSize * 3) - 1)]
    [InlineData(300, 300 + SegmentAnalysisConfig.MinimumSegmentSize)]
    public void Analyze_ReturnsExpectedTailSegment(int segmentSize, int valueCount)
    {
        int[] values = Enumerable.Range(0, valueCount).ToArray();
        SegmentAnalysisConfig config = AnalysisTestConfig.DefaultAnalysis with { SegmentSize = segmentSize };

        RecordingSegmentReport[] segments = DataAnalyzer.Analyze(values, new RecordingAnalyzer(), config, TestContext.Current.CancellationToken);

        Assert.Equal([
                new RecordingSegmentReport(0, 0, segmentSize, 0, segmentSize - 1),
                new RecordingSegmentReport(1, segmentSize, values.Length, segmentSize, values.Length - 1)
            ],
            segments);
    }

    [Fact]
    public void Analyze_ParallelAndSequentialProduceSameSegments()
    {
        const int SegmentSize = SegmentAnalysisConfig.MinimumSegmentSize;

        int[] values = Enumerable.Range(0, SegmentSize * 4).ToArray();
        SegmentAnalysisConfig sequentialConfig = AnalysisTestConfig.DefaultAnalysis;
        SegmentAnalysisConfig parallelConfig = AnalysisTestConfig.ParallelAnalysis;

        RecordingSegmentReport[] sequential = DataAnalyzer.Analyze(values, new RecordingAnalyzer(), sequentialConfig, TestContext.Current.CancellationToken);
        RecordingSegmentReport[] parallel = DataAnalyzer.Analyze(values, new RecordingAnalyzer(), parallelConfig, TestContext.Current.CancellationToken);
        Assert.Equal(sequential, parallel);
    }

    private sealed class RecordingAnalyzer : IDataAnalyzer<int, RecordingSegmentReport>
    {
        public RecordingSegmentReport AnalyzeSegment(ReadOnlyMemory<int> values, int segmentIndex, int startIndex, int length, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            ReadOnlySpan<int> segment = values.Span.Slice(startIndex, length);
            return new RecordingSegmentReport(segmentIndex, startIndex, startIndex + length, segment[0], segment[^1]);
        }
    }

    private sealed record RecordingSegmentReport(int SegmentIndex, int StartIndex, int EndIndex, int FirstValue, int LastValue);
}