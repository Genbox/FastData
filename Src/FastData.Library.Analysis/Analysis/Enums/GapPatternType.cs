namespace Genbox.FastData.Library.Analysis.Analysis.Enums;

/// <summary>Classifies the pattern formed by adjacent integer gaps.</summary>
public enum GapPatternType
{
    /// <summary>No gap pattern was determined.</summary>
    Unknown,

    /// <summary>All adjacent gaps have the same size.</summary>
    Constant,

    /// <summary>Gaps form multiple runs of constant sizes.</summary>
    PiecewiseConstant,

    /// <summary>Gap sizes repeat in a periodic cycle.</summary>
    Periodic,

    /// <summary>Gaps do not match a recognized regular pattern.</summary>
    Irregular
}