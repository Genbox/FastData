using Genbox.FastData.Generators.EarlyExits;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Visiting;

namespace Genbox.FastData.Internal;

using static IrFactory;

/// <summary>Counts predicate operations; cached reads are locals and helper calls count once.</summary>
internal sealed class EarlyExitOperationCounter : IrWalker
{
    private int _count;

    internal static int Count(IrExpression condition)
    {
        EarlyExitOperationCounter counter = new EarlyExitOperationCounter();
        counter.Visit(condition);
        return counter._count;
    }

    public override void Visit(IrExpression expression)
    {
        if (expression is not (IrLiteral or IrVariableExpression or IrDataExpression))
            _count++;

        base.Visit(expression);
    }

    // Symbolic inputs suffice for counting; no executable program or helper bodies are needed.
    internal sealed class Context(Type keyType) : IEarlyExitIrContext
    {
        public IrExpression Key { get; } = Read(new IrVariableId(0, IrClrConverter.FromClrType(keyType)));
        public IrExpression Hash => Read(new IrVariableId(3, IrType.U64));
        public IrExpression Length() => Read(new IrVariableId(1, IrType.I32));
        public IrExpression UnitAt(int offset, bool ignoreCase) => Read(new IrVariableId(2, IrType.U32));
        public IrExpression EqualsAt(string fragment, int offset, bool ignoreCase) => Call(new IrFunctionId(0, IrType.Bool));
        public IrExpression IsAscii() => Call(new IrFunctionId(1, IrType.Bool));
    }
}