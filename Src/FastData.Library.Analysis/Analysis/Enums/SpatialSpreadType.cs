namespace Genbox.FastData.Library.Analysis.Analysis.Enums;

/// <summary>Classifies how values are distributed across their normalized range.</summary>
public enum SpatialSpreadType
{
    /// <summary>No spatial spread was determined.</summary>
    Unknown,

    /// <summary>Values are distributed approximately uniformly across the range.</summary>
    UniformSpread,

    /// <summary>Values are concentrated in distinct parts of the range.</summary>
    Clustered,

    /// <summary>Values exhibit a mixture of uniform and clustered spread.</summary>
    Mixed
}