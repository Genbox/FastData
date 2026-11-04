using System.Numerics;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

/// <summary>Rejects NaN and keys outside the inclusive [Minimum, Maximum] range with two comparisons. Only meaningful for floating-point keys.</summary>
/// <typeparam name="T">The key type.</typeparam>
/// <param name="Minimum">The inclusive minimum accepted value.</param>
/// <param name="Maximum">The inclusive maximum accepted value.</param>
internal sealed record NaNOrOutOfRangeEarlyExit<T>(T Minimum, T Maximum) : IEarlyExit where T : INumber<T>, IMinMaxValue<T>
{
    public ulong KeyspaceSize => 0;
    public bool IsWorseThan(IEarlyExit other) => false;

    // Every comparison with NaN is false, so negating the accepted range also rejects NaN.
    public IrExpression GetCondition(IEarlyExitIrContext context) => Ir.Not(Ir.AndAlso(Ir.GreaterOrEqual(context.Key, EarlyExitIr.Constant(Minimum, context.Key.Type)), Ir.LessOrEqual(context.Key, EarlyExitIr.Constant(Maximum, context.Key.Type))));
}