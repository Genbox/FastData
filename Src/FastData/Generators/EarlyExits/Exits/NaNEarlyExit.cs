using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

/// <summary>Rejects NaN. Structures whose lookup could report a hit for a NaN key declare it as a mandatory exit.</summary>
internal sealed record NaNEarlyExit : IEarlyExit
{
    public ulong KeyspaceSize => 0;
    public bool IsWorseThan(IEarlyExit other) => false;
    public IrExpression GetCondition(IEarlyExitIrContext context) => Ir.NotEqual(context.Key, context.Key);
}