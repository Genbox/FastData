using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using LiveChartsCore.Drawing;
using LiveChartsCore.Kernel.Sketches;
using LiveChartsCore.Measure;
using ChartPoint = LiveChartsCore.Kernel.ChartPoint;

namespace Genbox.FastData.Analyzer.UI.Presentation.Controls;

/// <summary>A titled chart with header tools, a hover tooltip and a zoom reset.</summary>
[TemplatePart(PartChartHost, typeof(ContentControl))]
[TemplatePart(PartDataList, typeof(ListBox))]
[TemplatePart(PartResetButton, typeof(Button))]
[TemplatePart(PartToolTip, typeof(Border))]
[TemplatePart(PartToolTipTitle, typeof(TextBlock))]
[TemplatePart(PartToolTipRows, typeof(ItemsControl))]
internal sealed class ChartPanel : TemplatedControl
{
    internal const string PartChartHost = "PART_ChartHost";
    internal const string PartDataList = "PART_DataList";
    internal const string PartChart = "PART_Chart";
    internal const string PartResetButton = "PART_ResetButton";
    internal const string PartToolTip = "PART_ToolTip";
    internal const string PartToolTipTitle = "PART_ToolTipTitle";
    internal const string PartToolTipRows = "PART_ToolTipRows";
    private const double ToolTipOffset = 14.0d;
    public static readonly DirectProperty<ChartPanel, ChartPanel?> ChartContentProperty = AvaloniaProperty.RegisterDirect<ChartPanel, ChartPanel?>(nameof(ChartContent), static panel => panel.ChartContent);
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<ChartPanel, string?>(nameof(Title));
    public static readonly StyledProperty<string?> DescriptionProperty = AvaloniaProperty.Register<ChartPanel, string?>(nameof(Description));
    public static readonly StyledProperty<ChartViewModel?> ChartProperty = AvaloniaProperty.Register<ChartPanel, ChartViewModel?>(nameof(Chart));
    public static readonly StyledProperty<object?> ToolsProperty = AvaloniaProperty.Register<ChartPanel, object?>(nameof(Tools));
    public static readonly StyledProperty<double> ChartHeightProperty = AvaloniaProperty.Register<ChartPanel, double>(nameof(ChartHeight), 240.0d);
    public static readonly StyledProperty<object?> FooterProperty = AvaloniaProperty.Register<ChartPanel, object?>(nameof(Footer));
    public static readonly StyledProperty<object?> HeaderContentProperty = AvaloniaProperty.Register<ChartPanel, object?>(nameof(HeaderContent));
    public static readonly StyledProperty<ICommand?> PointCommandProperty = AvaloniaProperty.Register<ChartPanel, ICommand?>(nameof(PointCommand));

    // NoFit: the view stays where the user pans or zooms instead of snapping back to the data bounds; Reset restores the original view.
    public static readonly StyledProperty<ZoomAndPanMode> ZoomModeProperty = AvaloniaProperty.Register<ChartPanel, ZoomAndPanMode>(nameof(ZoomMode), ZoomAndPanMode.Both | ZoomAndPanMode.NoFit);

    private ChartPanel? _chartContent;
    private ContentControl? _chartHost;
    private SynchronizedCartesianChart? _chartView;
    private ListBox? _dataList;
    private ChartToolTipPoint? _hoveredPoint;
    private Border? _pointToolTip;
    private ItemsControl? _pointToolTipRows;
    private TextBlock? _pointToolTipTitle;
    private Button? _resetButton;

    public ChartPanel? ChartContent => _chartContent;
    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string? Description { get => GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }
    public ChartViewModel? Chart { get => GetValue(ChartProperty); set => SetValue(ChartProperty, value); }
    public object? Tools { get => GetValue(ToolsProperty); set => SetValue(ToolsProperty, value); }
    public double ChartHeight { get => GetValue(ChartHeightProperty); set => SetValue(ChartHeightProperty, value); }

    /// <summary>Content shown below the chart, such as a legend.</summary>
    public object? Footer { get => GetValue(FooterProperty); set => SetValue(FooterProperty, value); }

    /// <summary>Content shown in the panel header, between the title and the chart actions.</summary>
    public object? HeaderContent { get => GetValue(HeaderContentProperty); set => SetValue(HeaderContentProperty, value); }

    /// <summary>Executed with the index of a clicked data point.</summary>
    public ICommand? PointCommand { get => GetValue(PointCommandProperty); set => SetValue(PointCommandProperty, value); }

