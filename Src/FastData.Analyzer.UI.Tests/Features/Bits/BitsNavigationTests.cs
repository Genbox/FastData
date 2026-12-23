using System.Globalization;
using Genbox.FastData.Analyzer.UI.Features.Bits;
using Genbox.FastData.Library.Analysis;
using Genbox.FastData.Library.Analysis.Reports;

namespace Genbox.FastData.Analyzer.UI.Tests.Features.Bits;

public class BitsNavigationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SetBitOrder_EitherOrder_GroupsBitsByByteAndPreservesSelection(bool mostSignificantBitFirst)
    {
        BitsTabViewModel viewModel = CreateViewModel([10, 11, 14, 15]);

        string? originalSelection = viewModel.SelectedBit?.Title;
        viewModel.SetBitOrder(mostSignificantBitFirst);

        string[] expectedBytes = mostSignificantBitFirst ? ["byte 3", "byte 2", "byte 1", "byte 0"] : ["byte 0", "byte 1", "byte 2", "byte 3"];
        string[] expectedFirstBits = mostSignificantBitFirst ? ["31", "30", "29", "28", "27", "26", "25", "24"] : ["0", "1", "2", "3", "4", "5", "6", "7"];
        string[] expectedLastBits = mostSignificantBitFirst ? ["7", "6", "5", "4", "3", "2", "1", "0"] : ["24", "25", "26", "27", "28", "29", "30", "31"];
        Assert.Equal(expectedBytes, viewModel.BitBytes.Select(static group => group.Label), StringComparer.Ordinal);
        Assert.Equal(expectedFirstBits, viewModel.BitBytes[0].Bits.Select(static cell => cell.Status.Bit.ToString(CultureInfo.InvariantCulture)), StringComparer.Ordinal);
        Assert.Equal(expectedLastBits, viewModel.BitBytes[3].Bits.Select(static cell => cell.Status.Bit.ToString(CultureInfo.InvariantCulture)), StringComparer.Ordinal);
        Assert.Equal(originalSelection, viewModel.SelectedBit?.Title);
        BitCellViewModel selected = Assert.Single(viewModel.BitBytes.SelectMany(static group => group.Bits), static cell => cell.IsSelected);
        Assert.False(selected.Status.IsUnused);
        Assert.Equal($"Bit {selected.Status.Bit}", viewModel.SelectedBit!.Title);
        int legendTotal = new[] { viewModel.VariableCount, viewModel.AlwaysSetCount, viewModel.AlwaysClearCount, viewModel.UnusedCount }.Sum(static count => int.Parse(count, CultureInfo.InvariantCulture));
        Assert.Equal(32, legendTotal);
        Assert.EndsWith("/32", viewModel.NavBadge, StringComparison.Ordinal);
    }

    [Fact]
    public void MoveLowByteSelection_RowAndColumnOffsets_MovesFromBusiestBucketAndClamps()
    {
        BitsTabViewModel viewModel = CreateViewModel([10, 11, 14, 15, 10 + 256, 14 + 512]);
        LowByteBucketViewModel busiest = viewModel.LowByteHeatmapView.MaxBy(static bucket => bucket.Intensity)!;
        Assert.Same(busiest, viewModel.SelectedLowByteBucket);

        int start = viewModel.LowByteHeatmapView.ToList().IndexOf(busiest);
        viewModel.MoveLowByteSelection(16);
        Assert.Same(viewModel.LowByteHeatmapView[start + 16], viewModel.SelectedLowByteBucket);

        viewModel.MoveLowByteSelection(-1000);
        Assert.Same(viewModel.LowByteHeatmapView[0], viewModel.SelectedLowByteBucket);
    }

    [Theory]
    [InlineData(true, "Bit 30", "Bit 22", "Bit 31", "Bit 0")]
    [InlineData(false, "Bit 1", "Bit 9", "Bit 0", "Bit 31")]
    public void MoveBitSelection_EitherBitOrder_MovesInDisplayOrderAndClamps(bool mostSignificantBitFirst, string next, string acrossByte, string firstBit, string lastBit)
    {
        BitsTabViewModel viewModel = CreateViewModel([10, 11, 14, 15]);
        viewModel.SetBitOrder(mostSignificantBitFirst);
        BitCellViewModel first = viewModel.BitBytes[0].Bits[0];
        viewModel.SelectBitCommand.Execute(first);

        viewModel.MoveBitSelection(1);
        Assert.Equal(next, viewModel.SelectedBit!.Title);

        viewModel.MoveBitSelection(8);
        Assert.Equal(acrossByte, viewModel.SelectedBit.Title);

        viewModel.MoveBitSelection(-100);
        Assert.Equal(firstBit, viewModel.SelectedBit.Title);

        viewModel.MoveBitSelection(100);
        Assert.Equal(lastBit, viewModel.SelectedBit.Title);
        Assert.Single(viewModel.BitBytes.SelectMany(static group => group.Bits), static cell => cell.IsSelected);
    }

    private static BitsTabViewModel CreateViewModel(int[] values)
    {
        int[] sorted = values.Distinct().Order().ToArray();
        IntAnalysisReport<int> report = new IntAnalyzer<int>().AnalyzeSegment(sorted, 0, 0, sorted.Length, TestContext.Current.CancellationToken).Analysis;
        BitsTabViewModel viewModel = new BitsTabViewModel();
        viewModel.Apply(BitsProjector.CreateData(report, TestContext.Current.CancellationToken));
        return viewModel;
    }
}