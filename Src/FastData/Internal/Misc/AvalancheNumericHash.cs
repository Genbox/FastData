using System.Linq.Expressions;
using Genbox.FastData.Generators.StringHash.Framework;
using JetBrains.Annotations;

namespace Genbox.FastData.Internal.Misc;

[NoReorder]
internal static class AvalancheNumericHash
{
    // Initialization order matters: metadata must exist before compiling its expression.
    internal static NumericHashInfo Info { get; } = new NumericHashInfo(CreateExpression(), "64-bit avalanche");
    private static readonly Func<ulong, ulong> _hash = Info.Expression.Compile();

    internal static NumericHashFunc<T> GetHashFunc<T>(bool hasZero)
    {
        NumericHashFunc<T> normalize = DefaultNumericHash.GetHashFunc<T>(hasZero);
        return value => _hash(normalize(value));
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