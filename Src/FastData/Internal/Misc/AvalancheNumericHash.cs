using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Genbox.FastData.Generators.StringHash.Framework;
using JetBrains.Annotations;

namespace Genbox.FastData.Internal.Misc;

[NoReorder]
internal readonly struct AvalancheNumericHash : INumericHash
{
    internal static NumericHashInfo Info { get; } = new NumericHashInfo(CreateExpression(), "64-bit avalanche");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Hash(ulong value)
    {
        unchecked
        {
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
            return value ^ (value >> 31);
        }
    }

    private static Expression<Func<ulong, ulong>> CreateExpression()
    {
        ParameterExpression hash = Parameter(typeof(ulong), "hash");
        return Lambda<Func<ulong, ulong>>(Finalize(hash), hash);
    }

    internal static Expression Finalize(Expression hash)
    {
        ParameterExpression mixed = Variable(typeof(ulong), "mixed");
        return Block([mixed],
            Assign(mixed, hash),
            Assign(mixed, Multiply(ExclusiveOr(mixed, RightShift(mixed, Constant(30))), Constant(0xBF58476D1CE4E5B9UL))),
            Assign(mixed, Multiply(ExclusiveOr(mixed, RightShift(mixed, Constant(27))), Constant(0x94D049BB133111EBUL))),
            ExclusiveOr(mixed, RightShift(mixed, Constant(31))));
    }
}