namespace Genbox.FastData.Generators;

/// <summary>Identifies helper functions required by generated expressions.</summary>
[Flags]
public enum GeneratorFunction
{
    /// <summary>No helper functions are required.</summary>
    None = 0,

    /// <summary>Read an unsigned 8-bit value.</summary>
    ReadU8 = 1 << 6,

    /// <summary>Read an unsigned 16-bit value.</summary>
    ReadU16 = 1 << 7,

    /// <summary>Read an unsigned 32-bit value.</summary>
    ReadU32 = 1 << 8,

    /// <summary>Read an unsigned 64-bit value.</summary>
    ReadU64 = 1 << 9
}