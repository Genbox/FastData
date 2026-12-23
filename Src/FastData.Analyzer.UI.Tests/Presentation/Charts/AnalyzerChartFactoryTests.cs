using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Features.Distribution;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using Genbox.FastData.Library.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Stats;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;

namespace Genbox.FastData.Analyzer.UI.Tests.Presentation.Charts;

public class AnalyzerChartFactoryTests
{
    [Fact]
    public void ResetCommand_ZoomedChart_RestoresHomeLimits()
    {
        ISeries[] series = AnalyzerChartFactory.CreateValueLineSeries(AnalyzerChartFactory.CreateBaseChart([0, 1]), "Values", AnalyzerChartPalette.Light);
        Axis[] xAxes = [new Axis { MinLimit = 1.0d, MaxLimit = 5.0d }];
        Axis[] yAxes = [new Axis { MinLimit = -2.0d, MaxLimit = 8.0d }];
        RectangularSection[] sections = [new RectangularSection { Xi = 2.0d, Xj = 3.0d }];
        ChartViewModel viewModel = new ChartViewModel();

        viewModel.Update(series, xAxes, yAxes, sections);
        xAxes[0].MinLimit = 2.0d;
        xAxes[0].MaxLimit = 4.0d;
        yAxes[0].MinLimit = 0.0d;
        yAxes[0].MaxLimit = 6.0d;
        Assert.False(viewModel.ResetCommand.CanExecute(null));
        viewModel.RefreshZoomState();
        Assert.True(viewModel.IsZoomed);
        Assert.True(viewModel.ResetCommand.CanExecute(null));

        viewModel.ResetCommand.Execute(null);

        Assert.False(viewModel.IsZoomed);
        Assert.False(viewModel.ResetCommand.CanExecute(null));
        Assert.Equal(1.0d, xAxes[0].MinLimit);
        Assert.Equal(5.0d, xAxes[0].MaxLimit);
        Assert.Equal(-2.0d, yAxes[0].MinLimit);
        Assert.Equal(8.0d, yAxes[0].MaxLimit);
    }

    [Fact]
    public void CreateStringLengthChart_SparseFrequencies_SamplesSortedLengths()
    {
        StringLengthStats lengths = new StringLengthStats(1,
            8,
            20,
            5,
            new[] { new StringLengthFrequency(1, 2), new StringLengthFrequency(4, 2), new StringLengthFrequency(8, 1) });

        ChartData chart = AnalyzerChartFactory.CreateStringLengthChart(lengths);

        Assert.Equal(5, chart.TotalValueCount);
        Assert.Equal([0.0d, 1.0d, 2.0d, 3.0d, 4.0d], chart.Points.Select(static point => point.Index));
        Assert.Equal([1.0d, 1.0d, 4.0d, 4.0d, 8.0d], chart.Points.Select(static point => point.Value));
        LineSeries<ObservablePoint> line = Assert.IsType<LineSeries<ObservablePoint>>(Assert.Single(AnalyzerChartFactory.CreateValueLineSeries(chart, "UTF-8 length overview", AnalyzerChartPalette.Light, "UTF-8 bytes")));
        ChartToolTipPoint point = Assert.IsAssignableFrom<ChartToolTipPoint>(line.Values!.Last());
        Assert.Equal([new ChartToolTipRow("Index", "4"), new ChartToolTipRow("UTF-8 bytes", "8")], point.ToolTipRows);
    }

    [Fact]
    public void CreateDistributionXAxes_BucketRanges_LabelsValuesAndRanges()
    {
        ValueDistributionBucketViewModel[] buckets =
        [
            new ValueDistributionBucketViewModel(1, "4 - 4", 6, 0.5d, AxisLabel: "4"),
            new ValueDistributionBucketViewModel(2, "5 - 8", 6, 0.5d)
        ];

        Axis axis = AnalyzerChartFactory.CreateDistributionXAxes(buckets, AnalyzerChartPalette.Light)[0];
        Assert.Equal("4", axis.Labeler(0));
        Assert.Equal("5 - 8", axis.Labeler(1));
    }

