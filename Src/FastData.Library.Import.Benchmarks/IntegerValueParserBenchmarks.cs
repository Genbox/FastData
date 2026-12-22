using System.Buffers;
using System.Numerics;
using Genbox.FastData.Library.Import.Benchmarks.Code;

namespace Genbox.FastData.Library.Import.Benchmarks;

/// <summary>Converts mixed-width integer tokens including explicit signs and leading zeroes.</summary>
[MemoryDiagnoser]
public class IntegerValueParserBenchmarks
{
    private const int ValueCount = 1024;
    private ReadOnlySequence<byte>[] _byte = null!;
    private ReadOnlySequence<byte>[] _int16 = null!;
    private ReadOnlySequence<byte>[] _int32 = null!;
    private ReadOnlySequence<byte>[] _int64 = null!;
    private ReadOnlySequence<byte>[] _sbyte = null!;
    private ReadOnlySequence<byte>[] _uint16 = null!;
    private ReadOnlySequence<byte>[] _uint32 = null!;
    private ReadOnlySequence<byte>[] _uint64 = null!;

    [Params(false, true)]
    public bool Segmented { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _sbyte = CreateLines<sbyte>();
        _byte = CreateLines<byte>();
        _int16 = CreateLines<short>();
        _uint16 = CreateLines<ushort>();
        _int32 = CreateLines<int>();
        _uint32 = CreateLines<uint>();
        _int64 = CreateLines<long>();
        _uint64 = CreateLines<ulong>();
    }

    [Benchmark(OperationsPerInvoke = ValueCount)]
    public sbyte SByte() => Sum<sbyte>(_sbyte);

    [Benchmark(OperationsPerInvoke = ValueCount)]
    public byte Byte() => Sum<byte>(_byte);

    [Benchmark(OperationsPerInvoke = ValueCount)]
    public short Int16() => Sum<short>(_int16);

    [Benchmark(OperationsPerInvoke = ValueCount)]
    public ushort UInt16() => Sum<ushort>(_uint16);

    [Benchmark(OperationsPerInvoke = ValueCount)]
    public int Int32() => Sum<int>(_int32);

    [Benchmark(OperationsPerInvoke = ValueCount)]
    public uint UInt32() => Sum<uint>(_uint32);

    [Benchmark(OperationsPerInvoke = ValueCount)]
    public long Int64() => Sum<long>(_int64);

    [Benchmark(OperationsPerInvoke = ValueCount)]
    public ulong UInt64() => Sum<ulong>(_uint64);

    private ReadOnlySequence<byte>[] CreateLines<T>() where T : IBinaryInteger<T>, IMinMaxValue<T> => BenchmarkSequences.Create(IntegerBenchmarkData.CreateValues<T>(ValueCount), Segmented);

    private static T Sum<T>(ReadOnlySequence<byte>[] lines) where T : IBinaryInteger<T>
    {
        T sum = T.Zero;
        for (int i = 0; i < lines.Length; i++)
            sum = unchecked(sum + ValueParser.Parse<T>(lines[i], i + 1));

        return sum;
    }
}