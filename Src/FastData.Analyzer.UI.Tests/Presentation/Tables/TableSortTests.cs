using Genbox.FastData.Analyzer.UI.Presentation.Tables;

namespace Genbox.FastData.Analyzer.UI.Tests.Presentation.Tables;

public class TableSortTests
{
    [Fact]
    public void SortCommand_CyclesFirstDirectionReverseAndNaturalOrderWithMissingKeysLast()
    {
        TableSort<int?> sort = new TableSort<int?>(static () => { });
        SortColumnViewModel value = sort.Add("Value", static item => item);
        SortColumnViewModel other = sort.Add("Other", static item => item, SortDirection.Descending);
        int?[] items = [3, null, 1, 2];
        Assert.Equal(items, sort.Apply(items));

        value.SortCommand.Execute(null);
        Assert.Equal([1, 2, 3, null], sort.Apply(items));
        Assert.Equal("↑", value.Glyph);

        value.SortCommand.Execute(null);
        Assert.Equal([3, 2, 1, null], sort.Apply(items));
        Assert.Equal("Value, sorted descending", value.AutomationName);

        other.SortCommand.Execute(null);
        Assert.Equal(SortDirection.None, value.Direction);
        Assert.Equal(SortDirection.Descending, other.Direction);

        other.SortCommand.Execute(null);
        other.SortCommand.Execute(null);
        Assert.Null(sort.Active);
        Assert.Equal(items, sort.Apply(items));
    }
}