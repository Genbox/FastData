using CommunityToolkit.Mvvm.ComponentModel;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using static Genbox.FastData.Analyzer.UI.Presentation.Charts.AnalyzerChartFactory;

namespace Genbox.FastData.Analyzer.UI.Features.Summary;

internal sealed partial class SummaryTabViewModel : ObservableObject
{
    private ChartData? _chart;

    private AnalyzerChartPalette _palette = AnalyzerChartPalette.Light;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGlance))]
    public partial SummaryTabData Display { get; set; } = new SummaryTabData([], [], []);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDefaultStructure))]
    [NotifyPropertyChangedFor(nameof(HasGlance))]
    public partial string DefaultStructure { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDefaultStructureReason))]
    public partial string DefaultStructureReason { get; set; } = string.Empty;

    public bool HasDefaultStructure => DefaultStructure.Length > 0;
    public bool HasDefaultStructureReason => HasDefaultStructure && DefaultStructureReason.Length > 0;
    public bool HasGlance => Display.HasGlance || HasDefaultStructure;

    public ChartViewModel SummaryChart { get; } = new ChartViewModel();

    internal void Apply(ChartData chart, SummaryTabData data)
    {
        _chart = chart;
        Display = data;
        ApplyChart();
    }

    internal void SetChartPalette(AnalyzerChartPalette palette)
    {
        _palette = palette;
        ApplyChart();
    }

    private void ApplyChart()
    {
        if (_chart is not {} chart)
            return;

        SummaryChart.Update(CreateValueLine(chart, Display.ChartTitle, _palette, Display.ChartValueLabel));
    }
}