using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using Genbox.FastData.Analyzer.UI.Presentation.Statistics;
using static Genbox.FastData.Analyzer.UI.Presentation.Charts.AnalyzerChartFactory;

namespace Genbox.FastData.Analyzer.UI.Features.Bits;

internal sealed partial class BitsTabViewModel : ObservableObject
{
    private BitCellViewModel[] _cells = [];
    private BitsTabData? _data;
    private AnalyzerChartPalette _palette = AnalyzerChartPalette.Light;
    private int _selectedCellIndex = -1;

    [ObservableProperty]
    public partial SelectedBitViewModel? SelectedBit { get; set; }

    [ObservableProperty]
    public partial LowByteBucketViewModel? SelectedLowByteBucket { get; set; }

    public bool MostSignificantBitFirst { get; private set; } = true;
    public string BitOrderDescription => MostSignificantBitFirst ? "most-significant bit first" : "least-significant bit first";
    public string BitDistributionSubtitle => $"Set-bit percentage, {BitOrderDescription}. Nibble and byte boundaries are marked.";
    public string DeltaBitDistributionSubtitle => $"Set-bit percentage in adjacent-value gaps, {BitOrderDescription}.";
    public IReadOnlyList<BitByteGroupViewModel> BitBytes { get; private set; } = [];
    public string VariableCount => CountBits(BitStatusKind.Variable);
    public string AlwaysSetCount => CountBits(BitStatusKind.AlwaysSet);
    public string AlwaysClearCount => CountBits(BitStatusKind.AlwaysClear);
    public string UnusedCount => CountBits(BitStatusKind.Unused);
    public string NavBadge => BitStatusView.Count == 0 ? string.Empty : $"{BitStatusView.Count(static bit => !bit.IsUnused).ToString(CultureInfo.InvariantCulture)}/{BitStatusView.Count.ToString(CultureInfo.InvariantCulture)}";

