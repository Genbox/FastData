using System.Numerics;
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
    internal static IrExpression Reduce(IrLogicalExpression expression, IrOptimizationContext context, HashSet<IrExpression> sharedChains)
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

        bool discardable = context.Discardable(expression);

        if (discardable)
        {
            // Factoring is independent of the decision diagram's variable order.
            IrExpression gathered = Gather(expression);
            if (!ReferenceEquals(gathered, expression))
                return gathered;
        }

        IrExpression balanced = expression;
        List<IrExpression>? terms = Flatten(expression, sharedChains);

        if (terms != null)
        {
            int originalCount = terms.Count;
            if (discardable)
                terms = MergeComparisons(terms, and, context);

            // Associating a uniform short-circuit chain retains operand order even for effectful calls.
            IrExpression candidate = Balance(terms, expression.Operation, 0, terms.Count);
            if (terms.Count < originalCount || context.Cost.LogicalDepth(candidate) < context.Cost.LogicalDepth(expression))
                balanced = candidate;
        }

        if (!discardable)
            return balanced;

        DecisionDiagram diagram = new DecisionDiagram(context);
        IrExpression minimized = diagram.Minimize(balanced);
        return context.Cost.Size(minimized) < context.Cost.Size(balanced) ? minimized : balanced;
    }

    // A shared logical node denotes repeated evaluation. Keep its compact representation instead of expanding it into terms.
    internal static List<IrExpression>? Flatten(IrLogicalExpression expression, HashSet<IrExpression> sharedChains)
    {
        List<IrExpression> terms = new List<IrExpression>();
        Stack<IrExpression> pending = new Stack<IrExpression>();
        HashSet<IrExpression> expanded = new HashSet<IrExpression>(ReferenceEqualityComparer.Instance);
        pending.Push(expression);

        while (pending.TryPop(out IrExpression? next))
        {
            if (next is not IrLogicalExpression logical || logical.Operation != expression.Operation)
            {
                terms.Add(next);
                continue;
            }

            if (sharedChains.Contains(logical) || !expanded.Add(logical))
            {
                sharedChains.Add(expression);
                return null;
            }

            pending.Push(logical.Right);
            pending.Push(logical.Left);
        }

        return terms;
    }

    internal static IrExpression Balance(List<IrExpression> terms, LogicalOperation operation, int start, int count)
    {
        if (count == 1)
            return terms[start];

        int half = count / 2;
        return new IrLogicalExpression(operation, Balance(terms, operation, start, half), Balance(terms, operation, start + half, count - half));
    }

    internal static BinaryOperation Reverse(BinaryOperation operation) => operation switch
    {
        BinaryOperation.LessThan => BinaryOperation.GreaterThan, BinaryOperation.LessThanOrEqual => BinaryOperation.GreaterThanOrEqual,
        BinaryOperation.GreaterThan => BinaryOperation.LessThan, BinaryOperation.GreaterThanOrEqual => BinaryOperation.LessThanOrEqual,
        _ => operation
    };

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

    private static List<IrExpression> MergeComparisons(List<IrExpression> terms, bool and, IrOptimizationContext context)
    {
        // Combine comparisons of the same operand pair at the position of the first comparison.
        List<IrExpression> merged = new List<IrExpression>(terms.Count);
        Dictionary<(IrExpression Value, IrExpression Bound), int> pairs = new Dictionary<(IrExpression Value, IrExpression Bound), int>();

        foreach (IrExpression term in terms)
        {
            IrBinaryExpression? comparison = OrderedDomainComparison(term);

            if (comparison == null)
            {
                merged.Add(term);
                continue;
            }

            (IrExpression, IrExpression) key = (comparison.Left, comparison.Right);

            if (pairs.TryAdd(key, merged.Count))
            {
                merged.Add(comparison);
                continue;
            }

            int index = pairs[key];
            IrBinaryExpression previous = (IrBinaryExpression)merged[index];
            int left = Mask(previous.Operation);
            int right = Mask(comparison.Operation);
            int mask = and ? left & right : left | right;
            if (mask is 0 or 7)
                return [Bool(!and)];

            if (mask != left)
                merged[index] = Binary(Operation(mask), previous.Left, previous.Right);
        }

        // Of literal bounds in the same direction, retain only the one that determines the result.
        List<IrExpression> result = new List<IrExpression>(merged.Count);
        Dictionary<(IrExpression Value, BinaryOperation Operation), int> bounds = new Dictionary<(IrExpression Value, BinaryOperation Operation), int>();

        foreach (IrExpression term in merged)
        {
            if (term is not IrBinaryExpression { Right: IrLiteral limit } comparison || comparison.Left.Type.IsFloatingPoint || comparison.Left.Type.AcceptsNull || comparison.Operation is not (BinaryOperation.LessThan or BinaryOperation.LessThanOrEqual or BinaryOperation.GreaterThan or BinaryOperation.GreaterThanOrEqual))
            {
                result.Add(term);
                continue;
            }

            (IrExpression, BinaryOperation) key = (comparison.Left, comparison.Operation);

            if (bounds.TryAdd(key, result.Count))
            {
                result.Add(comparison);
                continue;
            }

            int index = bounds[key];
            IrLiteral previous = (IrLiteral)((IrBinaryExpression)result[index]).Right;
            bool higher = ((IrBoolLiteral)IrOperations.Binary(BinaryOperation.LessThan, previous, limit, context.Encoding)).Value;
            bool lowerBound = comparison.Operation is BinaryOperation.GreaterThan or BinaryOperation.GreaterThanOrEqual;
            bool keepHigher = and == lowerBound;
            if (higher == keepHigher)
                result[index] = comparison;
        }

        return MergeIntegralTests(result, and, context);
    }

    private static IrBinaryExpression? OrderedDomainComparison(IrExpression expression)
    {
        if (expression is not IrBinaryExpression comparison || comparison.Left.Type.IsFloatingPoint || comparison.Left.Type.AcceptsNull || Mask(comparison.Operation) == 0)
            return null;

        return comparison.Left is IrLiteral && comparison.Right is not IrLiteral ? Binary(Reverse(comparison.Operation), comparison.Right, comparison.Left) : comparison;
    }

    private static List<IrExpression> MergeIntegralTests(List<IrExpression> terms, bool and, IrOptimizationContext context)
    {
        // Exact operands and same-direction bounds have already been merged. Group only the remaining
        // interval and bitmap candidates, so ordinary equality chains never enter a pairwise search.
        Dictionary<IrExpression, List<int>> groups = new Dictionary<IrExpression, List<int>>(ReferenceEqualityComparer.Instance);
        bool[] removed = new bool[terms.Count];

        for (int i = 0; i < terms.Count; i++)
        {
            if (terms[i] is not IrBinaryExpression { Right: IrLiteral } comparison || !comparison.Left.Type.IsIntegral || IntegralTestInput(comparison, and) is not {} input)
                continue;

            if (!groups.TryGetValue(input, out List<int>? previous))
            {
                groups.Add(input, [i]);
                continue;
            }

            bool merged = false;

            for (int j = 0; j < previous.Count; j++)
            {
                int index = previous[j];
                if (terms[index] is not IrBinaryExpression candidate || TryMergeIntegralTests(candidate, comparison, and, context) is not {} replacement)
                    continue;

                terms[index] = replacement;
                removed[i] = true;
                merged = true;
                break;
            }

            if (!merged)
                previous.Add(i);
        }

        int count = 0;

        for (int i = 0; i < terms.Count; i++)
        {
            if (!removed[i])
                terms[count++] = terms[i];
        }

        terms.RemoveRange(count, terms.Count - count);
        return terms;
    }

    private static IrExpression? IntegralTestInput(IrBinaryExpression comparison, bool and)
    {
        if (comparison.Right is IrU64Literal { Value: 0 } && comparison.Operation == (and ? BinaryOperation.NotEqual : BinaryOperation.Equal) && IrBoundedBitmap.Match(comparison.Left) is {} bitmap)
            return bitmap.Input;

        IrExpression left = comparison.Left;

        if (comparison.Right is IrU32Literal { Value: < 64 } && comparison.Operation is BinaryOperation.LessThanOrEqual or BinaryOperation.GreaterThan)
        {
            IrExpression index = left is IrBinaryExpression { Operation: BinaryOperation.Subtract, Right: IrU32Literal } subtraction ? subtraction.Left : left;
            if (index is IrConversionExpression { Conversion: ConversionKind.Numeric, Operand: IrVariableExpression input })
                return input;
        }

        return GetMaskedTest(left, comparison.Right, comparison.Operation, and)?.Value ?? (comparison.Operation is BinaryOperation.LessThan or BinaryOperation.LessThanOrEqual or BinaryOperation.GreaterThan or BinaryOperation.GreaterThanOrEqual ? left : null);
    }

    private static IrExpression? TryMergeIntegralTests(IrBinaryExpression first, IrBinaryExpression second, bool and, IrOptimizationContext context)
    {
        if ((IrBoundedBitmap.TryReduce(first, second, and, context.Options) ?? IrBoundedBitmap.TryReduce(second, first, and, context.Options)) is {} bitmap)
            return bitmap;

        if ((first.Operation is BinaryOperation.Equal or BinaryOperation.NotEqual || second.Operation is BinaryOperation.Equal or BinaryOperation.NotEqual) && GetMaskedTest(first.Left, first.Right, first.Operation, and) is {} left && GetMaskedTest(second.Left, second.Right, second.Operation, and) is {} right && ReferenceEquals(left.Value, right.Value))
        {
            if (((left.Expected ^ right.Expected) & left.BitMask & right.BitMask) != 0 || ((left.Expected & ~left.BitMask) | (right.Expected & ~right.BitMask)) != 0)
                return Bool(!and);

            IrType type = left.Value.Type;
            return Binary(and ? BinaryOperation.Equal : BinaryOperation.NotEqual, And(left.Value, IntegerBits(type, left.BitMask | right.BitMask)), IntegerBits(type, left.Expected | right.Expected));
        }

        return ReferenceEquals(first.Left, second.Left) && first.Right is IrLiteral lower && second.Right is IrLiteral upper ? MergeIntegralBounds(first.Left, lower, upper, first.Operation, second.Operation, and, context) : null;
    }

    private static IrExpression? MergeIntegralBounds(IrExpression value, IrLiteral first, IrLiteral second, BinaryOperation ao, BinaryOperation bo, bool and, IrOptimizationContext context)
    {
        // An outside-range disjunction is the complement of the inside-range conjunction.
        if (!and)
        {
            ao = ComplementBound(ao);
            bo = ComplementBound(bo);
        }

        if (ao is BinaryOperation.LessThan or BinaryOperation.LessThanOrEqual)
        {
            (ao, bo) = (bo, ao);
            (first, second) = (second, first);
        }

        if (ao is not (BinaryOperation.GreaterThan or BinaryOperation.GreaterThanOrEqual) || bo is not (BinaryOperation.LessThan or BinaryOperation.LessThanOrEqual))
            return null;

        BigInteger lower = context.Range(first).Min + (ao == BinaryOperation.GreaterThan ? 1 : 0);
        BigInteger upper = context.Range(second).Min - (bo == BinaryOperation.LessThan ? 1 : 0);
        if (lower > upper)
            return Bool(!and);

        // Only the accepted interval maps to [0, upper - lower] under modular subtraction.
        ulong mask = IrExpressionReducer.Mask(value.Type);
        IrType unsigned = IrType.UnsignedOf(value.Type);
        IrExpression offset = Subtract(Convert(unsigned, value), IntegerBits(unsigned, (ulong)(lower & mask)));
        return Binary(and ? BinaryOperation.LessThanOrEqual : BinaryOperation.GreaterThan, offset, IntegerBits(unsigned, (ulong)(upper - lower)));
    }

    private static BinaryOperation ComplementBound(BinaryOperation operation) => operation switch
    {
        BinaryOperation.LessThan => BinaryOperation.GreaterThanOrEqual,
        BinaryOperation.LessThanOrEqual => BinaryOperation.GreaterThan,
        BinaryOperation.GreaterThan => BinaryOperation.LessThanOrEqual,
        BinaryOperation.GreaterThanOrEqual => BinaryOperation.LessThan,
        _ => operation
    };

    private static MaskedTest? GetMaskedTest(IrExpression value, IrExpression literal, BinaryOperation operation, bool and)
    {
        if (IrExpressionReducer.Bits(literal) is not ulong bits)
            return null;

        if (operation == (and ? BinaryOperation.Equal : BinaryOperation.NotEqual) && value is IrBinaryExpression { Operation: BinaryOperation.And } bitTest && IrExpressionReducer.Bits(bitTest.Right) is ulong mask)
            return new MaskedTest(bitTest.Left, mask, bits);

        // A bound with all its low bits set is equivalent to testing the bits above that bound.
        if (operation == (and ? BinaryOperation.LessThanOrEqual : BinaryOperation.GreaterThan) && value.Type.IsUnsignedIntegral && (bits & unchecked(bits + 1)) == 0)
            return new MaskedTest(value, IrExpressionReducer.Mask(value.Type) ^ bits, 0);

        return null;
    }

    private static int Mask(BinaryOperation operation) => operation switch
    {
        BinaryOperation.LessThan => 1, BinaryOperation.Equal => 2, BinaryOperation.LessThanOrEqual => 3,
        BinaryOperation.GreaterThan => 4, BinaryOperation.NotEqual => 5, BinaryOperation.GreaterThanOrEqual => 6,
        _ => 0
    };

    private static BinaryOperation Operation(int mask) => mask switch
    {
        1 => BinaryOperation.LessThan, 2 => BinaryOperation.Equal, 3 => BinaryOperation.LessThanOrEqual,
        4 => BinaryOperation.GreaterThan, 5 => BinaryOperation.NotEqual, 6 => BinaryOperation.GreaterThanOrEqual,
        _ => throw new InvalidOperationException("The comparison mask must describe a nonconstant relation.")
    };

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct MaskedTest(IrExpression Value, ulong BitMask, ulong Expected);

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

        [StructLayout(LayoutKind.Auto)]
        private readonly record struct Node(int Variable, int Low, int High);
    }
}