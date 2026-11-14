namespace Genbox.FastData.Library.Ir.Optimization;

/// <summary>Facts supplied by the owner of a function's execution contract.</summary>
[Flags]
public enum IrFunctionEffects
{
    /// <summary>No assumptions about side effects, determinism, or completion.</summary>
    None = 0,
    /// <summary>Deterministic for unchanged arguments and memory, with no observable side effects. Reads must remain stable during expression evaluation.</summary>
    Pure = 1,
    /// <summary>Also terminates without throwing for every argument, so evaluation may be removed or reordered.</summary>
    Total = 2
}