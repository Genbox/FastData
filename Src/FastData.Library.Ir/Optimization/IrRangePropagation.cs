using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Extensions;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

/// <summary>Propagates integer ranges through the surviving paths of structured control flow.</summary>
internal sealed class IrRangePropagation(IrOptimizationContext context, IrBlockSummaries blocks)
{
    internal IrBlock Run(IrBlock block) => Block(block, new Facts(), out _);

    // Each guard terminates on its true edge. On the surviving path, the guarded variable keeps its value.
    internal static IrValueRange AfterRejections(IrVariableExpression variable, IEnumerable<IrIfStatement> guards, IrExpressionReducer reducer)
    {
        Facts facts = new Facts();
        foreach (IrIfStatement guard in guards)
            Assume(reducer.Visit(guard.Condition), false, facts);

        return facts.BitmapBounds(variable.VariableId);
    }

    private IrBlock Block(IrBlock block, Facts facts, out bool fallsThrough)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        fallsThrough = true;
        IrStatement[]? result = null;

        for (int i = 0; i < block.Statements.Count && fallsThrough; i++)
        {
            IrStatement original = block.Statements[i];
            IrStatement rewritten = Statement(original, facts, out fallsThrough);
            if (!ReferenceEquals(original, rewritten))
                (result ??= block.Statements.ToArray())[i] = rewritten;
        }

