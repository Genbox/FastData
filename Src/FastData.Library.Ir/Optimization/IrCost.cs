using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Optimization;

/// <summary>The single cost model of the optimizer. Every measure is cached per node reference and computed iteratively, so long chains never recurse deeply.</summary>
internal sealed class IrCost
{
    /// <summary>The weight of a call and the saturation point of <see cref="Work" />.</summary>
    internal const int Saturation = int.MaxValue / 2;

    private readonly Dictionary<IrExpression, int> _depth = new Dictionary<IrExpression, int>(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<IrExpression, int> _size = new Dictionary<IrExpression, int>(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<IrExpression, int> _work = new Dictionary<IrExpression, int>(ReferenceEqualityComparer.Instance);

    /// <summary>The number of nodes in the expression tree.</summary>
    internal int Size(IrExpression expression) => Compute(expression, _size, false, static (_, sum) => Add(1, sum));

    /// <summary>The nesting depth of logical operators. Anything below a non-logical node does not count.</summary>
    internal int LogicalDepth(IrExpression expression) => Compute(expression, _depth, true, static (node, max) => node is IrLogicalExpression ? 1 + max : 0);

    /// <summary>The sharing weight: literals, variables, data and conversions are free, calls weigh <see cref="Saturation" />, everything else weighs one.</summary>
    internal int Work(IrExpression expression) => Compute(expression, _work, false, static (node, sum) => node switch
    {
        IrLiteral or IrVariableExpression or IrDataExpression or IrConversionExpression => sum,
        IrFunctionCallExpression => Saturation,
        _ => Add(1, sum)
    });

    private static int Add(int a, int b) => a >= Saturation - b ? Saturation : a + b;

    // Combines the children values (summed, or maximized) with a per-node function. Children are always cached before their parent.
    private static int Compute(IrExpression root, Dictionary<IrExpression, int> cache, bool maximize, Func<IrExpression, int, int> combine)
    {
        if (cache.TryGetValue(root, out int known))
            return known;

        Stack<(IrExpression Node, bool Expanded)> stack = new Stack<(IrExpression Node, bool Expanded)>();
        stack.Push((root, false));

        while (stack.Count > 0)
        {
            (IrExpression node, bool expanded) = stack.Pop();
            if (cache.ContainsKey(node))
                continue;

            // Depth ignores everything below a non-logical node.
            bool descend = !maximize || node is IrLogicalExpression;

            if (!expanded && descend)
            {
                stack.Push((node, true));

                foreach (IrExpression child in IrOptimizationContext.Children(node))
                {
                    if (!cache.ContainsKey(child))
                        stack.Push((child, false));
                }

                continue;
            }

            int aggregate = 0;

            if (descend)
            {
                foreach (IrExpression child in IrOptimizationContext.Children(node))
                {
                    int value = cache[child];
                    aggregate = maximize ? Math.Max(aggregate, value) : Add(aggregate, value);
                }
            }

            cache[node] = combine(node, aggregate);
        }

        return cache[root];
    }
}