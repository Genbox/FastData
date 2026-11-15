using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Optimization;

/// <summary>Removes assignments to locals whose value is never read, using backward liveness.</summary>
/// <remarks>
/// A store <c>v = e</c> is removed when v is a local, e can be discarded (pure and total), and v is not live afterwards. A variable is live when some path reads it before assigning it again. Return keeps only what its value reads, break continues with what is live after the loop, and continue
/// with what is live at the loop head. The live set at a loop head is solved by iteration, so values that flow around the back edge are kept. Parameters are never removed. An assignment of a variable to itself is a no-op and is removed.
/// </remarks>
internal sealed class IrDeadStores(IrOptimizationContext context, int parameterCount)
{
    private readonly Dictionary<IrExpression, int[]> _reads = new Dictionary<IrExpression, int[]>(ReferenceEqualityComparer.Instance);

    internal IrBlock Run(IrBlock block) => Process(block, new HashSet<int>(), null, null);

    private int[] Reads(IrExpression expression)
    {
        if (_reads.TryGetValue(expression, out int[]? known))
            return known;

        HashSet<int> set = new HashSet<int>();
        IrVariableUsage.Reads(expression, set);
        int[] result = new int[set.Count];
        set.CopyTo(result);
        _reads.Add(expression, result);
        return result;
    }

    private void AddReads(IrExpression expression, HashSet<int> live)
    {
        foreach (int variable in Reads(expression))
            live.Add(variable);
    }

    // Walks the block backwards. On entry, live holds what is live after the block; on return, what is live before it.
    private IrBlock Process(IrBlock block, HashSet<int> live, HashSet<int>? breakLive, HashSet<int>? continueLive)
    {
        int count = block.Statements.Count;
        IrStatement?[] result = new IrStatement?[count];
        bool changed = false;

        for (int i = count - 1; i >= 0; i--)
        {
            IrStatement original = block.Statements[i];
            IrStatement? statement = Statement(original, live, breakLive, continueLive);
            result[i] = statement;
            changed |= !ReferenceEquals(statement, original);
        }

        if (!changed)
            return block;

        List<IrStatement> kept = new List<IrStatement>(count);

        foreach (IrStatement? statement in result)
        {
            if (statement != null)
                kept.Add(statement);
        }

        return new IrBlock(kept.ToArray());
    }

    private IrStatement? Statement(IrStatement statement, HashSet<int> live, HashSet<int>? breakLive, HashSet<int>? continueLive)
    {
        switch (statement)
        {
            case IrAssignmentStatement assignment:
            {
                int id = assignment.VariableId.Value;
                if (assignment.Value is IrVariableExpression self && self.VariableId == assignment.VariableId)
                    return null;

                if (id >= parameterCount && !live.Contains(id) && context.Discardable(assignment.Value))
                    return null;

                live.Remove(id);
                AddReads(assignment.Value, live);
                return assignment;
            }
            case IrReturnStatement value:
                live.Clear();
                AddReads(value.Value, live);
                return value;
            case IrBreakStatement:
                Replace(live, breakLive);
                return statement;
            case IrContinueStatement:
                Replace(live, continueLive);
                return statement;
            case IrIfStatement branch:
            {
                HashSet<int> trueLive = new HashSet<int>(live);
                IrBlock ifTrue = Process(branch.IfTrue, trueLive, breakLive, continueLive);
                HashSet<int> falseLive = new HashSet<int>(live);
                IrBlock? ifFalse = branch.IfFalse == null ? null : Process(branch.IfFalse, falseLive, breakLive, continueLive);
                if (ifFalse is { Statements.Count: 0 })
                    ifFalse = null;

                // Nothing is left to run, and evaluating the condition cannot be observed.
                if (ifTrue.Statements.Count == 0 && ifFalse == null && context.Discardable(branch.Condition))
                    return null;

                live.UnionWith(trueLive);
                live.UnionWith(falseLive);
                AddReads(branch.Condition, live);
                return ReferenceEquals(ifTrue, branch.IfTrue) && ReferenceEquals(ifFalse, branch.IfFalse) ? branch : new IrIfStatement(branch.Condition, ifTrue, ifFalse);
            }
            case IrLoopStatement loop:
            {
                HashSet<int> exit = new HashSet<int>(live);
                HashSet<int> start = new HashSet<int>(exit);
                AddReads(loop.Condition, start);

                // The live set at the loop head only grows, so the iteration reaches a fixed point.
                HashSet<int> head = new HashSet<int>(start);

                while (true)
                {
                    HashSet<int> body = new HashSet<int>(head);
                    Process(loop.Body, body, exit, head);
                    HashSet<int> next = new HashSet<int>(start);
                    next.UnionWith(body);
                    if (next.Count == head.Count)
                        break;

                    head = next;
                }

                HashSet<int> inside = new HashSet<int>(head);
                IrBlock result = Process(loop.Body, inside, exit, head);
                Replace(live, head);
                return ReferenceEquals(result, loop.Body) ? loop : new IrLoopStatement(loop.Condition, result);
            }
            default:
                return statement;
        }
    }

    private static void Replace(HashSet<int> live, HashSet<int>? target)
    {
        HashSet<int> copy = target == null ? new HashSet<int>() : new HashSet<int>(target);
        live.Clear();
        live.UnionWith(copy);
    }
}