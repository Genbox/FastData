using System.Runtime.InteropServices;
using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Library.Analysis.Metadata;

[StructLayout(LayoutKind.Auto)]
public readonly record struct AnalyzerTypeMetadata
{
    private AnalyzerTypeMetadata(StorageType storageType, AnalyzerValueCategory category, int primitiveWidthBytes)
    {
        StorageType = storageType;
        Category = category;
        PrimitiveWidthBytes = primitiveWidthBytes;
    }

    public StorageType StorageType { get; }
    public AnalyzerValueCategory Category { get; }
    public bool SupportsSegments => Category != AnalyzerValueCategory.String;
    public bool SupportsBits => Category == AnalyzerValueCategory.Integer;
    public int PrimitiveWidthBytes { get; }

    public static AnalyzerTypeMetadata Get(StorageType storageType) => storageType switch
    {
        StorageType.SByte => new AnalyzerTypeMetadata(storageType, AnalyzerValueCategory.Integer, sizeof(sbyte)),
        StorageType.Byte => new AnalyzerTypeMetadata(storageType, AnalyzerValueCategory.Integer, sizeof(byte)),
        StorageType.Int16 => new AnalyzerTypeMetadata(storageType, AnalyzerValueCategory.Integer, sizeof(short)),
        StorageType.UInt16 => new AnalyzerTypeMetadata(storageType, AnalyzerValueCategory.Integer, sizeof(ushort)),
        StorageType.Int32 => new AnalyzerTypeMetadata(storageType, AnalyzerValueCategory.Integer, sizeof(int)),
        StorageType.UInt32 => new AnalyzerTypeMetadata(storageType, AnalyzerValueCategory.Integer, sizeof(uint)),
        StorageType.Int64 => new AnalyzerTypeMetadata(storageType, AnalyzerValueCategory.Integer, sizeof(long)),
        StorageType.UInt64 => new AnalyzerTypeMetadata(storageType, AnalyzerValueCategory.Integer, sizeof(ulong)),
        StorageType.Single => new AnalyzerTypeMetadata(storageType, AnalyzerValueCategory.Float32, sizeof(float)),
        StorageType.Double => new AnalyzerTypeMetadata(storageType, AnalyzerValueCategory.Float64, sizeof(double)),
        StorageType.String => new AnalyzerTypeMetadata(storageType, AnalyzerValueCategory.String, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(storageType), storageType, "A concrete storage type is required.")
    };
}