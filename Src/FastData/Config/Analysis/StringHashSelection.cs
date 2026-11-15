namespace Genbox.FastData.Config.Analysis;

/// <summary>Selects how the best string-hash candidate is chosen.</summary>
public enum StringHashSelection : byte
{
    /// <summary>Times the candidates within the collision tolerance and picks the fastest. Falls back to fitness when benchmarking is disabled. The result can differ between runs.</summary>
    Benchmark = 0,

    /// <summary>
    /// Picks the candidate with the lowest estimated operation cost among those within the collision tolerance, counting collisions at the configured table capacity. Selection is deterministic for the same candidates in the same order; repeatable generation also requires a fixed nonzero genetic
    /// seed or a disabled genetic analyzer.
    /// </summary>
    CostModel = 1
}