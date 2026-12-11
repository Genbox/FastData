using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Genbox.FastData.Analyzer.UI.Features.Summary;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using Genbox.FastData.Analyzer.UI.Presentation.Controls;
using Genbox.FastData.Analyzer.UI.Settings;
using Genbox.FastData.Analyzer.UI.Shell;
using Genbox.FastData.Analyzer.UI.Tests.Code;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace Genbox.FastData.Analyzer.UI.Tests.Shell;

[Collection(HeadlessCollection.Name)]
public class ThemeTests(HeadlessSessionFixture fixture)
{
    [Fact]
    public Task CycleThemeCommand_CyclesSystemDarkLightPersistsEachStepAndRebuildsCharts() => fixture.RunAsync(async () =>
    {
        Application application = Application.Current!;
        ThemeVariant? originalTheme = application.RequestedThemeVariant;
        RecordingSettingsStore store = new RecordingSettingsStore(new AppSettings { Theme = AppTheme.Light });
        using AppPreferencesService themeService = new AppPreferencesService(application, store);
        themeService.Initialize();
        using MainWindowViewModel viewModel = ViewModels.CreateMain(themeService: themeService);
        viewModel.SummaryTab.Apply(AnalyzerChartFactory.CreateBaseChart([0, 1]), new SummaryTabData([], [], []));
        Window window = new Window
        {
            Width = 640,
            Height = 480,
            Content = new ChartPanel { Chart = viewModel.SummaryTab.SummaryChart }
        };

        try
        {
            window.Show();
            RenderChart();
            Axis lightAxis = Assert.Single(viewModel.SummaryTab.SummaryChart.XAxes);
            Assert.Equal(AnalyzerChartPalette.Light.LabelColor, Assert.IsType<SolidColorPaint>(lightAxis.LabelsPaint).Color);
            Assert.Equal(AnalyzerChartPalette.Light.ValueColor, GetValueStroke(viewModel).Color);

            await viewModel.CycleThemeCommand.ExecuteAsync(null);
            RenderChart();
            Assert.Equal(AppTheme.System, store.Saved!.Theme);
            Assert.True(viewModel.IsSystemTheme);
            Assert.Equal("Theme: System. Click for Dark.", viewModel.ThemeButtonText);

            await viewModel.CycleThemeCommand.ExecuteAsync(null);
            RenderChart();
            Assert.Equal(AppTheme.Dark, store.Saved.Theme);
            Assert.Equal(AppTheme.Dark, viewModel.CurrentTheme);
            Assert.True(viewModel.IsDarkTheme);
            Assert.False(viewModel.IsLightTheme);
            Assert.Equal(ThemeVariant.Dark, application.RequestedThemeVariant);
            Axis darkAxis = Assert.Single(viewModel.SummaryTab.SummaryChart.XAxes);
            Assert.NotSame(lightAxis, darkAxis);
            Assert.Equal(AnalyzerChartPalette.Dark.LabelColor, Assert.IsType<SolidColorPaint>(darkAxis.LabelsPaint).Color);
            Assert.Equal(AnalyzerChartPalette.Dark.ValueColor, GetValueStroke(viewModel).Color);

            await viewModel.CycleThemeCommand.ExecuteAsync(null);
            RenderChart();
            Assert.Equal(AppTheme.Light, store.Saved.Theme);
            Assert.True(viewModel.IsLightTheme);
        }
        finally
        {
            window.Close();
            application.RequestedThemeVariant = originalTheme;
        }

        void RenderChart()
        {
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            using WriteableBitmap? frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
        }
    });

    [Fact]
    public Task CompactLayout_CollapsesTemporarilyAndRestoresExpandedPreference() => fixture.RunAsync(async () =>
    {
        RecordingSettingsStore store = new RecordingSettingsStore(new AppSettings { Theme = AppTheme.System });
        using AppPreferencesService themeService = new AppPreferencesService(new Application(), store);
        themeService.Initialize();
        using MainWindowViewModel viewModel = ViewModels.CreateMain(themeService: themeService);

        viewModel.SetCompactLayout(true);
        Assert.True(viewModel.IsNavCollapsed);

        viewModel.SetCompactLayout(false);
        Assert.False(viewModel.IsNavCollapsed);
        Assert.Null(store.Saved);

        await viewModel.ToggleNavCommand.ExecuteAsync(null);
        Assert.True(viewModel.IsNavCollapsed);
        Assert.True(store.Saved!.IsNavCollapsed);
    });

    private static SolidColorPaint GetValueStroke(MainWindowViewModel viewModel) => Assert.IsType<SolidColorPaint>(Assert.IsType<LineSeries<ObservablePoint>>(Assert.Single(viewModel.SummaryTab.SummaryChart.Series)).Stroke);
}