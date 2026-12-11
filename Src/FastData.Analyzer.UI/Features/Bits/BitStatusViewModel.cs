namespace Genbox.FastData.Analyzer.UI.Features.Bits;

internal sealed record BitStatusViewModel(int Bit, BitStatusKind Kind)
{
    public string Status => Kind switch
    {
        BitStatusKind.Variable => "Variable",
        BitStatusKind.AlwaysSet => "Always set",
        BitStatusKind.AlwaysClear => "Always clear",
        _ => "Unused"
    };

    public string Detail => $"Bit {Bit}: {Status}.";
    public bool IsVariable => Kind == BitStatusKind.Variable;
    public bool IsAlwaysSet => Kind == BitStatusKind.AlwaysSet;
    public bool IsAlwaysClear => Kind == BitStatusKind.AlwaysClear;
    public bool IsUnused => Kind == BitStatusKind.Unused;
}