        return result == null ? block : new IrBlock(result);
    }

    private IrStatement Statement(IrStatement statement, Facts facts, out bool fallsThrough)
    {
        fallsThrough = true;

        switch (statement)
        {
            case IrAssignmentStatement assignment:
            {
                IrExpression value = Expression(assignment.Value, facts);
                if (facts.HasRanges && assignment.VariableId.Type.IsIntegral)
                    facts.Set(assignment.VariableId, facts.Range(value));

                return ReferenceEquals(value, assignment.Value) ? assignment : new IrAssignmentStatement(assignment.VariableId, value);
            }
            case IrReturnStatement ret:
            {
                fallsThrough = false;
                IrExpression value = Expression(ret.Value, facts);
                return ReferenceEquals(value, ret.Value) ? ret : new IrReturnStatement(value);
            }
            case IrBreakStatement or IrContinueStatement:
                fallsThrough = false;
                return statement;
            case IrIfStatement branch:
                return Branch(branch, facts, out fallsThrough);
            case IrLoopStatement loop:
            {
                // A loop can revisit its header and can exit through break. Kill modified values on both paths.
                facts.Forget(blocks.Get(loop.Body).Writes);
                IrExpression condition = Expression(loop.Condition, facts);
                Facts bodyFacts = facts.Fork();
                Assume(condition, true, bodyFacts);
                IrBlock body = Block(loop.Body, bodyFacts, out _);
                return ReferenceEquals(condition, loop.Condition) && ReferenceEquals(body, loop.Body) ? loop : new IrLoopStatement(condition, body);
            }
            default:
                return statement;
        }
    }

    private IrIfStatement Branch(IrIfStatement branch, Facts facts, out bool fallsThrough)
    {
        IrExpression condition = Expression(branch.Condition, facts);
        IrBlock yes = branch.IfTrue;
        IrBlock? no = branch.IfFalse;
        fallsThrough = true;

        if (condition is IrBoolLiteral literal)
        {
            if (literal.Value)
                yes = Block(yes, facts, out fallsThrough);
            else if (no != null)
                no = Block(no, facts, out fallsThrough);
        }
        else
        {
            Facts whenTrue = facts.Fork();
            Facts whenFalse = facts.Fork();
            Assume(condition, true, whenTrue);
            Assume(condition, false, whenFalse);
            yes = Block(yes, whenTrue, out bool trueFallsThrough);
            bool falseFallsThrough = true;
            if (no != null)
                no = Block(no, whenFalse, out falseFallsThrough);

            fallsThrough = trueFallsThrough || falseFallsThrough;
            if (fallsThrough)
                facts.Join(trueFallsThrough ? whenTrue : whenFalse, trueFallsThrough && falseFallsThrough ? whenFalse : null);
        }

        return ReferenceEquals(condition, branch.Condition) && ReferenceEquals(yes, branch.IfTrue) && ReferenceEquals(no, branch.IfFalse) ? branch : new IrIfStatement(condition, yes, no);
    }

    private IrExpression Expression(IrExpression expression, Facts facts)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (!facts.HasRanges && expression.Type != IrType.Bool)
            return expression;

        return IrVariableUsage.Substitute(expression, node => ReplaceExpression(node, facts), new Dictionary<IrExpression, IrExpression>(ReferenceEqualityComparer.Instance));
    }

    private IrExpression? ReplaceExpression(IrExpression node, Facts facts)
    {
        if (node is IrVariableExpression read && read.Type.IsIntegral && facts.Known(read.VariableId) is { IsConstant: true } known)
            return IntegerBits(read.Type, (ulong)(known.Min & IrExpressionReducer.Mask(read.Type)));

        if (node is IrLogicalExpression logical)
        {
            IrExpression left = Expression(logical.Left, facts);
            bool and = logical.Operation == LogicalOperation.AndAlso;
            if (left is IrBoolLiteral constant)
                return constant.Value == and ? Expression(logical.Right, facts) : constant;

            Facts rightFacts = facts.Fork();
            Assume(left, and, rightFacts);
            IrExpression right = Expression(logical.Right, rightFacts);
            return ReferenceEquals(left, logical.Left) && ReferenceEquals(right, logical.Right) ? logical : new IrLogicalExpression(logical.Operation, left, right);
        }

        // Ranges describe completed evaluations. Use the context-free effect proof before eliding an evaluation.
        if (facts.HasRanges && node is IrBinaryExpression comparison && comparison.Left.Type.IsIntegral && comparison.Operation.IsComparison() && IrValueRange.Compare(comparison.Operation, facts.Range(comparison.Left), facts.Range(comparison.Right)) is bool result && context.Discardable(comparison.Left) && context.Discardable(comparison.Right))
            return Bool(result);

        return null;
    }

    private static void Assume(IrExpression condition, bool value, Facts facts)
    {
        Stack<(IrExpression Expression, bool Value)> pending = new Stack<(IrExpression, bool)>();
        HashSet<(IrExpression Expression, bool Value)> seen = new HashSet<(IrExpression, bool)>();
        pending.Push((condition, value));

        while (pending.TryPop(out (IrExpression Expression, bool Value) assumption))
        {
            if (!seen.Add(assumption))
                continue;

            if (assumption.Expression is IrLogicalExpression logical && logical.Operation == LogicalOperation.AndAlso == assumption.Value)
            {
                pending.Push((logical.Left, assumption.Value));
                pending.Push((logical.Right, assumption.Value));
                continue;
            }

            if (assumption.Expression is not IrBinaryExpression comparison || !comparison.Operation.IsComparison())
                continue;

            IrExpression operand = comparison.Left;
            IrExpression bound = comparison.Right;
            BinaryOperation operation = assumption.Value ? comparison.Operation : Complement(comparison.Operation);

            if (operand is IrLiteral && bound is not IrLiteral)
            {
                (operand, bound) = (bound, operand);
                operation = IrBooleanReduction.Reverse(operation);
            }

            if (operand.Type == IrType.Bool && bound is IrBoolLiteral boolean && operation is BinaryOperation.Equal or BinaryOperation.NotEqual)
                pending.Push((operand, boolean.Value == (operation == BinaryOperation.Equal)));
            else if (operand.Type.IsIntegral && bound is IrLiteral)
                Constrain(operand, facts.Range(bound).Min, operation, facts);
        }
    }

    private static void Constrain(IrExpression operand, BigInteger bound, BinaryOperation operation, Facts facts)
    {
        if (operand is IrVariableExpression variable)
        {
            IrValueRange current = facts.Range(variable);
            IrValueRange restriction = operation switch
            {
                BinaryOperation.Equal => new IrValueRange(bound, bound),
                BinaryOperation.NotEqual when bound == current.Min => current with { Min = bound + 1 },
                BinaryOperation.NotEqual when bound == current.Max => current with { Max = bound - 1 },
                BinaryOperation.LessThan => current with { Max = bound - 1 },
                BinaryOperation.LessThanOrEqual => current with { Max = bound },
                BinaryOperation.GreaterThan => current with { Min = bound + 1 },
                BinaryOperation.GreaterThanOrEqual => current with { Min = bound },
                _ => current
            };

            facts.Narrow(variable.VariableId, restriction);
            return;
        }

        if (bound.IsZero && operation is BinaryOperation.Equal or BinaryOperation.NotEqual && IrBoundedBitmap.Match(operand) is {} test)
        {
            facts.NarrowResidues(test.Input.VariableId, operation == BinaryOperation.Equal ? ~test.Word : test.Word);
            return;
        }

        if (operation == BinaryOperation.Equal && operand is IrBinaryExpression
            {
                Operation: BinaryOperation.And,
                Left: IrVariableExpression inputBits,
                Right: IrI32Literal mask
            } && ((int)bound & ~mask.Value) == 0)
        {
            // If the sign bit can vary, setting it gives the signed minimum and clearing it gives the maximum.
            facts.Narrow(inputBits.VariableId, new IrValueRange((int)bound | (~mask.Value & int.MinValue), (int)bound | (~mask.Value & int.MaxValue)));
            return;
        }

        // Invert the unsigned subtraction used to fold a pair of bounds. Reject wrap-around input intervals.
        if (!operand.Type.IsUnsignedIntegral || operation is not (BinaryOperation.LessThan or BinaryOperation.LessThanOrEqual))
            return;

        IrType unsigned = operand.Type;
        ulong startBits = 0;

        if (operand is IrBinaryExpression { Operation: BinaryOperation.Subtract, Right: IrLiteral start } subtraction && IrExpressionReducer.Bits(start) is ulong bits)
        {
            startBits = bits;
            operand = subtraction.Left;
        }

        if (operand is IrConversionExpression { Conversion: ConversionKind.Numeric } conversion)
            operand = conversion.Operand;

        if (operand is IrVariableExpression input && input.Type.IsIntegral && input.Type.BitWidth == unsigned.BitWidth)
        {
            BigInteger min = facts.Range(IntegerBits(input.Type, startBits)).Min;
            IrValueRange interval = new IrValueRange(min, (min + bound) - (operation == BinaryOperation.LessThan ? 1 : 0));
            if (interval.Fits(input.Type))
                facts.Narrow(input.VariableId, interval);
        }
    }

    private static BinaryOperation Complement(BinaryOperation operation) => operation switch
    {
        BinaryOperation.Equal => BinaryOperation.NotEqual,
        BinaryOperation.NotEqual => BinaryOperation.Equal,
        BinaryOperation.LessThan => BinaryOperation.GreaterThanOrEqual,
        BinaryOperation.LessThanOrEqual => BinaryOperation.GreaterThan,
        BinaryOperation.GreaterThan => BinaryOperation.LessThanOrEqual,
        BinaryOperation.GreaterThanOrEqual => BinaryOperation.LessThan,
        _ => operation
    };

    private sealed class Facts
    {
        private readonly Dictionary<IrExpression, IrValueRange> _ranges = new Dictionary<IrExpression, IrValueRange>(ReferenceEqualityComparer.Instance);

        private ImmutableDictionary<IrVariableId, ValueFact> _values;

        internal Facts() : this(ImmutableDictionary<IrVariableId, ValueFact>.Empty) {}

        private Facts(ImmutableDictionary<IrVariableId, ValueFact> values)
        {
            _values = values;
        }

        internal bool HasRanges => _values.Count != 0;
        internal Facts Fork() => new Facts(_values);

        // Partial bitmap bounds can select a safe read width. Keep ordinary comparisons on the interval domain unless the bitmap gives an exact value.
        internal IrValueRange? Known(IrVariableId id)
        {
            if (!_values.TryGetValue(id, out ValueFact fact))
                return null;

            return fact.BitmapBounds.IsConstant ? fact.BitmapBounds : fact.Bounds;
        }

        internal IrValueRange BitmapBounds(IrVariableId id) => Get(id).BitmapBounds;

        internal IrValueRange Range(IrExpression expression)
        {
            if (_ranges.TryGetValue(expression, out IrValueRange range))
                return range;

            range = expression is IrVariableExpression read && Known(read.VariableId) is {} known ? known : IrValueRange.Compute(expression, this, static (facts, operand) => facts.Range(operand));
            _ranges.Add(expression, range);
            return range;
        }

        internal void Narrow(IrVariableId id, IrValueRange constraint)
        {
            ValueFact current = Get(id);
            BigInteger minimum = BigInteger.Max(current.Bounds.Min, constraint.Min);
            BigInteger maximum = BigInteger.Min(current.Bounds.Max, constraint.Max);
            IrValueRange intersection = new IrValueRange(minimum, maximum);
            if (intersection != current.Bounds)
                SetNarrowed(id, intersection, current.Residues);
        }

        internal void NarrowResidues(IrVariableId id, ulong residues)
        {
            ValueFact current = Get(id);
            ulong allowed = current.Residues & residues;
            if (allowed != current.Residues)
                SetNarrowed(id, current.Bounds, allowed);
        }

        internal void Set(IrVariableId id, IrValueRange range) => Set(id, new ValueFact(range));

        internal void Forget(ImmutableHashSet<int> assigned)
        {
            if (assigned.Count != 0)
                Update(_values.RemoveRange(_values.Keys.Where(id => assigned.Contains(id.Value))));
        }

        internal void Join(Facts first, Facts? second)
        {
            if (second == null || ReferenceEquals(first._values, second._values))
            {
                Update(first._values);
                return;
            }

            ImmutableDictionary<IrVariableId, ValueFact>.Builder joined = first._values.ToBuilder();

            foreach ((IrVariableId id, ValueFact fact) in first._values)
            {
                if (!second._values.TryGetValue(id, out ValueFact other))
                {
                    joined.Remove(id);
                    continue;
                }

                ValueFact merged = new ValueFact(Hull(fact.Bounds, other.Bounds), Hull(fact.BitmapBounds, other.BitmapBounds), fact.Residues | other.Residues);
                if (merged == Full(id))
                    joined.Remove(id);
                else
                    joined[id] = merged;
            }

            Update(joined.ToImmutable());
        }

        private ValueFact Get(IrVariableId id) => _values.TryGetValue(id, out ValueFact fact) ? fact : Full(id);

        private void Set(IrVariableId id, ValueFact fact) => Update(fact == Full(id) ? _values.Remove(id) : _values.SetItem(id, fact));

        private void SetNarrowed(IrVariableId id, IrValueRange bounds, ulong residues)
        {
            if (residues == 0)
                return;

            IrValueRange narrowed = bounds;

            if (residues != ulong.MaxValue)
            {
                // Align each endpoint's residue with its end of the word, then count to the nearest allowed value.
                ulong fromMin = BitOperations.RotateRight(residues, (int)(bounds.Min & 63));
                ulong fromMax = BitOperations.RotateLeft(residues, 63 - (int)(bounds.Max & 63));
                narrowed = new IrValueRange(bounds.Min + BitOperations.TrailingZeroCount(fromMin), bounds.Max - BitOperations.LeadingZeroCount(fromMax));
            }

            if (narrowed.Min <= narrowed.Max)
                Set(id, new ValueFact(bounds, narrowed, residues));
        }

        private void Update(ImmutableDictionary<IrVariableId, ValueFact> values)
        {
            if (ReferenceEquals(_values, values))
                return;

            _values = values;
            _ranges.Clear();
        }

        private static ValueFact Full(IrVariableId id) => new ValueFact(IrValueRange.Full(id.Type));

        private static IrValueRange Hull(IrValueRange first, IrValueRange second) => new IrValueRange(BigInteger.Min(first.Min, second.Min), BigInteger.Max(first.Max, second.Max));

        private readonly record struct ValueFact(IrValueRange Bounds, IrValueRange BitmapBounds, ulong Residues)
        {
            internal ValueFact(IrValueRange bounds) : this(bounds, bounds, ulong.MaxValue) {}
        }
    }
}