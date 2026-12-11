using Avalonia.Controls;
using Avalonia.Input;

namespace Genbox.FastData.Analyzer.UI.Features.Bits;

internal partial class BitsTab : UserControl
{
    private const int BitsPerByte = 8;
    private const int HeatmapColumns = 16;

    public BitsTab()
    {
        InitializeComponent();
    }

    private void OnBitMapKeyDown(object? sender, KeyEventArgs e)
    {
        // The map shows the most-significant bit first, so Right moves to a lower bit.
        int delta = e.Key switch
        {
            Key.Left => -1,
            Key.Right => 1,
            Key.Up => -BitsPerByte,
            Key.Down => BitsPerByte,
            _ => 0
        };

        if (delta == 0 || DataContext is not BitsTabViewModel viewModel)
            return;

        viewModel.MoveBitSelection(delta);
        e.Handled = true;
    }

    private void OnHeatmapKeyDown(object? sender, KeyEventArgs e)
    {
        int delta = e.Key switch
        {
            Key.Left => -1,
            Key.Right => 1,
            Key.Up => -HeatmapColumns,
            Key.Down => HeatmapColumns,
            _ => 0
        };

        if (delta == 0 || DataContext is not BitsTabViewModel viewModel)
            return;

        viewModel.MoveLowByteSelection(delta);
        e.Handled = true;
    }
}