namespace Genbox.FastData.Library.Analysis.Analysis.Enums;

/// <summary>Identifies a model used to describe analyzed values.</summary>
public enum ModelType
{
    /// <summary>Values follow a linear progression.</summary>
    Linear,
    /// <summary>Values follow multiple linear progressions.</summary>
    PiecewiseLinear,
    /// <summary>Values follow an exponential progression.</summary>
    Exponential,
    /// <summary>Values follow a power-law progression.</summary>
    PowerLaw,
    /// <summary>Values resemble a uniform random distribution.</summary>
    UniformRandom,
    /// <summary>Values exhibit recurring bit-level structure.</summary>
    BitPattern,
    /// <summary>Values cluster into dense contiguous ranges.</summary>
    DenseRanges,
    /// <summary>Adjacent gaps follow a periodic cycle.</summary>
    PeriodicGaps,
    /// <summary>No recognized model describes the values with a sufficient recognition score.</summary>
    Other
}