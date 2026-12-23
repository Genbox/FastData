using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Genbox.FastData.Analyzer.UI.Features.Distribution;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using Genbox.FastData.Analyzer.UI.Presentation.Controls;
using Genbox.FastData.Analyzer.UI.Tests.Code;
using LiveChartsCore.Defaults;
using LiveChartsCore.Drawing;
using LiveChartsCore.SkiaSharpView;
using static Genbox.FastData.Analyzer.UI.Tests.Code.HeadlessSessionFixture;

namespace Genbox.FastData.Analyzer.UI.Tests.Presentation.Charts;

[Collection(HeadlessCollection.Name)]
public class ChartHoverTests(HeadlessSessionFixture fixture)
{
    [Fact]
    public Task DataList_KeyboardSelection_ExposesPointValuesAndSelectsPoint() => fixture.RunAsync(() =>
    {
        ChartViewModel model = new ChartViewModel();
        model.Update([
            new ColumnSeries<ObservablePoint>
            {
                Name = "Frequency",
                Values =
                [
                    new ChartToolTipPoint(0, 2, "Bucket 1", [new ChartToolTipRow("Count", "2")]),
                    new ChartToolTipPoint(1, 8, "Bucket 2", [new ChartToolTipRow("Count", "8")])
                ]
            }
        ], [], []);

        int selected = -1;
        ChartPanel panel = new ChartPanel { Title = "Distribution", Chart = model, PointCommand = new RelayCommand<int>(index => selected = index) };
        Window window = new Window { Width = 640, Height = 640, Content = panel };

        try
        {
            ShowFocused(window);
            Expander expander = panel.GetVisualDescendants().OfType<Expander>().Single();
            Assert.True(expander.IsVisible);
            expander.IsExpanded = true;
            window.UpdateLayout();
            ListBox list = FindNamed<ListBox>(panel, ChartPanel.PartDataList);
            Assert.Equal(2, list.ItemCount);
            list.SelectedIndex = 0;
            window.UpdateLayout();
            Assert.IsType<ListBoxItem>(list.ContainerFromIndex(0)).Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            ChartDataItem item = Assert.IsType<ChartDataItem>(list.SelectedItem);
            Assert.Equal("Frequency: Bucket 2. Count: 8", item.AccessibleName);
            ListBoxItem container = Assert.IsType<ListBoxItem>(list.ContainerFromIndex(1));
            Assert.Equal(item.AccessibleName, AutomationProperties.GetName(container));
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.Equal(1, selected);
        }
        finally { window.Close(); }

        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task DistributionChart_HoverAndClick_ShowsRawValuesAndSelectsBucket(bool useLogScale) => fixture.RunAsync(async () =>
    {
        ValueDistributionBucketViewModel[] buckets =
        [
            new ValueDistributionBucketViewModel(1, "0 - 9", 2, 0.2d),
            new ValueDistributionBucketViewModel(2, "10 - 19", 8, 0.8d)
        ];

        ChartViewModel model = new ChartViewModel();
        model.Update(AnalyzerChartFactory.CreateDistributionSeries(buckets, false, useLogScale, AnalyzerChartPalette.Light),
            AnalyzerChartFactory.CreateDistributionXAxes(buckets, AnalyzerChartPalette.Light),
            AnalyzerChartFactory.CreateDistributionYAxes(buckets, false, useLogScale, AnalyzerChartPalette.Light));

        ColumnSeries<ObservablePoint> columns = Assert.IsType<ColumnSeries<ObservablePoint>>(model.Series[0]);
        columns.AnimationsSpeed = TimeSpan.Zero;
        Assert.IsType<LineSeries<ObservablePoint>>(model.Series[1]).AnimationsSpeed = TimeSpan.Zero;
        int selectedBucket = -1;
        ChartPanel panel = new ChartPanel { Title = "Distribution", Chart = model, PointCommand = new RelayCommand<int>(index => selectedBucket = index) };
        Window window = new Window { Width = 640, Height = 480, Content = panel };

        try
        {
            ShowFocused(window);
            SynchronizedCartesianChart chart = FindNamed<SynchronizedCartesianChart>(panel, ChartPanel.PartChart);
            await Wait.UntilAsync(() => chart.CoreChart.DrawMarginSize.Width > 0, true);
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            using WriteableBitmap? frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);

            double top = columns.Values!.ElementAt(1).Y!.Value;
            LvcPointD pixels = chart.ScaleDataToPixels(new LvcPointD(1, (columns.Pivot + top) / 2));
            Point position = chart.TranslatePoint(new Point(pixels.X, pixels.Y), window)!.Value;
            window.MouseMove(position);
            Dispatcher.UIThread.RunJobs();

            Assert.True(FindNamed<Border>(panel, ChartPanel.PartToolTip).IsVisible);
            Assert.Equal("Bucket 2", FindNamed<TextBlock>(panel, ChartPanel.PartToolTipTitle).Text);
            ItemsControl rows = FindNamed<ItemsControl>(panel, ChartPanel.PartToolTipRows);
            Assert.Contains(new ChartToolTipRow("Count", "8"), rows.ItemsSource!.Cast<ChartToolTipRow>());
            window.MouseDown(position, MouseButton.Left);
            window.MouseUp(position, MouseButton.Left);
            Assert.Equal(1, selectedBucket);

            window.MouseMove(new Point(0, 0));
            Assert.False(FindNamed<Border>(panel, ChartPanel.PartToolTip).IsVisible);
        }
        finally { window.Close(); }
    });
}