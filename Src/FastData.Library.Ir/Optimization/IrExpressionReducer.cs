using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Extensions;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

internal sealed class IrExpressionReducer(IrOptimizationContext context)
{
    private readonly Dictionary<IrExpression, IrExpression> _visited = new Dictionary<IrExpression, IrExpression>(ReferenceEqualityComparer.Instance);

    internal IrExpression Visit(IrExpression expression)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();

        if (_visited.TryGetValue(expression, out IrExpression? existing)) return existing;
        IrExpression current = context.Intern(expression is IrLogicalExpression logical && Unbalanced(logical) ? Chain(logical) : Children(expression));

        // Revisit children introduced by reductions. The cap also bounds interaction between future passes.
        for (int i = 0; i < 32; i++)
        {
            IrExpression next = context.Intern(Reduce(current));
            if (ReferenceEquals(current, next)) break;
            next = context.Intern(Children(next));
            if (ReferenceEquals(current, next)) break;
            current = next;
        }

        _visited[expression] = current;
        return current;
    }

    // Chains up to this depth keep the per-node reduction, which also finds local De Morgan groupings.
    private const int ChainDepthLimit = 16;

    // True when a uniform short-circuit chain exceeds the depth limit. Measured iteratively, since such chains can be arbitrarily deep.
    private static bool Unbalanced(IrLogicalExpression expression)
    {
        Stack<(IrExpression Node, int Depth)> pending = new Stack<(IrExpression, int)>();
        pending.Push((expression, 0));

        while (pending.Count > 0)
        {
            (IrExpression node, int level) = pending.Pop();
            if (level > ChainDepthLimit) return true;

            if (node is IrLogicalExpression nested && nested.Operation == expression.Operation)
            {
                pending.Push((nested.Left, level + 1));
                pending.Push((nested.Right, level + 1));
            }
        }

        return false;
    }

    // Deep uniform short-circuit chains are flattened iteratively and rebuilt balanced, so a long chain is
    // reduced once at logarithmic depth instead of once per prefix with linear recursion.
    private IrExpression Chain(IrLogicalExpression expression)
    {
        LogicalOperation operation = expression.Operation;
        bool and = operation == LogicalOperation.AndAlso;
        List<IrExpression> terms = new List<IrExpression>();
        Stack<IrExpression> pending = new Stack<IrExpression>();
        pending.Push(expression);
        bool annihilated = false;

        while (pending.Count > 0 && !annihilated)
        {
            IrExpression next = pending.Pop();

            if (next is IrLogicalExpression nested && nested.Operation == operation)
            {
                pending.Push(nested.Right);
                pending.Push(nested.Left);
                continue;
            }

            IrExpression term = Visit(next);

            if (term is IrLogicalExpression reduced && reduced.Operation == operation)
            {
                pending.Push(reduced.Right);
                pending.Push(reduced.Left);
                continue;
            }

            if (term is IrBoolLiteral literal)
            {
                // Identity terms vanish; operands after an annihilator are never evaluated.
                if (literal.Value == and) continue;
                annihilated = true;

                // Operands without effects before an annihilator cannot change the result.
                while (terms.Count > 0 && context.Discardable(terms[^1])) terms.RemoveAt(terms.Count - 1);
            }

            terms.Add(term);
        }

        return terms.Count == 0 ? Bool(and) : IrBooleanReduction.Balance(terms, operation, 0, terms.Count);
    }

    private IrExpression Children(IrExpression expression)
    {
        switch (expression)
        {
            case IrBinaryExpression b:
            {
                IrExpression left = Visit(b.Left);
                IrExpression right = Visit(b.Right);
                return ReferenceEquals(left, b.Left) && ReferenceEquals(right, b.Right) ? b : Binary(b.Operation, left, right);
            }
            case IrLogicalExpression l:
            {
                IrExpression left = Visit(l.Left);
                IrExpression right = Visit(l.Right);
                return ReferenceEquals(left, l.Left) && ReferenceEquals(right, l.Right) ? l : new IrLogicalExpression(l.Operation, left, right);
            }
            case IrConversionExpression c:
            {
                IrExpression operand = Visit(c.Operand);
                return ReferenceEquals(operand, c.Operand) ? c : new IrConversionExpression(c.Type, c.Conversion, operand);
            }
            case IrFunctionCallExpression c:
            {
                IrExpression[] arguments = new IrExpression[c.Arguments.Count];
                bool changed = false;

                for (int i = 0; i < arguments.Length; i++)
                {
                    arguments[i] = Visit(c.Arguments[i]);
                    changed |= !ReferenceEquals(arguments[i], c.Arguments[i]);
                }

                return changed ? Call(c.FunctionId, arguments) : c;
            }
            case IrIndexExpression i:
            {
                IrExpression collection = Visit(i.Collection);
                IrExpression index = Visit(i.Index);
                return ReferenceEquals(collection, i.Collection) && ReferenceEquals(index, i.Index) ? i : Index(collection, index);
            }
            case IrFieldExpression f:
            {
                IrExpression receiver = Visit(f.Receiver);
                return ReferenceEquals(receiver, f.Receiver) ? f : Field(receiver, f.FieldId);
            }
            default: return expression;
        }
    }

    private IrExpression Reduce(IrExpression expression)
    {
        if (expression is IrFieldExpression { Receiver: IrRecordLiteral record } field && field.FieldId.Value < record.Fields.Count)
            return record.Fields[field.FieldId.Value];
        if (expression is IrIndexExpression { Collection: IrArrayLiteralBase array, Index: IrI32Literal index } && index.Value >= 0 && index.Value < array.Count)
            return array.ElementAt(index.Value);

        if (expression is IrConversionExpression conversion)
        {
            if (conversion.Type == conversion.Operand.Type) return conversion.Operand;

            if (conversion.Operand is IrLiteral literal)
            {
                try { return IrOperations.Convert(conversion.Conversion, conversion.Type, literal); }
                catch (IrExecutionException) { return expression; }
            }

            if (conversion.Operand is IrConversionExpression inner && conversion.Type == inner.Operand.Type
                                                                   && ((conversion.Conversion == ConversionKind.BitCast && inner.Conversion == ConversionKind.BitCast)
                                                                       || (conversion.Conversion == ConversionKind.Numeric && inner.Conversion == ConversionKind.Numeric && inner.Type.BitWidth >= conversion.Type.BitWidth)))
                return inner.Operand;
            return expression;
        }

        if (expression is IrLogicalExpression logical)
            return IrBooleanReduction.Reduce(logical, context);
        if (expression is not IrBinaryExpression binary) return expression;
        IrExpression a = binary.Left;
        IrExpression b = binary.Right;
        BinaryOperation op = binary.Operation;

        if (a is IrLiteral left && b is IrLiteral right)
        {
            try { return IrOperations.Binary(op, left, right, context.Encoding); }
            catch (IrExecutionException) { return expression; }
            catch (DivideByZeroException) { return expression; }
        }

        if (a.Type == IrType.Bool && op is BinaryOperation.Equal or BinaryOperation.NotEqual)
        {
            if (a is IrBoolLiteral ab) return op == BinaryOperation.Equal == ab.Value ? b : Negate(b);
            if (b is IrBoolLiteral bb) return op == BinaryOperation.Equal == bb.Value ? a : Negate(a);
        }

        if (op.IsComparison()) return Comparison(binary);
        if (!a.Type.IsIntegral) return expression;
        ulong mask = Mask(a.Type);
        ulong? av = Bits(a);
        ulong? bv = Bits(b);
        bool same = ReferenceEquals(a, b);

        switch (op)
        {
            case BinaryOperation.Add:
                if (av == 0) return b;
                if (bv == 0) return a;
                break;
            case BinaryOperation.Subtract:
                if (bv == 0) return a;
                if (same && context.Discardable(a)) return Default(a.Type);
                if (av == mask) return Xor(b, IntegerBits(a.Type, mask));
                break;
            case BinaryOperation.Multiply:
                if (av == 1) return b;
                if (bv == 1) return a;
                if ((av == 0 && context.Discardable(b)) || (bv == 0 && context.Discardable(a))) return Default(a.Type);

                if (a.Type.IsSignedIntegral)
                {
                    if (av == mask) return Subtract(Default(a.Type), b);
                    if (bv == mask) return Subtract(Default(a.Type), a);
                }

                break;
            case BinaryOperation.Divide:
                if (bv == 1) return a;
                break;
            case BinaryOperation.Modulo:
                if (bv == 1 && context.Discardable(a)) return Default(a.Type);
                break;
            case BinaryOperation.And:
                if (av == mask) return b;
                if (bv == mask) return a;
                if (same && context.Reusable(a)) return a;
                if ((av == 0 && context.Discardable(b)) || (bv == 0 && context.Discardable(a))) return Default(a.Type);
                break;
            case BinaryOperation.Or:
                if (av == 0) return b;
                if (bv == 0) return a;
                if (same && context.Reusable(a)) return a;
                if ((av == mask && context.Discardable(b)) || (bv == mask && context.Discardable(a))) return IntegerBits(a.Type, mask);
                break;
            case BinaryOperation.ExclusiveOr:
                if (av == mask) return Xor(b, IntegerBits(a.Type, mask));
                if (av == 0) return b;
                if (bv == 0) return a;
                if (same && context.Discardable(a)) return Default(a.Type);

                if (a is IrBinaryExpression { Operation: BinaryOperation.ExclusiveOr } ax)
                {
                    if (ReferenceEquals(ax.Left, b) && context.Discardable(b)) return ax.Right;
                    if (ReferenceEquals(ax.Right, b) && context.Discardable(b)) return ax.Left;
                }

                if (b is IrBinaryExpression { Operation: BinaryOperation.ExclusiveOr } bx)
                {
                    if (ReferenceEquals(bx.Left, a) && context.Discardable(a)) return bx.Right;
                    if (ReferenceEquals(bx.Right, a) && context.Discardable(a)) return bx.Left;
                }

                break;
            case BinaryOperation.ShiftLeft or BinaryOperation.ShiftRight:
                if (bv == 0) return a;
                // The shift itself must be total: an out-of-range count traps even when the value is zero.
                if (av == 0 && context.Discardable(binary)) return Default(a.Type);
                break;
        }

        // Only modular unsigned arithmetic is associative under the IR contract.
        if (a.Type.IsUnsignedIntegral && b is IrLiteral constant && a is IrBinaryExpression innerBinary && innerBinary.Operation == op
            && op is BinaryOperation.Add or BinaryOperation.Subtract or BinaryOperation.Multiply)
        {
            if (innerBinary.Right is IrLiteral innerConstant)
                return Binary(op, innerBinary.Left, IrOperations.Binary(op == BinaryOperation.Subtract ? BinaryOperation.Add : op, innerConstant, constant, context.Encoding));
            if (op != BinaryOperation.Subtract && innerBinary.Left is IrLiteral firstConstant)
                return Binary(op, innerBinary.Right, IrOperations.Binary(op, firstConstant, constant, context.Encoding));
        }

        return expression;
    }

    private IrExpression Comparison(IrBinaryExpression binary)
    {
        IrExpression a = binary.Left;
        IrExpression b = binary.Right;
        BinaryOperation op = binary.Operation;
        // The comparison itself must be total: ordered string comparisons trap on null operands.
        if (ReferenceEquals(a, b) && !a.Type.IsFloatingPoint && context.Discardable(binary))
            return Bool(op is BinaryOperation.Equal or BinaryOperation.LessThanOrEqual or BinaryOperation.GreaterThanOrEqual);
        if (!a.Type.IsIntegral) return binary;
        ulong min = a.Type.IsSignedIntegral ? 1UL << (a.Type.BitWidth - 1) : 0;
        ulong max = a.Type.IsSignedIntegral ? min - 1 : Mask(a.Type);

        if (context.Discardable(a))
        {
            if (Bits(b) == min && op is BinaryOperation.GreaterThanOrEqual or BinaryOperation.LessThan) return Bool(op == BinaryOperation.GreaterThanOrEqual);
            if (Bits(b) == max && op is BinaryOperation.LessThanOrEqual or BinaryOperation.GreaterThan) return Bool(op == BinaryOperation.LessThanOrEqual);
        }

        if (context.Discardable(b))
        {
            if (Bits(a) == min && op is BinaryOperation.LessThanOrEqual or BinaryOperation.GreaterThan) return Bool(op == BinaryOperation.LessThanOrEqual);
            if (Bits(a) == max && op is BinaryOperation.GreaterThanOrEqual or BinaryOperation.LessThan) return Bool(op == BinaryOperation.GreaterThanOrEqual);
        }

        return binary;
    }

    internal static IrExpression Negate(IrExpression expression)
    {
        if (expression is IrBoolLiteral literal) return Bool(!literal.Value);
        if (TryNot(expression, out IrExpression? operand)) return operand;

        if (expression is IrBinaryExpression comparison && comparison.Operation.IsComparison()
                                                        && (!comparison.Left.Type.IsFloatingPoint || comparison.Operation is BinaryOperation.Equal or BinaryOperation.NotEqual))
        {
            BinaryOperation inverse = comparison.Operation switch
            {
                BinaryOperation.Equal => BinaryOperation.NotEqual,
                BinaryOperation.NotEqual => BinaryOperation.Equal,
                BinaryOperation.LessThan => BinaryOperation.GreaterThanOrEqual,
                BinaryOperation.LessThanOrEqual => BinaryOperation.GreaterThan,
                BinaryOperation.GreaterThan => BinaryOperation.LessThanOrEqual,
                _ => BinaryOperation.LessThan
            };
            return Binary(inverse, comparison.Left, comparison.Right);
        }

        return Not(expression);
    }

    internal static bool TryNot(IrExpression expression, [NotNullWhen(true)]out IrExpression? operand)
    {
        if (expression is IrBinaryExpression { Left.Type: var type } binary && type == IrType.Bool)
        {
            if (binary.Right is IrBoolLiteral r && binary.Operation is BinaryOperation.Equal or BinaryOperation.NotEqual && binary.Operation == BinaryOperation.Equal != r.Value)
            {
                operand = binary.Left;
                return true;
            }

            if (binary.Left is IrBoolLiteral l && binary.Operation is BinaryOperation.Equal or BinaryOperation.NotEqual && binary.Operation == BinaryOperation.Equal != l.Value)
            {
                operand = binary.Right;
                return true;
            }
        }

        operand = null;
        return false;
    }

    internal static ulong Mask(IrType type) => type.BitWidth == 64 ? ulong.MaxValue : (1UL << type.BitWidth) - 1;

    internal static ulong? Bits(IrExpression expression) => expression switch
    {
        IrU64Literal x => x.Value, IrI64Literal x => unchecked((ulong)x.Value),
        IrU32Literal x => x.Value, IrI32Literal x => unchecked((uint)x.Value),
        IrU16Literal x => x.Value, IrI16Literal x => unchecked((ushort)x.Value),
        IrU8Literal x => x.Value, IrI8Literal x => unchecked((byte)x.Value),
        _ => null
    };
}