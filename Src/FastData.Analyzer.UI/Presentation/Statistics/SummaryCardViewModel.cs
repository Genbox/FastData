namespace Genbox.FastData.Analyzer.UI.Presentation.Statistics;

/// <summary>A summary highlight card: a headline value with optional detail, share bar, and range markers.</summary>
/// <remarks>Tooltips are set only when the visible text is shortened, so hovering reveals the full value.</remarks>
internal sealed record SummaryCardViewModel(string Name, string Value, string? Detail = null, string? ValueToolTip = null)
{
    public string? DetailToolTip { get; init; }
    public string? RangeStartToolTip { get; init; }
    public string? RangeEndToolTip { get; init; }

    /// <summary>Fraction of the whole, 0–1, shown as a bar under the value.</summary>
    public double? Share { get; init; }

    /// <summary>Shows the share bar in the attention colour instead of the accent colour.</summary>
    public bool IsAttentionShare { get; init; }

    /// <summary>Position, 0–1 within the range, of the filled marker.</summary>
    public double? PrimaryMarker { get; init; }

    /// <summary>Position, 0–1 within the range, of the hollow marker.</summary>
    public double? SecondaryMarker { get; init; }

    /// <summary>Legend text for the filled marker.</summary>
    public string? PrimaryLabel { get; init; }

    /// <summary>Legend text for the hollow marker.</summary>
    public string? SecondaryLabel { get; init; }

    public string? RangeStart { get; init; }
    public string? RangeEnd { get; init; }

    public bool HasDetail => !string.IsNullOrWhiteSpace(Detail);

    public bool HasShare => Share.HasValue;
    public double ShareValue => Share ?? 0.0d;
    public bool HasMarkers => PrimaryMarker.HasValue;
    public bool HasSecondaryMarker => SecondaryMarker.HasValue;
    public string MarkerToolTip => HasSecondaryMarker ? $"{PrimaryLabel} and {SecondaryLabel} within the range" : $"{PrimaryLabel} within the range";
}