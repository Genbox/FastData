using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using Genbox.FastData.Analyzer.UI.Settings;

namespace Genbox.FastData.Analyzer.UI.Shell;

internal partial class MainWindow : Window
{
    private const double CompactNavWidth = 900;
    private PixelPoint _normalPosition;
    private Size _normalSize;
    private bool _placementSavePending;
    private bool _placementSaved;
    private AppPreferencesService? _placementStore;
    private WindowState _windowStateBeforeFullScreen = WindowState.Normal;

    public MainWindow()
    {
        InitializeComponent();
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F11), Command = new RelayCommand(ToggleFullScreen) });
        SizeChanged += OnSizeChanged;
        PositionChanged += OnPositionChanged;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    /// <summary>Restores the saved size, position and maximized state, and saves them again when the window closes.</summary>
    internal void RestorePlacement(AppPreferencesService placementStore)
    {
        ArgumentNullException.ThrowIfNull(placementStore);
        _placementStore = placementStore;
        Closing += OnClosingSavePlacement;

        if (placementStore.WindowPlacement is not {} placement)
            return;

        PixelPoint position = new PixelPoint(placement.X, placement.Y);
        Screen? screen = Screens.ScreenFromPoint(position) ?? Screens.Primary ?? Screens.All.FirstOrDefault();

        if (screen != null)
        {
            PixelRect area = screen.WorkingArea;
            double scaling = screen.Scaling;

            // Leave room for native decorations, which may not be measured before the window opens.
            double chromeWidth = FrameSize is {} frame ? Math.Max(0.0d, frame.Width - ClientSize.Width) : 16.0d;
            double chromeHeight = FrameSize is {} size ? Math.Max(0.0d, size.Height - ClientSize.Height) : 48.0d;
            double availableWidth = Math.Max(1.0d, (area.Width / scaling) - chromeWidth);
            double availableHeight = Math.Max(1.0d, (area.Height / scaling) - chromeHeight);
            MinWidth = Math.Min(MinWidth, availableWidth);
            MinHeight = Math.Min(MinHeight, availableHeight);
            Width = Math.Clamp(placement.Width, MinWidth, availableWidth);
            Height = Math.Clamp(placement.Height, MinHeight, availableHeight);
            PixelSize outerSize = PixelSize.FromSize(new Size(Width + chromeWidth, Height + chromeHeight), scaling);
            Position = new PixelPoint(Math.Clamp(position.X, area.X, Math.Max(area.X, area.Right - outerSize.Width)),
                Math.Clamp(position.Y, area.Y, Math.Max(area.Y, area.Bottom - outerSize.Height)));
            WindowStartupLocation = WindowStartupLocation.Manual;
        }
        else
        {
            Width = Math.Max(MinWidth, placement.Width);
            Height = Math.Max(MinHeight, placement.Height);
        }

        if (placement.IsMaximized)
            WindowState = WindowState.Maximized;
    }

    internal WindowPlacement CapturePlacement()
    {
        bool isNormal = WindowState == WindowState.Normal;
        PixelPoint position = isNormal ? Position : _normalPosition;
        Size size = isNormal || _normalSize == default ? new Size(Width, Height) : _normalSize;
        bool isMaximized = WindowState == WindowState.Maximized || (WindowState == WindowState.FullScreen && _windowStateBeforeFullScreen == WindowState.Maximized);
        return new WindowPlacement(position.X, position.Y, size.Width, size.Height, isMaximized);
    }

    [SuppressMessage("Correctness", "IDISP007:Don't dispose injected", Justification = "Closing the main window cancels its view model's active operations immediately; Dispose is idempotent when the host later disposes it.")]
    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
            viewModel.Dispose();
        base.OnClosed(e);
    }

    [SuppressMessage("Usage", "VSTHRD100:Avoid async void methods", Justification = "Avalonia event handlers must return void; exceptions reach the dispatcher exactly as they would from a synchronous handler.")]
    private async void OnClosingSavePlacement(object? sender, WindowClosingEventArgs e)
    {
        if (e.Cancel || _placementStore == null || _placementSaved)
            return;

        if (_placementSavePending)
        {
            e.Cancel = true;
            return;
        }

        Task<bool> save = _placementStore.SetWindowPlacementAsync(CapturePlacement(), CancellationToken.None);

        if (save.IsCompleted)
        {
            await save.ConfigureAwait(true);
            _placementSaved = true;
            return;
        }

        // The process exits as soon as the main window closes, so stay open until the placement is written.
        e.Cancel = true;
        _placementSavePending = true;

        try
        {
            await save.ConfigureAwait(true);
        }
        finally
        {
            _placementSavePending = false;
            _placementSaved = true;
            Close();
        }
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (WindowState == WindowState.Normal)
            _normalSize = e.NewSize;

        // Narrow windows collapse the side navigation; the saved preference returns when the window widens.
        if (DataContext is MainWindowViewModel viewModel)
            viewModel.SetCompactLayout(e.NewSize.Width < CompactNavWidth);
    }

    private void OnPositionChanged(object? sender, PixelPointEventArgs e)
    {
        if (WindowState == WindowState.Normal)
            _normalPosition = e.Point;
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        bool canDrop = DataContext is MainWindowViewModel { AnalyzeFile.IsBusy: false } && GetDroppedFilePath(e) != null;
        e.DragEffects = canDrop ? DragDropEffects.Copy : DragDropEffects.None;
        dropOverlay.IsVisible = canDrop;
    }

    private void OnDragLeave(object? sender, DragEventArgs e) => dropOverlay.IsVisible = false;

    [SuppressMessage("Usage", "VSTHRD100:Avoid async void methods", Justification = "Avalonia event handlers must return void; exceptions reach the dispatcher exactly as they would from a synchronous handler.")]
    private async void OnDrop(object? sender, DragEventArgs e)
    {
        dropOverlay.IsVisible = false;

        if (DataContext is not MainWindowViewModel { AnalyzeFile.IsBusy: false } viewModel || GetDroppedFilePath(e) is not {} filePath)
            return;

        e.Handled = true;
        await viewModel.OpenFilePathAsync(filePath, CancellationToken.None).ConfigureAwait(true);
    }

    private static string? GetDroppedFilePath(DragEventArgs e) => e.DataTransfer.TryGetFiles()?.OfType<IStorageFile>().FirstOrDefault()?.TryGetLocalPath();

    private void ToggleFullScreen()
    {
        if (WindowState == WindowState.FullScreen)
        {
            WindowState = _windowStateBeforeFullScreen;
            return;
        }

        _windowStateBeforeFullScreen = WindowState;
        WindowState = WindowState.FullScreen;
    }
}