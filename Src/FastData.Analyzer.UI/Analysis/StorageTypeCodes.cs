using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Analyzer.UI.Analysis;

/// <summary>Maps the importer's storage types to the type codes used by the analysis library.</summary>
internal static class StorageTypeCodes
{
    internal static TypeCode ToTypeCode(this StorageType storageType) => storageType switch
    {
        StorageType.SByte => TypeCode.SByte,
        StorageType.Byte => TypeCode.Byte,
        StorageType.Int16 => TypeCode.Int16,
        StorageType.UInt16 => TypeCode.UInt16,
        StorageType.Int32 => TypeCode.Int32,
        StorageType.UInt32 => TypeCode.UInt32,
        StorageType.Int64 => TypeCode.Int64,
        StorageType.UInt64 => TypeCode.UInt64,
        StorageType.Single => TypeCode.Single,
        StorageType.Double => TypeCode.Double,
        StorageType.String => TypeCode.String,
        _ => throw new ArgumentOutOfRangeException(nameof(storageType), storageType, "The analyzer does not support this storage type.")
    };
}