using System.Text;

namespace Genbox.FastData.SourceGenerator;

// Linked into the worker as well. Only BCL primitives cross the process boundary.
internal sealed class GenerationRequest
{
    public Array Keys { get; set; } = Array.Empty<int>();
    public Array? Values { get; set; }
    public string ClassName { get; set; } = "";
    public string? Namespace { get; set; }
    public int StructureType { get; set; }
    public int RequiredCapability { get; set; }
    public bool IgnoreCase { get; set; }
    public int AnalysisLevel { get; set; }
    public int ClassVisibility { get; set; }
    public int ClassType { get; set; }

    public void Write(Stream stream)
    {
        using BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8, true);
        writer.Write(1); // Protocol version; the worker is embedded with its matching client.
        WriteArray(writer, Keys);
        writer.Write(Values != null);
        if (Values != null)
            WriteArray(writer, Values);

        WriteString(writer, ClassName);
        writer.Write(Namespace != null);
        if (Namespace != null)
            WriteString(writer, Namespace);

        writer.Write(StructureType);
        writer.Write(RequiredCapability);
        writer.Write(IgnoreCase);
        writer.Write(AnalysisLevel);
        writer.Write(ClassVisibility);
        writer.Write(ClassType);
    }

    public static GenerationRequest Read(Stream stream)
    {
        using BinaryReader reader = new BinaryReader(stream, Encoding.UTF8, true);
        if (reader.ReadInt32() != 1)
            throw new InvalidOperationException("Unsupported FastData worker protocol.");

        return new GenerationRequest
        {
            Keys = ReadArray(reader),
            Values = reader.ReadBoolean() ? ReadArray(reader) : null,
            ClassName = ReadString(reader),
            Namespace = reader.ReadBoolean() ? ReadString(reader) : null,
            StructureType = reader.ReadInt32(),
            RequiredCapability = reader.ReadInt32(),
            IgnoreCase = reader.ReadBoolean(),
            AnalysisLevel = reader.ReadInt32(),
            ClassVisibility = reader.ReadInt32(),
            ClassType = reader.ReadInt32()
        };
    }

    // Write UTF-16 code units to preserve even unpaired surrogates in attribute constants.
    private static void WriteString(BinaryWriter writer, string value)
    {
        writer.Write(value.Length);
        foreach (char character in value)
            writer.Write((ushort)character);
    }

    private static string ReadString(BinaryReader reader)
    {
        char[] characters = new char[reader.ReadInt32()];
        for (int i = 0; i < characters.Length; i++)
            characters[i] = (char)reader.ReadUInt16();

        return new string(characters);
    }

    private static void WriteArray(BinaryWriter writer, Array values)
    {
        TypeCode code = Type.GetTypeCode(values.GetType().GetElementType());
        writer.Write((byte)code);
        writer.Write(values.Length);

        foreach (object value in values)
        {
            switch (code)
            {
                case TypeCode.Boolean:
                    writer.Write((bool)value);
                    break;
                case TypeCode.Char:
                    writer.Write((ushort)(char)value);
                    break;
                case TypeCode.SByte:
                    writer.Write((sbyte)value);
                    break;
                case TypeCode.Byte:
                    writer.Write((byte)value);
                    break;
                case TypeCode.Int16:
                    writer.Write((short)value);
                    break;
                case TypeCode.UInt16:
                    writer.Write((ushort)value);
                    break;
                case TypeCode.Int32:
                    writer.Write((int)value);
                    break;
                case TypeCode.UInt32:
                    writer.Write((uint)value);
                    break;
                case TypeCode.Int64:
                    writer.Write((long)value);
                    break;
                case TypeCode.UInt64:
                    writer.Write((ulong)value);
                    break;
                case TypeCode.Single:
                    writer.Write((float)value);
                    break;
                case TypeCode.Double:
                    writer.Write((double)value);
                    break;
                case TypeCode.String:
                    WriteString(writer, (string)value);
                    break;
                default:
                    throw new InvalidOperationException("Unsupported worker array type: " + code);
            }
        }
    }

    private static Array ReadArray(BinaryReader reader)
    {
        TypeCode code = (TypeCode)reader.ReadByte();
        Type type = code switch
        {
            TypeCode.Boolean => typeof(bool), TypeCode.Char => typeof(char),
            TypeCode.SByte => typeof(sbyte), TypeCode.Byte => typeof(byte),
            TypeCode.Int16 => typeof(short), TypeCode.UInt16 => typeof(ushort),
            TypeCode.Int32 => typeof(int), TypeCode.UInt32 => typeof(uint),
            TypeCode.Int64 => typeof(long), TypeCode.UInt64 => typeof(ulong),
            TypeCode.Single => typeof(float), TypeCode.Double => typeof(double),
            TypeCode.String => typeof(string),
            _ => throw new InvalidOperationException("Unsupported worker array type: " + code)
        };

        Array values = Array.CreateInstance(type, reader.ReadInt32());

        for (int i = 0; i < values.Length; i++)
        {
            object value = code switch
            {
                TypeCode.Boolean => reader.ReadBoolean(), TypeCode.Char => (char)reader.ReadUInt16(),
                TypeCode.SByte => reader.ReadSByte(), TypeCode.Byte => reader.ReadByte(),
                TypeCode.Int16 => reader.ReadInt16(), TypeCode.UInt16 => reader.ReadUInt16(),
                TypeCode.Int32 => reader.ReadInt32(), TypeCode.UInt32 => reader.ReadUInt32(),
                TypeCode.Int64 => reader.ReadInt64(), TypeCode.UInt64 => reader.ReadUInt64(),
                TypeCode.Single => reader.ReadSingle(), TypeCode.Double => reader.ReadDouble(),
                TypeCode.String => ReadString(reader),
                _ => throw new InvalidOperationException("Unsupported worker array type: " + code)
            };

            values.SetValue(value, i);
        }

        return values;
    }
}