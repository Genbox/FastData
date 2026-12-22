using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using static Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Library.Ir.Optimization;

/// <summary>Moves loop-invariant computations out of loops into temporaries that are assigned right before the loop.</summary>
/// <remarks>
/// A maximal sub-expression of a loop condition or body is hoisted when it is pure and total (so evaluating it when the loop runs zero times, or in a branch that is never taken, can neither trap nor be observed), reads no variable assigned anywhere in the loop, carries at least the sharing
/// weight of work, and reads a variable or calls a function (an expression of literals is folded by the reducer instead). An expression that contains a call is only hoisted when nothing in the loop has unknown effects, since such an effect could change what a pure call reads. Equal expressions share
/// one temporary. Inner loops are processed first, so what they hoist lands in the outer loop body and can move further out. This only moves total computations, so no trap, effect or order of effects changes.
/// </remarks>
internal sealed class IrLoopInvariants(IrOptimizationContext context, IrBlockSummaries blocks, int sharingWeight, Func<IrType, IrVariableExpression> temporary)
{
    internal IrBlock Run(IrBlock block) => Block(block);

    private IrBlock Block(IrBlock block)
    {
        List<IrStatement> result = new List<IrStatement>(block.Statements.Count);
        bool changed = false;

        foreach (IrStatement original in block.Statements)
        {
            IrStatement statement = original;

            switch (original)
            {
                case IrIfStatement branch:
                {
                    IrBlock ifTrue = Block(branch.IfTrue);
                    IrBlock? ifFalse = branch.IfFalse == null ? null : Block(branch.IfFalse);
                    if (!ReferenceEquals(ifTrue, branch.IfTrue) || !ReferenceEquals(ifFalse, branch.IfFalse))
                        statement = new IrIfStatement(branch.Condition, ifTrue, ifFalse);

                    break;
                }
                case IrLoopStatement loop:
                {
                    IrBlock body = Block(loop.Body);
                    IrLoopStatement current = ReferenceEquals(body, loop.Body) ? loop : new IrLoopStatement(loop.Condition, body);
                    statement = Hoist(current, result);
                    break;
                }
            }

            result.Add(statement);
            changed |= !ReferenceEquals(statement, original);
        }

        return changed ? new IrBlock(result.ToArray()) : block;
    }

    // Appends the hoisted assignments to output and returns the loop that reads them.
    private IrLoopStatement Hoist(IrLoopStatement loop, List<IrStatement> output)
    {
        IrBlockSummaries.Summary summary = blocks.Get(loop.Body);
        bool allowCalls = context.Reusable(loop.Condition) && !summary.HasUnknownEffects;
        if (blocks.MaxDiscardableWork(loop.Condition, allowCalls) < sharingWeight && summary.WorkBound(allowCalls) < sharingWeight)
            return loop;

        Dictionary<IrExpression, ExpressionUsage> usage = new Dictionary<IrExpression, ExpressionUsage>(ReferenceEqualityComparer.Instance);
        Dictionary<IrExpression, IrVariableExpression> hoisted = new Dictionary<IrExpression, IrVariableExpression>(IrExpressionComparer.Instance);
        List<IrStatement> before = new List<IrStatement>();

        IrExpression? Replace(IrExpression node)
        {
            if (node is IrLiteral or IrVariableExpression or IrDataExpression || blocks.MaxDiscardableWork(node, allowCalls) < sharingWeight)
                return node;

            if (!IsInvariant(node, summary.Writes, allowCalls, usage))
                return null;

            if (!hoisted.TryGetValue(node, out IrVariableExpression? value))
            {
                value = temporary(node.Type);
                before.Add(Assign(value.VariableId, node));
                hoisted.Add(node, value);
            }

            return value;
        }

        Dictionary<IrExpression, IrExpression> memo = new Dictionary<IrExpression, IrExpression>(ReferenceEqualityComparer.Instance);
        IrExpression condition = IrVariableUsage.Substitute(loop.Condition, Replace, memo);
        IrBlock body = IrVariableUsage.RewriteBlock(loop.Body,
            expression => IrVariableUsage.Substitute(expression, Replace, memo),
            skip: block => blocks.Get(block).WorkBound(allowCalls) < sharingWeight);

        if (before.Count == 0)
            return loop;

        output.AddRange(before);
        return new IrLoopStatement(condition, body);
    }

    private bool IsInvariant(IrExpression node, IReadOnlySet<int> assigned, bool allowCalls, Dictionary<IrExpression, ExpressionUsage> cache)
    {
        if (!context.Discardable(node))
            return false;

        ExpressionUsage usage = GetUsage(node, assigned, cache);
        if ((usage & ExpressionUsage.ReadsWrittenVariable) != ExpressionUsage.None)
            return false;

        if ((usage & ExpressionUsage.ContainsCall) != ExpressionUsage.None)
            return allowCalls;

        return (usage & ExpressionUsage.ReadsVariable) != ExpressionUsage.None;
    }

    // Compute all usage flags in one bottom-up pass for this loop, including shared operands.
    private static ExpressionUsage GetUsage(IrExpression root, IReadOnlySet<int> assigned, Dictionary<IrExpression, ExpressionUsage> cache)
    {
        if (cache.TryGetValue(root, out ExpressionUsage known))
            return known;

        Stack<(IrExpression Node, bool Expanded)> stack = new Stack<(IrExpression Node, bool Expanded)>();
        stack.Push((root, false));

        while (stack.Count > 0)
        {
            (IrExpression node, bool expanded) = stack.Pop();
            if (cache.ContainsKey(node))
                continue;

            if (node is IrVariableExpression variable)
            {
                cache[node] = assigned.Contains(variable.VariableId.Value) ? ExpressionUsage.ReadsVariable | ExpressionUsage.ReadsWrittenVariable : ExpressionUsage.ReadsVariable;
                continue;
            }

            if (!expanded)
            {
                stack.Push((node, true));

                foreach (IrExpression child in IrVariableUsage.Operands(node))
                {
                    if (!cache.ContainsKey(child))
                        stack.Push((child, false));
                }

                continue;
            }

            ExpressionUsage result = node is IrFunctionCallExpression ? ExpressionUsage.ContainsCall : ExpressionUsage.None;

            foreach (IrExpression child in IrVariableUsage.Operands(node))
                result |= cache[child];

            cache[node] = result;
        }

        return cache[root];
    }

    [Flags]
    private enum ExpressionUsage
    {
        None = 0,
        ReadsVariable = 1,
        ReadsWrittenVariable = 2,
        ContainsCall = 4
    }
}