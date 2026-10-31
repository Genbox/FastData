using System.Linq.Expressions;
using System.Numerics;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Internal;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// inputKey > Min && inputKey < Max;
/// <summary>Rejects keys that fall strictly inside an unobserved range.</summary>
/// <typeparam name="T">The key type.</typeparam>
/// <param name="Min">The exclusive lower bound of the rejected range.</param>
/// <param name="Max">The exclusive upper bound of the rejected range.</param>
public sealed record ValueInRangeEarlyExit<T>(T Min, T Max) : IEarlyExit where T : INumber<T>, IMinMaxValue<T>
{
    /// <inheritdoc />
    public Expression GetExpression(ParameterExpression key)
    {
        ArgumentNullException.ThrowIfNull(key);

        if (NumericType<T>.IsInteger)
            return BuildUnsignedSubtraction(key, Type.GetTypeCode(typeof(T)));

        Expression min = Constant(Min, key.Type);
        Expression max = Constant(Max, key.Type);
        Expression lower = GreaterThan(key, min);
        Expression upper = LessThan(key, max);
        return AndAlso(lower, upper);
    }

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other)
    {
        if (other is not ValueInRangeEarlyExit<T> otherExit)
            return false;

        return Min >= otherExit.Min && Max <= otherExit.Max && (Min != otherExit.Min || Max != otherExit.Max);
    }

    /// <inheritdoc />
    public ulong KeyspaceSize
    {
        get
        {
            // Rejected keyspace is the size of the exclusive range.
            if (NumericType<T>.IsInteger)
            {
                // Convert into unsigned space for ordering; exclusive range subtracts one.
                ulong min = ulong.CreateTruncating(Min);
                ulong max = ulong.CreateTruncating(Max);
                return unchecked(max - min - 1);
            }

            // Floating point is a heuristic based on numeric difference.
            double floatMin = double.CreateChecked(Min);
            double floatMax = double.CreateChecked(Max);
            double diff = floatMax - floatMin;

            if (diff >= ulong.MaxValue)
                return ulong.MaxValue;

            return (ulong)diff;
        }
    }

    private Expression BuildUnsignedSubtraction(ParameterExpression key, TypeCode typeCode)
    {
        ulong minVal = ulong.CreateTruncating(Min);
        ulong maxVal = ulong.CreateTruncating(Max);
        ulong keyspaceSize = unchecked(maxVal - minVal - 1);

        if (keyspaceSize == 0)
            return Constant(false);

        (BinaryExpression diff, ConstantExpression range) = IntegralExpressionHelper.CreateUnsignedRange(key, typeCode, unchecked(minVal + 1), unchecked(keyspaceSize - 1));
        return LessThanOrEqual(diff, range);
    }
}