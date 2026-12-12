using System.Numerics;
using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Benchmarks;

[MemoryDiagnoser, GenericTypeArguments(typeof(int)), GenericTypeArguments(typeof(float)), GenericTypeArguments(typeof(double))]
public class NumericHashPreparationBenchmarks<TKey> where TKey : INumber<TKey>
{
    private TKey[] _keys = null!;

    [Params(false, true)]
    public bool Avalanche { get; set; }

    [Params(false, true)]
    public bool HasZero { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _keys = new TKey[4096];
        for (int i = 0; i < _keys.Length; i++)
            _keys[i] = TKey.CreateChecked(i - 2048);
    }

    [Benchmark]
    public ulong[] Compute() => Avalanche
        ? NumericHashing.Compute<TKey, AvalancheNumericHash>(_keys, HasZero, token: CancellationToken.None)
        : NumericHashing.Compute<TKey, DefaultNumericHash>(_keys, HasZero, token: CancellationToken.None);
}