    public IReadOnlyList<string> HexNibbles { get; } = ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "A", "B", "C", "D", "E", "F"];
    public ChartViewModel BitDistributionChart { get; } = new ChartViewModel();
    public ChartViewModel BitEntropyChart { get; } = new ChartViewModel();
    public ChartViewModel DeltaBitDistributionChart { get; } = new ChartViewModel();
    public ChartViewModel PopcountChart { get; } = new ChartViewModel();
    public IReadOnlyList<SummaryStatGroupViewModel> BitStatGroupsView => _data?.StatGroups ?? [];
    public IReadOnlyList<BitStatusViewModel> BitStatusView => _data?.Status ?? [];
    public IReadOnlyList<LowByteBucketViewModel> LowByteHeatmapView => _data?.LowByteHeatmap ?? [];

    internal void Apply(BitsTabData data)
    {
        _data = data;
        SelectedLowByteBucket = data.LowByteHeatmap.Count == 0 ? null : data.LowByteHeatmap.MaxBy(static bucket => bucket.Intensity);
        NotifyDataChanged();
        ApplyCharts();
    }

    internal void SetBitOrder(bool mostSignificantBitFirst)
    {
        if (MostSignificantBitFirst == mostSignificantBitFirst)
            return;

        int? selectedBit = _selectedCellIndex < 0 ? null : _cells[_selectedCellIndex].Status.Bit;
        MostSignificantBitFirst = mostSignificantBitFirst;
        OnPropertyChanged(nameof(MostSignificantBitFirst));
        OnPropertyChanged(nameof(BitOrderDescription));
        OnPropertyChanged(nameof(BitDistributionSubtitle));
        OnPropertyChanged(nameof(DeltaBitDistributionSubtitle));
        NotifyDataChanged(selectedBit);
        ApplyCharts();
    }

    internal void SetChartPalette(AnalyzerChartPalette palette)
    {
        _palette = palette;
        ApplyCharts();
    }

    private void ApplyCharts()
    {
        BitsTabData? data = _data;
        if (data == null)
            return;

        IReadOnlyList<BitDistributionBucketViewModel> distribution = MostSignificantBitFirst ? data.Distribution.Reverse().ToArray() : data.Distribution;
        IReadOnlyList<BitDistributionBucketViewModel> deltaDistribution = MostSignificantBitFirst ? data.DeltaDistribution.Reverse().ToArray() : data.DeltaDistribution;
        BitDistributionChart.Update(CreateBitDistribution(distribution, _palette));
        BitEntropyChart.Update(CreateBitEntropy(distribution, _palette));
        DeltaBitDistributionChart.Update(CreateDeltaBitDistribution(deltaDistribution, _palette));
        PopcountChart.Update(CreatePopcount(data.PopcountDistribution, _palette));
    }

    internal void Clear()
    {
        _data = null;
        BitDistributionChart.Clear();
        BitEntropyChart.Clear();
        DeltaBitDistributionChart.Clear();
        PopcountChart.Clear();
        SelectedLowByteBucket = null;
        NotifyDataChanged();
    }

    private void NotifyDataChanged(int? selectedBit = null)
    {
        BitBytes = CreateBitBytes(_data?.Status ?? []);
        _cells = BitBytes.SelectMany(static group => group.Bits).ToArray();
        _selectedCellIndex = -1;
        SelectBit(Array.Find(_cells, cell => cell.Status.Bit == selectedBit) ?? Array.Find(_cells, static cell => !cell.Status.IsUnused) ?? _cells.FirstOrDefault());
        OnPropertyChanged(nameof(BitBytes));
        OnPropertyChanged(nameof(VariableCount));
        OnPropertyChanged(nameof(AlwaysSetCount));
        OnPropertyChanged(nameof(AlwaysClearCount));
        OnPropertyChanged(nameof(UnusedCount));
        OnPropertyChanged(nameof(NavBadge));
        OnPropertyChanged(nameof(BitStatGroupsView));
        OnPropertyChanged(nameof(BitStatusView));
        OnPropertyChanged(nameof(LowByteHeatmapView));
    }

    /// <summary>Moves the selected bit by <paramref name="delta" /> positions in the configured display order.</summary>
    internal void MoveBitSelection(int delta)
    {
        if (_cells.Length == 0)
            return;

        int current = _selectedCellIndex;
        SelectBit(_cells[Math.Clamp(current < 0 ? 0 : current + delta, 0, _cells.Length - 1)]);
    }

    /// <summary>Moves the selected least-significant-byte bucket by <paramref name="delta" /> positions in the 16×16 grid.</summary>
    internal void MoveLowByteSelection(int delta)
    {
        IReadOnlyList<LowByteBucketViewModel> buckets = LowByteHeatmapView;
        if (buckets.Count == 0)
            return;

        int current = SelectedLowByteBucket?.Index ?? -1;
        SelectedLowByteBucket = buckets[Math.Clamp(current < 0 ? 0 : current + delta, 0, buckets.Count - 1)];
    }

    private string CountBits(BitStatusKind kind) => BitStatusView.Count(bit => bit.Kind == kind).ToString(CultureInfo.InvariantCulture);

    private BitByteGroupViewModel[] CreateBitBytes(IReadOnlyList<BitStatusViewModel> statuses)
    {
        int byteCount = (statuses.Count + 7) / 8;
        BitByteGroupViewModel[] groups = new BitByteGroupViewModel[byteCount];

        for (int group = 0; group < byteCount; group++)
        {
            int byteIndex = MostSignificantBitFirst ? byteCount - 1 - group : group;
            int first = byteIndex * 8;
            int last = Math.Min(statuses.Count, first + 8) - 1;
            List<BitCellViewModel> bits = new List<BitCellViewModel>(8);

            for (int offset = 0; offset <= last - first; offset++)
            {
                int bit = MostSignificantBitFirst ? last - offset : first + offset;
                bits.Add(new BitCellViewModel(statuses[bit], SelectBitCommand));
            }

            groups[group] = new BitByteGroupViewModel($"byte {byteIndex.ToString(CultureInfo.InvariantCulture)}", bits);
        }

        return groups;
    }

    [RelayCommand]
    private void SelectBit(BitCellViewModel? cell)
    {
        if (_selectedCellIndex >= 0)
            _cells[_selectedCellIndex].IsSelected = false;

        _selectedCellIndex = Array.IndexOf(_cells, cell);
        if (cell != null)
            cell.IsSelected = true;

        if (cell == null)
        {
            SelectedBit = null;
            return;
        }

        BitDistributionBucketViewModel? distribution = _data?.Distribution.ElementAtOrDefault(cell.Status.Bit);
        SelectedBit = new SelectedBitViewModel($"Bit {cell.Status.Bit}",
            cell.Status.Status,
            distribution?.Percent ?? "0 %",
            distribution?.EntropyPercent ?? "0 %");
    }
}