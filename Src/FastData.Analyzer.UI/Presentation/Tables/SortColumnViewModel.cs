using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Genbox.FastData.Analyzer.UI.Presentation.Tables;

/// <summary>A clickable table column header that shows its sort direction.</summary>
internal sealed partial class SortColumnViewModel : ObservableObject
{
    private readonly Action<SortColumnViewModel> _toggle;

    internal SortColumnViewModel(string name, SortDirection firstDirection, Action<SortColumnViewModel> toggle)
    {
        Name = name;
        FirstDirection = firstDirection;
        _toggle = toggle;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSorted), nameof(Glyph), nameof(AutomationName))]
    public partial SortDirection Direction { get; set; }

    public string Name { get; }
    internal SortDirection FirstDirection { get; }
    public bool IsSorted => Direction != SortDirection.None;

    public string Glyph => Direction switch
    {
        SortDirection.Ascending => "\u2191",
        SortDirection.Descending => "\u2193",
        _ => string.Empty
    };

    public string AutomationName => Direction switch
    {
        SortDirection.Ascending => $"{Name}, sorted ascending",
        SortDirection.Descending => $"{Name}, sorted descending",
        _ => $"Sort by {Name}"
    };

    [RelayCommand]
    private void Sort() => _toggle(this);
}