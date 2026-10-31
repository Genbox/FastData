namespace Genbox.FastData.Library.Analysis.Analysis.Enums;

/// <summary>Identifies bit-level structures detected across integer values.</summary>
[Flags]
public enum BitStructureType
{
    /// <summary>No bit-level structure was detected.</summary>
    None = 0,

    /// <summary>Values exhibit common trailing-zero alignment.</summary>
    Alignment = 1,

    /// <summary>A significant proportion of bit positions remain fixed across values.</summary>
    FixedBits = 2,

    /// <summary>Low-order bits exhibit a recurring or low-entropy pattern.</summary>
    LowBitPattern = 4
}