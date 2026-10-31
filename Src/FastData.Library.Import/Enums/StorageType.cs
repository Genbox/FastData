namespace Genbox.FastData.Library.Import.Enums;

/// <summary>Identifies a value type supported by the importer.</summary>
public enum StorageType : byte
{
    /// <summary>No storage type was selected.</summary>
    None,

    /// <summary>8-bit signed integer.</summary>
    SByte,

    /// <summary>8-bit unsigned integer.</summary>
    Byte,

    /// <summary>16-bit signed integer.</summary>
    Int16,

    /// <summary>16-bit unsigned integer.</summary>
    UInt16,

    /// <summary>32-bit signed integer.</summary>
    Int32,

    /// <summary>32-bit unsigned integer.</summary>
    UInt32,

    /// <summary>64-bit signed integer.</summary>
    Int64,

    /// <summary>64-bit unsigned integer.</summary>
    UInt64,

    /// <summary>32-bit IEEE 754 floating point.</summary>
    Single,

    /// <summary>64-bit IEEE 754 floating point.</summary>
    Double,

    /// <summary>UTF-8 text.</summary>
    String,

    /// <summary>A single UTF-16 code unit. Supported for explicit conversion, not inferred by classification.</summary>
    Char
}