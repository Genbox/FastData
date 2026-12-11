using Avalonia;
using LiveChartsCore.SkiaSharpView.Avalonia;

namespace Genbox.FastData.Analyzer.UI.Presentation.Controls;

/// <summary>Serializes chart property callbacks with the compositor's native drawing.</summary>
internal sealed class SynchronizedCartesianChart : CartesianChart
{
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        // LiveCharts 2.1.0-dev-798 calls ApplyTheme directly from OnPropertyChanged,
        // outside the canvas lock used by its normal measurement and DrawFrame paths.
        // Theme measurement can otherwise release Skia paints while a frame uses them.
        if (Content is not MotionCanvas canvas)
        {
            base.OnPropertyChanged(change);
            return;
        }

#pragma warning disable MT1000 // This must be the same lock LiveCharts uses in DrawFrame.
        lock (canvas.CanvasCore.Sync)
            base.OnPropertyChanged(change);
#pragma warning restore MT1000
    }
}