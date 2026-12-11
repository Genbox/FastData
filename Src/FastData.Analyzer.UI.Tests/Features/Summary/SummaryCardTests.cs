using Genbox.FastData.Library.Analysis.Orchestration;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Features.Summary;
using Genbox.FastData.Analyzer.UI.Presentation.Statistics;

namespace Genbox.FastData.Analyzer.UI.Tests.Features.Summary;

public class SummaryCardTests
{
    [Fact]
    public async Task IntegerCards_ShowSharesRangeAndCenterWithoutTooltipsForSmallValues()
    {
        SummaryTabData summary = await AnalyzeAsync([1, 2, 3, 3]);
        SummaryCardViewModel[] cards = Assert.IsAssignableFrom<IReadOnlyList<SummaryCardViewModel>>(summary.Cards).ToArray();

        Assert.Equal(["Unique", "Duplicates", "Range", "Average"], cards.Select(static card => card.Name), StringComparer.Ordinal);

        SummaryCardViewModel unique = cards[0];
        Assert.Equal("3", unique.Value);
        Assert.Equal("of 4 values", unique.Detail);
        Assert.Equal(0.75d, unique.Share);
        Assert.Null(unique.ValueToolTip);

        SummaryCardViewModel duplicates = cards[1];
        Assert.Equal("1", duplicates.Value);
        Assert.Equal("25.0 % of values", duplicates.Detail);
        Assert.True(duplicates.IsAttentionShare);

        SummaryCardViewModel range = cards[2];
        Assert.Equal("1 – 3", range.Value);
        Assert.Equal("Span 2", range.Detail);
        Assert.Null(range.ValueToolTip);
        Assert.Null(range.DetailToolTip);

        SummaryCardViewModel average = cards[3];
        Assert.True(average.HasMarkers);
        Assert.True(average.HasSecondaryMarker);
        Assert.InRange(average.PrimaryMarker!.Value, 0.0d, 1.0d);
        Assert.InRange(average.SecondaryMarker!.Value, 0.0d, 1.0d);
        Assert.Equal("1", average.RangeStart);
        Assert.Equal("3", average.RangeEnd);
    }

    [Fact]
    public async Task IntegerCards_ShortenLargeValuesAndKeepTheFullValueForHover()
    {
        SummaryTabData summary = await AnalyzeAsync([0, 5_000_000, 9_871_552]);
        SummaryCardViewModel range = Assert.Single(summary.Cards, static card => card.Name == "Range");
        SummaryCardViewModel average = Assert.Single(summary.Cards, static card => card.Name == "Average");

        Assert.Equal("0 – 9.87M", range.Value);
        Assert.Equal("0 – 9,871,552", range.ValueToolTip);
        Assert.Equal("Span 9.87M", range.Detail);
        Assert.Equal("Span 9,871,552", range.DetailToolTip);
        Assert.Equal("4.96M", average.Value);
        Assert.Equal("4,957,184.00", average.ValueToolTip);
        Assert.Equal("9.87M", average.RangeEnd);
        Assert.Equal("9,871,552", average.RangeEndToolTip);
        Assert.Null(average.RangeStartToolTip);
    }

    private static async Task<SummaryTabData> AnalyzeAsync(int[] values)
    {
        AnalyzerFileAnalysisService service = new AnalyzerFileAnalysisService();
        AnalysisResult result = await service.AnalyzeAsync(values, SegmentAnalysisConfig.MinimumSegmentSize, null, TestContext.Current.CancellationToken);
        return result.Summary;
    }
}