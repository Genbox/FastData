namespace Genbox.FastData.Library.Analysis.Analysis.Enums;

/// <summary>Classifies how integer values form contiguous ranges.</summary>
public enum RangeStructureType
{
    /// <summary>No range structure was determined.</summary>
    Unknown,

    /// <summary>Most values belong to substantial contiguous ranges.</summary>
    DenseRanges,

    /// <summary>Values rarely form contiguous ranges and occupy a small part of the overall range.</summary>
    Sparse,

    /// <summary>Values exhibit a mixture of dense and sparse range structure.</summary>
    Mixed
}