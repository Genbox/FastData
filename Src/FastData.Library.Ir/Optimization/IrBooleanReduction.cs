using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

// Reduced ordered decision diagrams implement identity, annihilation, absorption, idempotence,
// complement, gathering, factoring, distribution and association without a catalogue of overlapping rules.
internal static class IrBooleanReduction
{
    internal static IrExpression Reduce(IrLogicalExpression expression, IrOptimizationContext context)
    {
        bool and = expression.Operation == LogicalOperation.AndAlso;
        IrExpression left = expression.Left;
        IrExpression right = expression.Right;
        if (left is IrBoolLiteral l)
            return l.Value == and ? right : left;

        if (right is IrBoolLiteral r && (r.Value == and || context.Discardable(left)))
            return r.Value == and ? left : right;

        if (ReferenceEquals(left, right) && context.Reusable(left))
            return left;

        List<IrExpression> terms = new List<IrExpression>();
        Flatten(expression, expression.Operation, terms);

        // Associating a uniform short-circuit chain retains operand order even for effectful calls.
        if (!context.Discardable(expression))
        {
            IrExpression ordered = Balance(terms, expression.Operation, 0, terms.Count);
            return context.Cost.LogicalDepth(ordered) < context.Cost.LogicalDepth(expression) ? ordered : expression;
        }

        // Factoring is independent of the decision diagram's variable order.
        IrExpression gathered = Gather(expression);
        if (!ReferenceEquals(gathered, expression))
            return gathered;

        int originalCount = terms.Count;
        ReduceRanges(terms, and, context);
        IrExpression balanced = Balance(terms, expression.Operation, 0, terms.Count);
        if (terms.Count == originalCount && context.Cost.LogicalDepth(expression) <= context.Cost.LogicalDepth(balanced))
            balanced = expression;

        DecisionDiagram diagram = new DecisionDiagram(context);
        IrExpression minimized = diagram.Minimize(balanced);
        return context.Cost.Size(minimized) < context.Cost.Size(balanced) ? minimized : balanced;
    }

    private static IrLogicalExpression Gather(IrLogicalExpression expression)
    {
        if (expression.Left is not IrLogicalExpression left || expression.Right is not IrLogicalExpression right
                                                            || left.Operation != right.Operation || left.Operation == expression.Operation)
            return expression;

        if (ReferenceEquals(left.Left, right.Left))
            return new IrLogicalExpression(left.Operation, left.Left, new IrLogicalExpression(expression.Operation, left.Right, right.Right));

        if (ReferenceEquals(left.Left, right.Right))
            return new IrLogicalExpression(left.Operation, left.Left, new IrLogicalExpression(expression.Operation, left.Right, right.Left));

        if (ReferenceEquals(left.Right, right.Left))
            return new IrLogicalExpression(left.Operation, left.Right, new IrLogicalExpression(expression.Operation, left.Left, right.Right));

        if (ReferenceEquals(left.Right, right.Right))
            return new IrLogicalExpression(left.Operation, left.Right, new IrLogicalExpression(expression.Operation, left.Left, right.Left));

        return expression;
    }

    private static void Flatten(IrExpression expression, LogicalOperation operation, List<IrExpression> terms)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();

