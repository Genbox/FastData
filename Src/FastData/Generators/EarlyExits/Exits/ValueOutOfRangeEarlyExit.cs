using System.Numerics;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

/// <summary>
/// Rejects keys outside the observed [Min, Max] range using a single unsigned subtraction check for integral types,
/// or an <c>OrElse</c> comparison for floating-point types.
/// </summary>
/// <remarks>
/// For integral types the expression is <c>(unsigned)(key - Min) &gt; (unsigned)(Max - Min)</c>.
/// For floating-point types the expression is <c>key &lt; Min || key &gt; Max</c>.
/// </remarks>
/// <typeparam name="T">The key type.</typeparam>
/// <param name="Min">The inclusive minimum accepted value.</param>
/// <param name="Max">The inclusive maximum accepted value.</param>
/// <param name="LessThanKeyspace">The number or estimate of values below <paramref name="Min" />.</param>
/// <param name="GreaterThanKeyspace">The number or estimate of values above <paramref name="Max" />.</param>
public sealed record ValueOutOfRangeEarlyExit<T>(T Min, T Max, ulong LessThanKeyspace, ulong GreaterThanKeyspace) : IEarlyExit where T : INumber<T>, IMinMaxValue<T>
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => EarlyExitIr.OutsideRange(context.Key, Min, Max);

    /// <inheritdoc />
    public ulong KeyspaceSize => LessThanKeyspace + GreaterThanKeyspace;

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => other is NaNOrOutOfRangeEarlyExit<T> guard && Min <= guard.Minimum && Max >= guard.Maximum;
}