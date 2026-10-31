namespace Genbox.FastData.Generators.Extensions;

/// <summary>Provides extension methods for <see cref="TypeCode" /> values.</summary>
public static class TypeCodeExtensions
{
    /// <summary>Determines whether a type code represents a numeric type.</summary>
    /// <param name="type">The type code to inspect.</param>
    /// <returns><see langword="true" /> if the type is a numeric type; otherwise, <see langword="false" />.</returns>
    public static bool IsNumeric(this TypeCode type) => type switch
    {
        TypeCode.SByte or TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64 or TypeCode.Single or TypeCode.Double or TypeCode.UInt32 or TypeCode.UInt16 or TypeCode.UInt64 or TypeCode.Byte or TypeCode.Char => true,
        TypeCode.String => false,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    /// <summary>Gets the storage width of a supported primitive type.</summary>
    /// <param name="type">The type code to inspect.</param>
    /// <returns>The width in bits.</returns>
    public static byte GetBitWidth(this TypeCode type) => type switch
    {
        TypeCode.SByte or TypeCode.Byte => 8,
        TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Char => 16,
        TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Single => 32,
        TypeCode.Int64 or TypeCode.UInt64 or TypeCode.Double => 64,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    /// <summary>Determines whether a type code represents an integral type.</summary>
    /// <param name="type">The type code to inspect.</param>
    /// <returns><see langword="true" /> if the type is an integral type; otherwise, <see langword="false" />.</returns>
    public static bool IsIntegral(this TypeCode type) => type switch
    {
        TypeCode.SByte or TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64 or TypeCode.UInt32 or TypeCode.UInt16 or TypeCode.UInt64 or TypeCode.Byte or TypeCode.Char => true,
        TypeCode.String or TypeCode.Single or TypeCode.Double => false,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    /// <summary>Determines whether a type code represents a floating-point type.</summary>
    /// <param name="type">The type code to inspect.</param>
    /// <returns><see langword="true" /> for a floating-point type; otherwise, <see langword="false" />.</returns>
    public static bool IsFloatingPoint(this TypeCode type) => type switch
    {
        TypeCode.Single or TypeCode.Double => true,
        TypeCode.String or TypeCode.SByte or TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64 or TypeCode.UInt32 or TypeCode.UInt16 or TypeCode.UInt64 or TypeCode.Byte or TypeCode.Char => false,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    /// <summary>Determines whether a type code uses identity hashing.</summary>
    /// <param name="type">The type code to inspect.</param>
    /// <returns><see langword="true" /> if the type uses identity hashing; otherwise, <see langword="false" />.</returns>
    public static bool UsesIdentityHash(this TypeCode type) => type switch
    {
        TypeCode.Char or TypeCode.SByte or TypeCode.Byte or TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64 or TypeCode.UInt64 => true,
        TypeCode.String or TypeCode.Single or TypeCode.Double => false,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    /// <summary>Determines whether a supported primitive type is unsigned.</summary>
    /// <param name="typeCode">The type code to inspect.</param>
    /// <returns><see langword="true" /> for an unsigned type; otherwise, <see langword="false" />.</returns>
    public static bool IsUnsigned(this TypeCode typeCode) => typeCode switch
    {
        TypeCode.Char => true,
        TypeCode.SByte => false,
        TypeCode.Byte => true,
        TypeCode.Int16 => false,
        TypeCode.UInt16 => true,
        TypeCode.Int32 => false,
        TypeCode.UInt32 => true,
        TypeCode.Int64 => false,
        TypeCode.UInt64 => true,
        TypeCode.Single => false,
        TypeCode.Double => false,
        _ => throw new InvalidOperationException($"Unsupported type: {typeCode}")
    };
}