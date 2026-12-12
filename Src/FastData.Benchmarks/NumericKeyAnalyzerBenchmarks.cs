using System.Numerics;
using Genbox.FastData.Internal.Analysis;

namespace Genbox.FastData.Benchmarks;

[MemoryDiagnoser, GenericTypeArguments(typeof(int)), GenericTypeArguments(typeof(uint)), GenericTypeArguments(typeof(long)), GenericTypeArguments(typeof(ulong)), GenericTypeArguments(typeof(float)), GenericTypeArguments(typeof(double))]
public class NumericKeyAnalyzerBenchmarks<TKey> where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
{
    private TKey[] _keys = null!;

    [GlobalSetup]
    public void Setup()
    {
        _keys = new TKey[8192];
        int minimum = TKey.MinValue < TKey.Zero ? -8192 : 0;
        for (int i = 0; i < _keys.Length; i++)
            _keys[i] = TKey.CreateChecked(minimum + (i * 2));
    }

    [Benchmark]
    public object GetNumericProperties() => KeyAnalyzer.GetNumericProperties<TKey>(_keys, token: CancellationToken.None);
}