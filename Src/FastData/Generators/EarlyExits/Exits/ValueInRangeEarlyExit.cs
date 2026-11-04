using System.Numerics;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Internal;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// inputKey > Min && inputKey < Max;
/// <summary>Rejects keys that fall strictly inside an unobserved range.</summary>
/// <typeparam name="T">The key type.</typeparam>
/// <param name="Min">The exclusive lower bound of the rejected range.</param>
/// <param name="Max">The exclusive upper bound of the rejected range.</param>
public sealed record ValueInRangeEarlyExit<T>(T Min, T Max) : IEarlyExit where T : INumber<T>, IMinMaxValue<T>
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => EarlyExitIr.InsideRange(context.Key, Min, Max);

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
}