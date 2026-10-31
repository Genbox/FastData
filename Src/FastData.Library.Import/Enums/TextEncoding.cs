namespace Genbox.FastData.Library.Import.Enums;

/// <summary>Identifies a supported Unicode encoding from its byte-order mark.</summary>
public enum TextEncoding
{
    /// <summary>UTF-8.</summary>
    Utf8,

    /// <summary>Little-endian UTF-16.</summary>
    Utf16LittleEndian,

    /// <summary>Big-endian UTF-16.</summary>
    Utf16BigEndian,

    /// <summary>Little-endian UTF-32.</summary>
    Utf32LittleEndian,

    /// <summary>Big-endian UTF-32.</summary>
    Utf32BigEndian
}