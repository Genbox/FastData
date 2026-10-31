using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Metadata;

[StructLayout(LayoutKind.Auto)]
public readonly record struct AnalyzerTypeMetadata
{
    private AnalyzerTypeMetadata(TypeCode typeCode, AnalyzerValueCategory category, int primitiveWidthBytes)
    {
        TypeCode = typeCode;
        Category = category;
        PrimitiveWidthBytes = primitiveWidthBytes;
    }

    public TypeCode TypeCode { get; }
    public AnalyzerValueCategory Category { get; }
    public bool SupportsSegments => Category != AnalyzerValueCategory.String;
    public bool SupportsBits => Category == AnalyzerValueCategory.Integer;
    public int PrimitiveWidthBytes { get; }

    public static AnalyzerTypeMetadata Get(TypeCode typeCode) => typeCode switch
    {
        TypeCode.SByte => new AnalyzerTypeMetadata(typeCode, AnalyzerValueCategory.Integer, sizeof(sbyte)),
        TypeCode.Byte => new AnalyzerTypeMetadata(typeCode, AnalyzerValueCategory.Integer, sizeof(byte)),
        TypeCode.Int16 => new AnalyzerTypeMetadata(typeCode, AnalyzerValueCategory.Integer, sizeof(short)),
        TypeCode.UInt16 => new AnalyzerTypeMetadata(typeCode, AnalyzerValueCategory.Integer, sizeof(ushort)),
        TypeCode.Int32 => new AnalyzerTypeMetadata(typeCode, AnalyzerValueCategory.Integer, sizeof(int)),
        TypeCode.UInt32 => new AnalyzerTypeMetadata(typeCode, AnalyzerValueCategory.Integer, sizeof(uint)),
        TypeCode.Int64 => new AnalyzerTypeMetadata(typeCode, AnalyzerValueCategory.Integer, sizeof(long)),
        TypeCode.UInt64 => new AnalyzerTypeMetadata(typeCode, AnalyzerValueCategory.Integer, sizeof(ulong)),
        TypeCode.Single => new AnalyzerTypeMetadata(typeCode, AnalyzerValueCategory.Float32, sizeof(float)),
        TypeCode.Double => new AnalyzerTypeMetadata(typeCode, AnalyzerValueCategory.Float64, sizeof(double)),
        TypeCode.String => new AnalyzerTypeMetadata(typeCode, AnalyzerValueCategory.String, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(typeCode), typeCode, "A supported value type is required.")
    };
}