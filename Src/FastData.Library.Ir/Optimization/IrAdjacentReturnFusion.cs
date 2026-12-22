using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

internal static class IrAdjacentReturnFusion
{
    internal static IrBlock Rewrite(IrBlock body)
    {
        IReadOnlyList<IrStatement> statements = body.Statements;
        List<IrStatement>? result = null;

        for (int i = 1; i < statements.Count; i++)
        {
            IrStatement previous = result == null ? statements[i - 1] : result[^1];
            IrStatement current = statements[i];

            if (previous is IrIfStatement { IfFalse: null, IfTrue.Statements: [IrReturnStatement { Value: IrI32Literal first }] } left && current is IrIfStatement { IfFalse: null, IfTrue.Statements: [IrReturnStatement { Value: IrI32Literal second }] } right && first.Value == second.Value)
            {
                // Adjacent terminal branches need a short-circuit OR to keep
                // the second guard behind the first guard's successful path.
                result ??= new List<IrStatement>(statements.Take(i));
                result[^1] = new IrIfStatement(OrElse(left.Condition, right.Condition), left.IfTrue);
            }
            else
                result?.Add(current);
        }

        return result == null ? body : new IrBlock(result.ToArray());
    }
}