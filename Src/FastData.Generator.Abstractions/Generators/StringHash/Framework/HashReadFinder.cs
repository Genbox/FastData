using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Visiting;

namespace Genbox.FastData.Generators.StringHash.Framework;

internal sealed class HashReadFinder : IrWalker
{
    private GeneratorFunction _functions;

    internal static GeneratorFunction Find(HashProgram program)
    {
        HashReadFinder finder = new HashReadFinder();
        finder.Visit(program.Function);
        return finder._functions;
    }

    public override void VisitCall(IrFunctionCallExpression expression)
    {
        _functions |= HashRead.FromId(expression.FunctionId).Function;
        base.VisitCall(expression);
    }

    public override void VisitIndex(IrIndexExpression expression)
    {
        if (expression.Collection is IrVariableExpression { VariableId.Value: 0 })
            _functions |= GeneratorFunction.ReadU8;
        base.VisitIndex(expression);
    }
}