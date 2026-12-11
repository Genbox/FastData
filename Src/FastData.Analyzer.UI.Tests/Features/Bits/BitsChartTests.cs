using System.Globalization;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using Genbox.FastData.Analyzer.UI.Settings;
using Genbox.FastData.Analyzer.UI.Shell;
using Genbox.FastData.Analyzer.UI.Tests.Code;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;

namespace Genbox.FastData.Analyzer.UI.Tests.Features.Bits;

public class BitsChartTests
{
    [Theory]
    [InlineData(true, "15", "0")]
    [InlineData(false, "0", "15")]
    public async Task BitCharts_FollowTheSavedBitOrder(bool mostSignificantBitFirst, string first, string last)
    {
        using TempFile file = TempFile.Create(Enumerable.Range(0, 300));
        using MainWindowViewModel viewModel = ViewModels.CreateMain();

        await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        await viewModel.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);

        viewModel.ApplyUserDefaults(new UserDefaults { MostSignificantBitFirst = mostSignificantBitFirst });

        string[] distribution = viewModel.BitsTab.BitDistributionChart.XAxes[0].Labels!.ToArray();
        Assert.Equal(first, distribution[0]);
        Assert.Equal(last, distribution[^1]);
        Assert.Equal(distribution, viewModel.BitsTab.BitEntropyChart.XAxes[0].Labels);

        // Gaps never exceed the value width, so the delta chart shows the same bits as the value charts.
        Assert.Equal(distribution, viewModel.BitsTab.DeltaBitDistributionChart.XAxes[0].Labels);
        Assert.Equal(first, viewModel.BitsTab.BitBytes[0].Bits[0].Status.Bit.ToString(CultureInfo.InvariantCulture));

        ChartToolTipPoint distributionPoint = FirstPoint(viewModel.BitsTab.BitDistributionChart);
        Assert.Equal($"Bit {first}", distributionPoint.ToolTipTitle);
        Assert.Equal("Total values", distributionPoint.ToolTipRows[1].Label);
        Assert.Equal("300", distributionPoint.ToolTipRows[1].Value);
        ChartToolTipPoint entropyPoint = FirstPoint(viewModel.BitsTab.BitEntropyChart);
        Assert.Equal(distributionPoint.ToolTipTitle, entropyPoint.ToolTipTitle);
        Assert.Equal("Entropy", entropyPoint.ToolTipRows[3].Label);
        ChartToolTipPoint deltaPoint = FirstPoint(viewModel.BitsTab.DeltaBitDistributionChart);
        Assert.StartsWith("Delta bit ", deltaPoint.ToolTipTitle, StringComparison.Ordinal);
        Assert.Equal("Total gaps", deltaPoint.ToolTipRows[1].Label);
        Assert.Equal("299", deltaPoint.ToolTipRows[1].Value);
        ChartToolTipPoint popcountPoint = FirstPoint(viewModel.BitsTab.PopcountChart);
        Assert.Equal("Popcount 0", popcountPoint.ToolTipTitle);
        Assert.Equal("1", popcountPoint.ToolTipRows[0].Value);
        Assert.Equal("300", popcountPoint.ToolTipRows[2].Value);

        static ChartToolTipPoint FirstPoint(ChartViewModel chart) =>
            Assert.IsAssignableFrom<ChartToolTipPoint>(Assert.IsType<ColumnSeries<ObservablePoint>>(Assert.Single(chart.Series)).Values!.First());
    }
}