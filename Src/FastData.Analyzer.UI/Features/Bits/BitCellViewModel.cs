using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Genbox.FastData.Analyzer.UI.Features.Bits;

/// <summary>One selectable bit in the byte-grouped bit map.</summary>
internal sealed partial class BitCellViewModel : ObservableObject
{
    internal BitCellViewModel(BitStatusViewModel status, IRelayCommand<BitCellViewModel> selectCommand)
    {
        Status = status;
        SelectCommand = selectCommand;
    }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public BitStatusViewModel Status { get; }
    public IRelayCommand<BitCellViewModel> SelectCommand { get; }
}