    [Theory]
    [InlineData(512.0d, "512 B")]
    [InlineData(66_304.0d, "64.75 KiB")]
    [InlineData(3_145_728.0d, "3.00 MiB")]
    public void FormatBytes_MemorySize_UsesLargestFittingUnit(double bytes, string expected) => Assert.Equal(expected, AnalyzerNumberFormat.FormatBytes(bytes));

    [Theory]
    [InlineData(0.0d, "below resolution")]
    [InlineData(1.987d, "1.99 ns")]
    [InlineData(856.74d, "856.7 ns")]
    [InlineData(4_455.73d, "4.46 µs")]
    [InlineData(2_500_000.0d, "2.50 ms")]
    public void FormatQueryTime_Nanoseconds_UsesLargestFittingUnit(double nanoseconds, string expected) => Assert.Equal(expected, AnalyzerChartFactory.FormatQueryTime(nanoseconds));

    [Fact]
    public void CreateDistributionSeries_LogScale_TransformsCountsAndKeepsRawToolTips()
    {
        ValueDistributionBucketViewModel[] buckets = CreateDistributionBuckets();

        ISeries[] series = AnalyzerChartFactory.CreateDistributionSeries(buckets, false, true, AnalyzerChartPalette.Light);

        ColumnSeries<ObservablePoint> columns = Assert.IsType<ColumnSeries<ObservablePoint>>(series[0]);
        ObservablePoint[] points = columns.Values!.ToArray();
        double[] values = points.Select(static point => point.Y!.Value).ToArray();
        Assert.True(double.IsNaN(values[0]));
        Assert.Equal(0.0d, values[1]);
        Assert.Equal(1.0d, values[2]);
        Assert.Equal(2.0d, values[3]);
        Assert.False(columns.ShowDataLabels);

        ChartToolTipPoint source = Assert.IsAssignableFrom<ChartToolTipPoint>(points[3]);
        Assert.Equal("Bucket 100", source.ToolTipTitle);
        Assert.Equal([
            new ChartToolTipRow("Range", "100 - 199"),
            new ChartToolTipRow("Count", "100"),
            new ChartToolTipRow("Share", "90.0 %"),
            new ChartToolTipRow("Cumulative share", "100.0 %")
        ], source.ToolTipRows);

        Assert.Equal(3.0d, points[3].X);

        LineSeries<ObservablePoint> cdf = Assert.IsType<LineSeries<ObservablePoint>>(series[1]);
        ObservablePoint[] cdfValues = Assert.IsAssignableFrom<IReadOnlyCollection<ObservablePoint>>(cdf.Values).ToArray();
        Assert.Equal(1, cdf.ScalesYAt);
        Assert.Equal(0.0d, cdfValues[0].Y!.Value, 12);
        Assert.Equal(0.01d, cdfValues[1].Y!.Value, 12);
        Assert.Equal(0.10d, cdfValues[2].Y!.Value, 12);
        Assert.Equal(1.0d, cdfValues[3].Y!.Value, 12);

        Axis[] axes = AnalyzerChartFactory.CreateDistributionYAxes(buckets, false, true, AnalyzerChartPalette.Light);
        Axis countAxis = axes[0];
        Assert.IsNotType<LogarithmicAxis>(countAxis);
        Assert.Equal(Math.Log10(0.8d), countAxis.MinLimit);
        Assert.Equal(Math.Log10(114.0d), countAxis.MaxLimit);
        Assert.Equal(countAxis.MinLimit!.Value, columns.Pivot, 5);
        Assert.Equal(1.0d, countAxis.MinStep);
        Assert.NotNull(countAxis.Labeler);
        Assert.Equal("1", countAxis.Labeler(0.0d));
        Assert.Equal("10", countAxis.Labeler(1.0d));
        Assert.Equal("100", countAxis.Labeler(2.0d));

        Axis percentAxis = AnalyzerChartFactory.CreateDistributionYAxes(buckets, true, true, AnalyzerChartPalette.Light)[0];
        Assert.NotNull(percentAxis.Labeler);
        Assert.Equal("1 %", percentAxis.Labeler(-2.0d));
        Assert.Equal("10 %", percentAxis.Labeler(-1.0d));
        Assert.Equal("100 %", percentAxis.Labeler(0.0d));

        Axis cdfAxis = axes[1];
        Assert.Equal(0.0d, cdfAxis.MinLimit);
        Assert.Equal(1.0d, cdfAxis.MaxLimit);
        Assert.Equal("50 %", cdfAxis.Labeler(0.5d));
    }

