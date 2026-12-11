namespace Genbox.FastData.Generators.Extensions;

/// <summary>Provides extension methods for <see cref="TypeCode" /> values.</summary>
public static class TypeCodeExtensions
{
    /// <summary>Determines whether a type code represents an integral type.</summary>
    /// <param name="type">The type code to inspect.</param>
    /// <returns><see langword="true" /> if the type is an integral type; otherwise, <see langword="false" />.</returns>
    public static bool IsIntegral(this TypeCode type) => type switch
    {
        TypeCode.SByte or TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64 or TypeCode.UInt32 or TypeCode.UInt16 or TypeCode.UInt64 or TypeCode.Byte or TypeCode.Char => true,
        TypeCode.String or TypeCode.Single or TypeCode.Double => false,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };
}