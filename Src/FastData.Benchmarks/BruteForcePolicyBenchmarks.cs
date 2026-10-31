using System.Linq.Expressions;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Analysis.Analyzers;
using Genbox.FastData.Internal.Enums;
using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Benchmarks;

[MemoryDiagnoser]
public class BruteForcePolicyBenchmarks
{
    private StringHashFunc _evaluator = null!;
    private byte[][] _keys = null!;

    [Params(false, true)]
    public bool IgnoreCase { get; set; }

    [Params(8, 65)]
    public int Length { get; set; }

    [Params(0, 1, 2)]
    public int Segment { get; set; }

    [Params(0, 1, 2)]
    public int Operation { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        Mixer mixer = Operation switch
        {
            0 => Expression.Add,
            1 => static (h, r) => Expression.ExclusiveOr(Expression.Or(Expression.LeftShift(h, Expression.Constant(17)), Expression.RightShift(h, Expression.Constant(47))), r),
            _ => static (h, r) => Expression.ExclusiveOr(Expression.Add(Expression.Or(Expression.Constant(1UL), h), Expression.Multiply(h, h)), r)
        };
        Avalanche avalanche = Operation switch
        {
            0 => static h => h,
            1 => static h => Expression.Multiply(h, Expression.Constant(0xFF51AFD7ED558CCDUL)),
            _ => static h => Expression.ExclusiveOr(h, Expression.RightShift(h, Expression.Constant(23)))
        };
        _evaluator = BruteForceHashEvaluator.CreateFactory(mixer, avalanche, IgnoreCase)(new ArraySegment(0, Segment == 0 ? -1 : Length, Segment == 2 ? Alignment.Right : Alignment.Left)).Evaluate;
        Random random = new Random(42);
        _keys = new byte[256][];

        for (int i = 0; i < _keys.Length; i++)
        {
            _keys[i] = new byte[Length];
            random.NextBytes(_keys[i]);
        }
    }

    [Benchmark]
    public ulong Evaluate()
    {
        ulong result = 0;
        foreach (byte[] key in _keys)
            result ^= _evaluator(key, key.Length);
        return result;
    }
}