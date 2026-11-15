using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Library.Import;

/// <summary>Maps CLR element types to their <see cref="StorageType" />.</summary>
public static class StorageTypes
{
    /// <summary>Gets the storage type of <typeparamref name="T" />.</summary>
    /// <exception cref="NotSupportedException"><typeparamref name="T" /> is not a supported storage type.</exception>
    public static StorageType Of<T>()
    {
        Type type = typeof(T);

        if (type == typeof(sbyte))
            return StorageType.SByte;

        if (type == typeof(byte))
            return StorageType.Byte;

        if (type == typeof(short))
            return StorageType.Int16;

        if (type == typeof(ushort))
            return StorageType.UInt16;

        if (type == typeof(int))
            return StorageType.Int32;

        if (type == typeof(uint))
            return StorageType.UInt32;

        if (type == typeof(long))
            return StorageType.Int64;

        if (type == typeof(ulong))
            return StorageType.UInt64;

        if (type == typeof(float))
            return StorageType.Single;

        if (type == typeof(double))
            return StorageType.Double;

        if (type == typeof(char))
            return StorageType.Char;

        if (type == typeof(string))
            return StorageType.String;

        throw new NotSupportedException($"{type.Name} is not a supported storage type.");
    }
}