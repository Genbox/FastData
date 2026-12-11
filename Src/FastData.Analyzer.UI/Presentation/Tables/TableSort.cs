namespace Genbox.FastData.Analyzer.UI.Presentation.Tables;

/// <summary>
/// Sorts a table by at most one column. Clicking a column cycles its first direction, the reverse, and then the table's natural order.
/// Missing values (null keys) always sort last.
/// </summary>
internal sealed class TableSort<T>
{
    private readonly Action _changed;
    private readonly List<Column> _columns = new List<Column>();

    internal TableSort(Action changed)
    {
        _changed = changed;
    }

    private Column? ActiveColumn => _columns.Find(static column => column.Header.IsSorted);
    internal SortColumnViewModel? Active => ActiveColumn?.Header;

    internal SortColumnViewModel Add(string name, Func<T, IComparable?> key, SortDirection firstDirection = SortDirection.Ascending)
    {
        SortColumnViewModel column = new SortColumnViewModel(name, firstDirection, Toggle);
        _columns.Add(new Column(column, key));
        return column;
    }

    internal IReadOnlyList<T> Apply(IEnumerable<T> items)
    {
        if (ActiveColumn is not {} column)
            return items.ToArray();

        Func<T, IComparable?> key = column.Key;
        int sign = column.Header.Direction == SortDirection.Descending ? -1 : 1;

        // OrderBy is stable, so equal keys keep the natural order.
        return items.Order(Comparer<T>.Create((left, right) =>
        {
            IComparable? x = key(left);
            IComparable? y = key(right);

            if (x == null)
                return y == null ? 0 : 1;

            if (y == null)
                return -1;

            return sign * x.CompareTo(y);
        })).ToArray();
    }

    private void Toggle(SortColumnViewModel column)
    {
        SortDirection reverse = column.FirstDirection == SortDirection.Ascending ? SortDirection.Descending : SortDirection.Ascending;
        SortDirection next = SortDirection.None;

        if (column.Direction == SortDirection.None)
            next = column.FirstDirection;
        else if (column.Direction == column.FirstDirection)
            next = reverse;

        foreach (Column other in _columns)
            other.Header.Direction = SortDirection.None;

        column.Direction = next;
        _changed();
    }

    private sealed record Column(SortColumnViewModel Header, Func<T, IComparable?> Key);
}