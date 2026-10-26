using System.Linq.Expressions;
using Genbox.FastData.Generators.StringHash.Framework;

namespace Genbox.FastData.Internal.Misc;

internal static class AvalancheNumericHash
{
    internal static NumericHashInfo Info { get; } = new NumericHashInfo(CreateExpression(), "64-bit avalanche");
    private static readonly Func<ulong, ulong> _hash = Info.Expression.Compile();

    internal static NumericHashFunc<T> GetHashFunc<T>(bool hasZero)
    {
        NumericHashFunc<T> normalize = DefaultNumericHash.GetHashFunc<T>(hasZero);
        return value => _hash(normalize(value));
    }

    private static Expression<Func<ulong, ulong>> CreateExpression()
    {
        ParameterExpression hash = Expression.Parameter(typeof(ulong), "hash");
        return Expression.Lambda<Func<ulong, ulong>>(Finalize(hash), hash);
    }

    internal static Expression Finalize(Expression hash)
    {
        ParameterExpression mixed = Expression.Variable(typeof(ulong), "mixed");
        return Expression.Block([mixed],
            Expression.Assign(mixed, hash),
            Expression.Assign(mixed, Expression.Multiply(Expression.ExclusiveOr(mixed, Expression.RightShift(mixed, Expression.Constant(30))), Expression.Constant(0xBF58476D1CE4E5B9UL))),
            Expression.Assign(mixed, Expression.Multiply(Expression.ExclusiveOr(mixed, Expression.RightShift(mixed, Expression.Constant(27))), Expression.Constant(0x94D049BB133111EBUL))),
            Expression.ExclusiveOr(mixed, Expression.RightShift(mixed, Expression.Constant(31))));
    }
}