        if (expression is IrLogicalExpression logical && logical.Operation == operation)
        {
            Flatten(logical.Left, operation, terms);
            Flatten(logical.Right, operation, terms);
        }
        else
            terms.Add(expression);
    }

    internal static IrExpression Balance(List<IrExpression> terms, LogicalOperation operation, int start, int count)
    {
        if (count == 1)
            return terms[start];

        int half = count / 2;
        return new IrLogicalExpression(operation, Balance(terms, operation, start, half), Balance(terms, operation, start + half, count - half));
    }

    [SuppressMessage("Usage", "SS057:Collection manipulated during traversal", Justification = "The indexed loop adjusts its position after removing a merged term.")]
    private static void ReduceRanges(List<IrExpression> terms, bool and, IrOptimizationContext context)
    {
        for (int i = 0; i < terms.Count; i++)
        {
            for (int j = i + 1; j < terms.Count; j++)
            {
                IrExpression? merged = MergeComparison(terms[i], terms[j], and, context);
                if (merged == null)
                    continue;

                terms[i] = merged;
                terms.RemoveAt(j--);
            }
        }
    }

    private static IrExpression? MergeComparison(IrExpression left, IrExpression right, bool and, IrOptimizationContext context)
    {
        if (left is not IrBinaryExpression a || right is not IrBinaryExpression b
                                             || a.Left.Type.IsFloatingPoint || a.Left.Type == IrType.String || a.Left.Type.AcceptsNull
                                             || Mask(a.Operation) == 0 || Mask(b.Operation) == 0)
            return null;

        IrExpression av = a.Left;
        IrExpression bv = b.Left;
        IrExpression ac = a.Right;
        IrExpression bc = b.Right;
        BinaryOperation ao = a.Operation;
        BinaryOperation bo = b.Operation;

        if (av is IrLiteral && ac is not IrLiteral)
        {
            (av, ac) = (ac, av);
            ao = Reverse(ao);
        }

        if (bv is IrLiteral && bc is not IrLiteral)
        {
            (bv, bc) = (bc, bv);
            bo = Reverse(bo);
        }

        if (!ReferenceEquals(av, bv))
            return null;

        if (ReferenceEquals(ac, bc))
        {
            int mask = and ? Mask(ao) & Mask(bo) : Mask(ao) | Mask(bo);
            return mask switch
            {
                0 => Bool(false), 7 => Bool(true),
                1 => Less(av, ac), 2 => Equal(av, ac), 3 => LessOrEqual(av, ac),
                4 => Greater(av, ac), 5 => NotEqual(av, ac), 6 => GreaterOrEqual(av, ac),
                _ => null
            };
        }

        if (ao == bo && ac is IrLiteral al && bc is IrLiteral bl && al.Type == bl.Type
            && ao is BinaryOperation.LessThan or BinaryOperation.LessThanOrEqual or BinaryOperation.GreaterThan or BinaryOperation.GreaterThanOrEqual)
        {
            bool smaller = ((IrBoolLiteral)IrOperations.Binary(BinaryOperation.LessThan, al, bl, context.Encoding)).Value;
            bool lowerBound = ao is BinaryOperation.GreaterThan or BinaryOperation.GreaterThanOrEqual;
            return smaller == and == lowerBound ? right : left;
        }

        return null;
    }

    private static int Mask(BinaryOperation operation) => operation switch
    {
        BinaryOperation.LessThan => 1, BinaryOperation.Equal => 2, BinaryOperation.LessThanOrEqual => 3,
        BinaryOperation.GreaterThan => 4, BinaryOperation.NotEqual => 5, BinaryOperation.GreaterThanOrEqual => 6,
        _ => 0
    };

    internal static BinaryOperation Reverse(BinaryOperation operation) => operation switch
    {
        BinaryOperation.LessThan => BinaryOperation.GreaterThan, BinaryOperation.LessThanOrEqual => BinaryOperation.GreaterThanOrEqual,
        BinaryOperation.GreaterThan => BinaryOperation.LessThan, BinaryOperation.GreaterThanOrEqual => BinaryOperation.LessThanOrEqual,
        _ => operation
    };

    private sealed class DecisionDiagram(IrOptimizationContext context)
    {
        private readonly Dictionary<(bool And, int Left, int Right), int> _applied = new Dictionary<(bool And, int Left, int Right), int>();
        private readonly Dictionary<IrExpression, int> _atoms = new Dictionary<IrExpression, int>(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<IrExpression, int> _built = new Dictionary<IrExpression, int>(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<int, int> _negated = new Dictionary<int, int>();
        private readonly List<Node> _nodes = [new Node(int.MaxValue, 0, 0), new Node(int.MaxValue, 1, 1)];
        private readonly Dictionary<Node, int> _unique = new Dictionary<Node, int>();
        private readonly List<IrExpression> _values = new List<IrExpression>();
        private bool _limited;

        internal IrExpression Minimize(IrExpression expression)
        {
            int root = Build(expression);
            if (_limited)
                return expression;

            Dictionary<int, IrExpression> rendered = new Dictionary<int, IrExpression>();

            IrExpression Render(int id)
            {
                RuntimeHelpers.EnsureSufficientExecutionStack();
                if (id < 2)
                    return Bool(id == 1);

                if (rendered.TryGetValue(id, out IrExpression? existing))
                    return existing;

                Node node = _nodes[id];
                IrExpression atom = _values[node.Variable];
                IrExpression high = Render(node.High);
                IrExpression low = Render(node.Low);
                IrExpression negative = IrExpressionReducer.Negate(atom);
                IrExpression disjunction = Join(false, Join(true, atom, high), Join(true, negative, low));
                IrExpression conjunction = Join(true, Join(false, atom, low), Join(false, negative, high));
                IrExpression result = context.Cost.Size(conjunction) < context.Cost.Size(disjunction) ? conjunction : disjunction;
                rendered.Add(id, result);
                return result;
            }

            IrExpression candidate = Render(root);

            // De Morgan reduces paired negations even when the decision diagram chose the original form.
            if (expression is IrLogicalExpression logical && IrExpressionReducer.TryNot(logical.Left, out IrExpression? a) && IrExpressionReducer.TryNot(logical.Right, out IrExpression? b))
            {
                IrExpression deMorgan = IrExpressionReducer.Negate(new IrLogicalExpression(logical.Operation == LogicalOperation.AndAlso ? LogicalOperation.OrElse : LogicalOperation.AndAlso, a, b));
                if (context.Cost.Size(deMorgan) < context.Cost.Size(candidate))
                    candidate = deMorgan;
            }

            return candidate;
        }

        private static IrExpression Join(bool and, IrExpression a, IrExpression b)
        {
            if (a is IrBoolLiteral al)
                return al.Value == and ? b : a;

            if (b is IrBoolLiteral bl)
                return bl.Value == and ? a : b;

            if (ReferenceEquals(a, b))
                return a;

            return new IrLogicalExpression(and ? LogicalOperation.AndAlso : LogicalOperation.OrElse, a, b);
        }

        private int Build(IrExpression expression)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (_limited)
                return 0;

            if (_built.TryGetValue(expression, out int existing))
                return existing;

            int result;

            if (expression is IrBoolLiteral literal)
                result = literal.Value ? 1 : 0;
            else if (IrExpressionReducer.TryNot(expression, out IrExpression? operand))
                result = Not(Build(operand));
            else if (expression is IrLogicalExpression logical)
                result = Apply(logical.Operation == LogicalOperation.AndAlso, Build(logical.Left), Build(logical.Right));
            else if (expression is IrBinaryExpression comparison
                     && (comparison.Operation == BinaryOperation.NotEqual || (!comparison.Left.Type.IsFloatingPoint && comparison.Operation is BinaryOperation.GreaterThanOrEqual or BinaryOperation.LessThanOrEqual)))
            {
                BinaryOperation inverse = comparison.Operation switch
                {
                    BinaryOperation.NotEqual => BinaryOperation.Equal, BinaryOperation.GreaterThanOrEqual => BinaryOperation.LessThan, _ => BinaryOperation.GreaterThan
                };

                result = Not(Build(context.Intern(Binary(inverse, comparison.Left, comparison.Right))));
            }
            else
            {
                if (!_atoms.TryGetValue(expression, out int atom))
                {
                    if (_values.Count >= context.Options.BooleanAtomLimit)
                    {
                        _limited = true;
                        return 0;
                    }

                    atom = _values.Count;
                    _atoms.Add(expression, atom);
                    _values.Add(expression);
                }

                result = Make(atom, 0, 1);
            }

            _built[expression] = result;
            return result;
        }

        private int Make(int variable, int low, int high)
        {
            if (low == high)
                return low;

            Node node = new Node(variable, low, high);
            if (_unique.TryGetValue(node, out int existing))
                return existing;

            if (_nodes.Count >= context.Options.BooleanNodeLimit)
            {
                _limited = true;
                return 0;
            }

            int id = _nodes.Count;
            _nodes.Add(node);
            _unique.Add(node, id);
            return id;
        }

        private int Not(int id)
        {
            if (id < 2)
                return 1 - id;

            if (_negated.TryGetValue(id, out int existing))
                return existing;

            Node node = _nodes[id];
            int result = Make(node.Variable, Not(node.Low), Not(node.High));
            _negated.Add(id, result);
            return result;
        }

        private int Apply(bool and, int left, int right)
        {
            if (left == right)
                return left;

            if (left < 2)
                return left == 1 == and ? right : left;

            if (right < 2)
                return right == 1 == and ? left : right;

            if (left > right)
                (left, right) = (right, left);

            if (_applied.TryGetValue((and, left, right), out int existing))
                return existing;

            Node a = _nodes[left];
            Node b = _nodes[right];
            int variable = Math.Min(a.Variable, b.Variable);
            int low = Apply(and, a.Variable == variable ? a.Low : left, b.Variable == variable ? b.Low : right);
            int high = Apply(and, a.Variable == variable ? a.High : left, b.Variable == variable ? b.High : right);
            int result = Make(variable, low, high);
            _applied.Add((and, left, right), result);
            return result;
        }

        [StructLayout(LayoutKind.Auto)]
        private readonly record struct Node(int Variable, int Low, int High);
    }
}