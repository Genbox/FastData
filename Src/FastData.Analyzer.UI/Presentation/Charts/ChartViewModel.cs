using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;

namespace Genbox.FastData.Analyzer.UI.Presentation.Charts;

internal sealed partial class ChartViewModel : ObservableObject
{
    private (double? Minimum, double? Maximum)[] _homeXLimits = [];
    private (double? Minimum, double? Maximum)[] _homeYLimits = [];

    /// <summary>True when the user has zoomed or panned away from the view the chart was created with.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ResetCommand))]
    public partial bool IsZoomed { get; set; }

    public IReadOnlyList<ChartDataItem> DataItems { get; private set; } = [];

    public bool HasDataItems => DataItems.Count > 0;

    public ISeries[] Series { get; private set; } = [];

    public Axis[] XAxes { get; private set; } = [];

    public Axis[] YAxes { get; private set; } = [];

    public RectangularSection[] Sections { get; private set; } = [];

    public void Update(ISeries[] series, Axis[] xAxes, Axis[] yAxes, RectangularSection[]? sections = null)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(xAxes);
        ArgumentNullException.ThrowIfNull(yAxes);

        OnPropertyChanging(nameof(Series));
        OnPropertyChanging(nameof(XAxes));
        OnPropertyChanging(nameof(YAxes));
        OnPropertyChanging(nameof(Sections));

        DataItems = CreateDataItems(series);
        Series = series;
        XAxes = xAxes;
        YAxes = yAxes;
        Sections = sections ?? [];
        _homeXLimits = CaptureLimits(xAxes);
        _homeYLimits = CaptureLimits(yAxes);
        IsZoomed = false;

        OnPropertyChanged(nameof(DataItems));
        OnPropertyChanged(nameof(HasDataItems));
        OnPropertyChanged(nameof(Series));
        OnPropertyChanged(nameof(XAxes));
        OnPropertyChanged(nameof(YAxes));
        OnPropertyChanged(nameof(Sections));
    }

    internal void Update(ChartDefinition chart) => Update(chart.Series, chart.XAxes, chart.YAxes, chart.Sections);

    public void Clear() => Update([], [], []);

    [RelayCommand(CanExecute = nameof(IsZoomed))]
    public void Reset()
    {
        RestoreLimits(XAxes, _homeXLimits);
        RestoreLimits(YAxes, _homeYLimits);
        IsZoomed = false;
    }

    /// <summary>Compares the axis limits with the original view. Called after each chart update, which includes zooming and panning.</summary>
    public void RefreshZoomState() => IsZoomed = !HasLimits(XAxes, _homeXLimits) || !HasLimits(YAxes, _homeYLimits);

    private static List<ChartDataItem> CreateDataItems(ISeries[] series)
    {
        List<ChartDataItem> items = [];

        foreach (ISeries item in series)
        {
            if (item.Values == null)
                continue;

            int index = 0;

            foreach (object? value in item.Values)
            {
                if (value is ChartToolTipPoint point)
                    items.Add(new ChartDataItem(item.Name, point, index));

                index++;
            }
        }

        return items;
    }

    private static bool HasLimits(Axis[] axes, (double? Minimum, double? Maximum)[] limits)
    {
        if (axes.Length != limits.Length)
            return false;

        for (int i = 0; i < axes.Length; i++)
        {
            if (!Nullable.Equals(axes[i].MinLimit, limits[i].Minimum) || !Nullable.Equals(axes[i].MaxLimit, limits[i].Maximum))
                return false;
        }

        return true;
    }

    private static (double? Minimum, double? Maximum)[] CaptureLimits(Axis[] axes)
    {
        (double? Minimum, double? Maximum)[] limits = new (double? Minimum, double? Maximum)[axes.Length];

        for (int i = 0; i < axes.Length; i++)
            limits[i] = (axes[i].MinLimit, axes[i].MaxLimit);

        return limits;
    }

    private static void RestoreLimits(Axis[] axes, (double? Minimum, double? Maximum)[] limits)
    {
        for (int i = 0; i < axes.Length; i++)
        {
            axes[i].MinLimit = limits[i].Minimum;
            axes[i].MaxLimit = limits[i].Maximum;
        }
    }
}