    public ZoomAndPanMode ZoomMode { get => GetValue(ZoomModeProperty); set => SetValue(ZoomModeProperty, value); }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_chartContent != null)
            return;

        // Finish pending input and page layout before constructing the chart.
        Dispatcher.UIThread.Post(() =>
        {
            if (VisualRoot != null)
                SetAndRaise(ChartContentProperty, ref _chartContent, this);
        }, DispatcherPriority.Background);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        if (_chartView != null)
        {
            _chartView.DataPointerDown -= OnDataPointerDown;
            _chartView.PointerMoved -= OnChartPointerMoved;
            _chartView.PointerExited -= OnChartPointerExited;
            _chartView.UpdateStarted -= OnChartUpdateStarted;
        }

        if (_dataList != null)
            _dataList.RemoveHandler(KeyDownEvent, OnDataListKeyDown);

        _dataList = e.NameScope.Find<ListBox>(PartDataList);
        if (_dataList != null)
            _dataList.AddHandler(KeyDownEvent, OnDataListKeyDown, RoutingStrategies.Tunnel);

        if (_chartHost != null)
            _chartHost.LayoutUpdated -= OnChartHostLayoutUpdated;

        _chartHost = e.NameScope.Find<ContentControl>(PartChartHost);
        if (_chartHost != null)
            _chartHost.LayoutUpdated += OnChartHostLayoutUpdated;

        _hoveredPoint = null;
        _chartView = null;
        _resetButton = e.NameScope.Find<Button>(PartResetButton);
        _pointToolTip = e.NameScope.Find<Border>(PartToolTip);
        _pointToolTipTitle = e.NameScope.Find<TextBlock>(PartToolTipTitle);
        _pointToolTipRows = e.NameScope.Find<ItemsControl>(PartToolTipRows);

        UpdateResetVisibility();
    }

    private void OnChartHostLayoutUpdated(object? sender, EventArgs e)
    {
        if (_chartHost?.GetVisualDescendants().OfType<SynchronizedCartesianChart>().FirstOrDefault() is not {} chart)
            return;

        _chartHost.LayoutUpdated -= OnChartHostLayoutUpdated;
        _chartView = chart;
        chart.DataPointerDown += OnDataPointerDown;
        chart.PointerMoved += OnChartPointerMoved;
        chart.PointerExited += OnChartPointerExited;
        chart.UpdateStarted += OnChartUpdateStarted;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ZoomModeProperty)
            UpdateResetVisibility();
    }

    // Charts that cannot zoom or pan have nothing to reset.
    private void UpdateResetVisibility()
    {
        if (_resetButton != null)
            _resetButton.IsVisible = (ZoomMode & ZoomAndPanMode.Both) != ZoomAndPanMode.None;
    }

    // Zooming and panning change the axis limits and redraw the chart, so each update re-checks whether Reset has anything to do.
    private void OnChartUpdateStarted(IChartView chart)
    {
        if (Dispatcher.UIThread.CheckAccess())
            Chart?.RefreshZoomState();
        else
            Dispatcher.UIThread.Post(() => Chart?.RefreshZoomState());
    }

    private void OnChartPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_chartView == null || _pointToolTip == null || _pointToolTipTitle == null || _pointToolTipRows == null)
            return;

        Point position = e.GetPosition(_chartView);
        ChartToolTipPoint? source = _chartView.GetPointsAt(new LvcPointD(position.X, position.Y), FindingStrategy.ExactMatchTakeClosest)
                                              .Select(static point => point.Context.DataSource)
                                              .OfType<ChartToolTipPoint>()
                                              .FirstOrDefault();

        if (source == null)
        {
            _hoveredPoint = null;
            _pointToolTip.IsVisible = false;
            return;
        }

        bool pointChanged = !ReferenceEquals(source, _hoveredPoint);

        if (pointChanged)
        {
            _hoveredPoint = source;
            _pointToolTipTitle.Text = source.ToolTipTitle;
            _pointToolTipRows.ItemsSource = source.ToolTipRows;
        }

        _pointToolTip.IsVisible = true;
        if (pointChanged || !_pointToolTip.IsMeasureValid)
            _pointToolTip.Measure(Size.Infinity);

        Size size = _pointToolTip.DesiredSize;

        // Right of the pointer, or left when that would leave the chart; vertically centered and kept inside it.
        double x = position.X + ToolTipOffset;
        if (x + size.Width > _chartView.Bounds.Width)
            x = Math.Max(0.0d, position.X - ToolTipOffset - size.Width);

        double y = Math.Clamp(position.Y - (size.Height / 2.0d), 0.0d, Math.Max(0.0d, _chartView.Bounds.Height - size.Height));
        Canvas.SetLeft(_pointToolTip, x);
        Canvas.SetTop(_pointToolTip, y);
    }

    private void OnChartPointerExited(object? sender, PointerEventArgs e)
    {
        _hoveredPoint = null;
        if (_pointToolTip != null)
            _pointToolTip.IsVisible = false;
    }

    private void OnDataListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space) || _dataList?.SelectedItem is not ChartDataItem item || PointCommand is not {} command || !command.CanExecute(item.PointIndex))
            return;

        command.Execute(item.PointIndex);
        e.Handled = true;
    }

    private void OnDataPointerDown(IChartView chart, IEnumerable<ChartPoint>? points)
    {
        if (points?.FirstOrDefault() is {} point && PointCommand is {} command && command.CanExecute(point.Index))
            command.Execute(point.Index);
    }
}