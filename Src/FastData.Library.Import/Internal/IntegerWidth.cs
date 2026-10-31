namespace Genbox.FastData.Library.Import.Internal;

/// <summary>Identifies the minimum primitive integer width required to represent a parsed value.</summary>
internal enum IntegerWidth : byte
{
    /// <summary>An 8-bit integer type is sufficient.</summary>
    Bits8,

    /// <summary>A 16-bit integer type is required.</summary>
    Bits16,

    /// <summary>A 32-bit integer type is required.</summary>
    Bits32,

    /// <summary>A 64-bit integer type is required.</summary>
    Bits64,

    /// <summary>No supported integer type can represent the value.</summary>
    OutOfRange
}