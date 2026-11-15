using System.Globalization;
using System.Text;
using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Library.Import.Benchmarks.Code;

internal static class BenchmarkData
{
    internal static string[] CreateValues(StorageType type, int count) => type switch
    {
        StorageType.SByte => IntegerBenchmarkData.CreateValues<sbyte>(count),
        StorageType.Byte => IntegerBenchmarkData.CreateValues<byte>(count),
        StorageType.Int16 => IntegerBenchmarkData.CreateValues<short>(count),
        StorageType.UInt16 => IntegerBenchmarkData.CreateValues<ushort>(count),
        StorageType.Int32 => IntegerBenchmarkData.CreateValues<int>(count),
        StorageType.UInt32 => IntegerBenchmarkData.CreateValues<uint>(count),
        StorageType.Int64 => IntegerBenchmarkData.CreateValues<long>(count),
        StorageType.UInt64 => IntegerBenchmarkData.CreateValues<ulong>(count),
        StorageType.Single => FloatingPointBenchmarkData.CreateValues<float>(count),
        StorageType.Double => FloatingPointBenchmarkData.CreateValues<double>(count),
        StorageType.String => CreateTextValues(count),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported benchmark type.")
    };

    internal static string CreateText(StorageType type, int count) => string.Join('\n', CreateValues(type, count)) + '\n';

    internal static byte[] CreateUtf8Text(StorageType type, int count) => Encoding.UTF8.GetBytes(CreateText(type, count));

    private static string[] CreateTextValues(int count)
    {
        string[] values = new string[count];
        for (int i = 0; i < count; i++)
            values[i] = "key-" + i.ToString(CultureInfo.InvariantCulture) + "-café-東京-😀";

        return values;
    }
}