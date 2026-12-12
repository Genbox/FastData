using Genbox.FastData.Internal;
using Genbox.FastData.Internal.Analysis.Analyzers;
using Genbox.FastData.Internal.Structures;

namespace Genbox.FastData.Benchmarks;

[MemoryDiagnoser]
public class BucketPolicyBenchmarks
{
    private BloomFilterStructure<int, int> _bloom = null!;
    private int[] _buckets = null!;
    private HashTableStructure<int, int> _chained = null!;
    private byte[][] _encoded = null!;
    private ulong[] _hashes = null!;
    private int[] _keys = null!;
    private HashTablePerfectStructure<int, int> _perfect = null!;
    private int[] _values = null!;

    [Params(64, 1024)]
    public int Count { get; set; }

    [Params(false, true)]
    public bool PowerOfTwo { get; set; }

    [Params(false, true)]
    public bool HasValues { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _keys = Enumerable.Range(0, Count).ToArray();
        _values = HasValues ? _keys : [];
        _hashes = _keys.Select(x => (ulong)x).ToArray();
        _encoded = _keys.Select(BitConverter.GetBytes).ToArray();
        int size = PowerOfTwo ? Count : Count + 1;
        _buckets = new int[size];
        HashData data = new HashData(_hashes, 1, size, PowerOfTwo, 0, true, 0, 0, (ulong)Count - 1);
        _chained = new HashTableStructure<int, int>(data, false);
        _perfect = new HashTablePerfectStructure<int, int>(data, false);
        _bloom = new BloomFilterStructure<int, int>(data);
    }

    [Benchmark]
    public object Chained() => _chained.Create(_keys, _values);

    [Benchmark]
    public object Perfect() => _perfect.Create(_keys, _values);

    [Benchmark]
    public object Bloom() => _bloom.Create(_keys, _values);

    [Benchmark]
    public int Score() => HashScoring.Count(_encoded, _buckets, new DelegateHashEvaluator(static (data, _) => BitConverter.ToUInt32(data)));

    [Benchmark]
    public object Layout() => HashData.FromHashCodes(_hashes, PowerOfTwo ? 1 : 1.01f, false, false, 0, token: CancellationToken.None);
}