    [Fact]
    public void CreateValueLineSeries_ValuesBeyondPlotPrecision_KeepsOriginalValuesInToolTips()
    {
        ChartData integers = AnalyzerChartFactory.CreateBaseChart(new[] { long.MinValue, 9007199254740993, long.MaxValue });
        ChartData floatingPoint = AnalyzerChartFactory.CreateFloatingPointChart(new[] { -double.MaxValue, 1.2345678901234567d, double.MaxValue });

        AssertValue(integers, "9,007,199,254,740,993");
        AssertValue(floatingPoint, "1.2345678901234567");

        static void AssertValue(ChartData chart, string expected)
        {
            LineSeries<ObservablePoint> line = Assert.IsType<LineSeries<ObservablePoint>>(Assert.Single(AnalyzerChartFactory.CreateValueLineSeries(chart, "Value overview", AnalyzerChartPalette.Light)));
            ChartToolTipPoint point = Assert.IsAssignableFrom<ChartToolTipPoint>(line.Values!.ElementAt(1));
            Assert.Equal("Value overview", point.ToolTipTitle);
            Assert.Equal([new ChartToolTipRow("Index", "1"), new ChartToolTipRow("Value", expected)], point.ToolTipRows);
        }
    }

    [Fact]
    public void CreateSegmentSeries_OffsetValues_DescribesRegionAndOriginalValuesInToolTips()
    {
        long[] values = [9007199254740993, 9007199254740994, 9007199254740995, 9007199254740996];
        ChartData chart = AnalyzerChartFactory.CreateBaseChart(values);
        IntMergedSegmentReport[] segments =
        [
            new IntMergedSegmentReport(0, 0, 0, 2, ModelType.Linear, 0.9d, 0.9d),
            new IntMergedSegmentReport(1, 1, 2, 4, ModelType.PowerLaw, 0.8d, 0.8d)
        ];

        IntegerSegmentStateItem[] source = [new IntegerSegmentStateItem(values[0], values[1]), new IntegerSegmentStateItem(values[2], values[3])];

        ISeries[] series = AnalyzerChartFactory.CreateSegmentSeries(chart, segments, source, AnalyzerChartPalette.Light);
        LineSeries<ObservablePoint>[] lines = series.OfType<LineSeries<ObservablePoint>>().ToArray();
        ChartToolTipPoint first = Assert.IsAssignableFrom<ChartToolTipPoint>(lines[0].Values!.First());
        Assert.Equal("Segment S0 · Linear", first.ToolTipTitle);
        Assert.Equal("9,007,199,254,740,993", first.ToolTipRows[1].Value);
        Assert.Equal("90.0 %", first.ToolTipRows[2].Value);
        ChartToolTipPoint connection = Assert.IsAssignableFrom<ChartToolTipPoint>(lines[1].Values!.First());
        Assert.Equal("Segment S0 · Linear", connection.ToolTipTitle);
        Assert.Equal("1", connection.ToolTipRows[0].Value);
        ChartToolTipPoint last = Assert.IsAssignableFrom<ChartToolTipPoint>(lines[1].Values!.Last());
        Assert.Equal("Segment S1 · Power law", last.ToolTipTitle);
        Assert.Equal("3", last.ToolTipRows[0].Value);
        ScatterSeries<ObservablePoint> boundaries = Assert.Single(series.OfType<ScatterSeries<ObservablePoint>>());
        ChartToolTipPoint boundary = Assert.IsAssignableFrom<ChartToolTipPoint>(boundaries.Values!.Last());
        Assert.Equal(last.ToolTipTitle, boundary.ToolTipTitle);
        Assert.Equal("9,007,199,254,740,996", boundary.ToolTipRows[1].Value);
    }

    private static ValueDistributionBucketViewModel[] CreateDistributionBuckets() =>
    [
        new ValueDistributionBucketViewModel(0, "0", 0, 0.0d),
        new ValueDistributionBucketViewModel(1, "1", 1, 0.01d),
        new ValueDistributionBucketViewModel(10, "10 - 19", 10, 0.09d),
        new ValueDistributionBucketViewModel(100, "100 - 199", 100, 0.90d)
    ];
}