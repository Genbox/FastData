using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

internal sealed class IrFunctionOptimizer
{
    // A temporary costs a local and an assignment, so only expressions with at least two operations are shared.
    // Conversions are free and calls always qualify. A parent never weighs less than its children, so skipping
    // a cheap parent cannot hide a child that should have been shared.
    private const int SharingWeight = 2;

    // Propagation, reuse, hoisting and dead stores feed each other, so they repeat a few times or until nothing changes.
    private const int MaxPasses = 4;
    private readonly IrOptimizationContext _context;
    private readonly List<IrVariable> _locals;
    private readonly IrExpressionReducer _reducer;
    private readonly IrFunction _source;

    internal IrFunctionOptimizer(IrOptimizationContext context, IrFunction source)
    {
        _context = context;
        _reducer = new IrExpressionReducer(context);
        _source = source;
        _locals = source.Locals.ToList();
    }

    internal IrFunction Optimize(bool denseRankTable = false, bool packedStringScan = false)
    {
        IrBlockSummaries blocks = new IrBlockSummaries(_context);
        IrForwardValues forward = new IrForwardValues(_context, _reducer, blocks, SharingWeight);
        IrRangePropagation ranges = new IrRangePropagation(_context, blocks);
        IrLoopInvariants invariants = new IrLoopInvariants(_context, blocks, SharingWeight, Temporary);
        IrDeadStores dead = new IrDeadStores(_context, blocks, _source.Parameters.Count);
        IrBlock body = _source.Body;
        if (denseRankTable)
            body = IrDenseRankTable.Rewrite(body, _context, Temporary);

        if (_context.Options.ConditionalLookup != null)
            body = IrAffineReturnMap.Rewrite(_source, body);

        if (_context.Options.FuseAdjacentReturns)
            body = IrAdjacentReturnFusion.Rewrite(body);

        if (_context.Options.BitmapTrailingZeroCount is {} trailingZeroCount)
            body = IrBitmapCursor.Rewrite(body, _context, trailingZeroCount, Temporary);

        if (_context.Options.SerialHashReads is {} reads)
            body = IrSerialHashLoop.Rewrite(body, reads, Temporary);

        if (_context.Encoding == IrTextEncoding.Utf8 && _context.Options.ShortAsciiPrefixBuiltins is {} prefix)
            body = IrShortAsciiPrefix.Rewrite(body, prefix, _reducer, Temporary);

        // Each pass can expose work for the others, e.g. a propagated constant folds a branch and a reused value becomes a copy.
        for (int pass = 0; pass < MaxPasses; pass++)
        {
            IrBlock next = dead.Run(invariants.Run(ranges.Run(forward.Run(Block(body)))));
            if (ReferenceEquals(next, body))
                break;

            body = next;
        }

        if (packedStringScan && _context.Options.PackedStringScan is {} readsForScan)
            body = IrPackedStringScan.Rewrite(body, _context, blocks, readsForScan, _reducer, Temporary);

        body = CompactTemporaries(body);
        if (ReferenceEquals(body, _source.Body) && _locals.Count == _source.Locals.Count)
            return _source;

        return new IrFunction(_source.Name, _source.ReturnType, _source.Parameters, _locals.ToArray(), body);
    }

    // Drops temporaries that nothing reads or assigns any more and renumbers the rest. The source's variables keep their IDs.
    private IrBlock CompactTemporaries(IrBlock body)
    {
        int first = _source.Parameters.Count + _source.Locals.Count;
        int temporaries = _locals.Count - _source.Locals.Count;
        if (temporaries == 0)
            return body;

        HashSet<int> used = new HashSet<int>();
        IrVariableUsage.Mentioned(body, used);
        int[] map = new int[temporaries];
        List<IrVariable> locals = new List<IrVariable>(_source.Locals);
        bool renumbered = false;

        for (int i = 0; i < temporaries; i++)
        {
            if (!used.Contains(first + i))
            {
                map[i] = -1;
                renumbered = true;
                continue;
            }

            map[i] = _source.Parameters.Count + locals.Count;
            renumbered |= map[i] != first + i;
            locals.Add(new IrVariable("temporary" + locals.Count.ToString(CultureInfo.InvariantCulture), _locals[_source.Locals.Count + i].Type));
        }

        if (!renumbered)
            return body;

        _locals.Clear();
        _locals.AddRange(locals);
        return IrVariableUsage.Remap(body, first, map, new Dictionary<IrExpression, IrExpression>(ReferenceEqualityComparer.Instance));
    }

    private IrVariableExpression Temporary(IrType type)
    {
        IrVariableId id = new IrVariableId(_source.Parameters.Count + _locals.Count, type);
        _locals.Add(new IrVariable("temporary" + _locals.Count.ToString(CultureInfo.InvariantCulture), type));
        return Read(id);
    }

    private IrBlock Block(IrBlock block)
    {
        List<IrStatement> result = new List<IrStatement>();

        foreach (IrStatement statement in block.Statements)
        {
            switch (statement)
            {
                case IrAssignmentStatement assignment:
                    result.Add(Assign(assignment.VariableId, Prepare(_reducer.Visit(assignment.Value), result)));
                    break;
                case IrReturnStatement value:
                    result.Add(Return(Prepare(_reducer.Visit(value.Value), result)));
                    return Finish(block, result);
                case IrBreakStatement or IrContinueStatement:
                    result.Add(statement);
                    return Finish(block, result);
                case IrIfStatement branch:
                {
                    IrExpression condition = _reducer.Visit(branch.Condition);

                    if (condition is IrBoolLiteral constant)
                    {
                        IrBlock? selected = constant.Value ? branch.IfTrue : branch.IfFalse;
                        if (selected != null)
                            result.AddRange(Block(selected).Statements);

                        break;
                    }

                    IrBlock yes = Block(branch.IfTrue);
                    IrBlock? no = branch.IfFalse == null ? null : Block(branch.IfFalse);

                    if (yes.Statements.Count == 1 && yes.Statements[0] is IrReturnStatement yr
                                                  && no?.Statements.Count == 1 && no.Statements[0] is IrReturnStatement nr)
                    {
                        IrExpression y = _reducer.Visit(yr.Value);
                        IrExpression n = _reducer.Visit(nr.Value);
                        IrExpression? value = Conditional(condition, y, n);

                        if (value != null)
                        {
                            result.Add(Return(Prepare(_reducer.Visit(value), result)));
                            return Finish(block, result);
                        }
                    }

                    result.Add(new IrIfStatement(Prepare(condition, result), yes, no));
                    break;
                }
                case IrLoopStatement loop:
                {
                    IrExpression condition = _reducer.Visit(loop.Condition);
                    if (condition is IrBoolLiteral { Value: false })
                        break;

                    List<IrStatement> test = new List<IrStatement>();
                    IrExpression prepared = Prepare(condition, test);
                    IrBlock body = Block(loop.Body);

                    if (test.Count == 0)
                        result.Add(new IrLoopStatement(prepared, body));
                    else
                    {
                        // Recompute condition temporaries on every test, including after continue.
                        test.Add(If(IrExpressionReducer.Negate(prepared), new IrBreakStatement()));
                        test.AddRange(body.Statements);
                        result.Add(new IrLoopStatement(Bool(true), new IrBlock(test.ToArray())));
                    }

                    break;
                }
                default:
                    result.Add(statement);
                    break;
            }

            if (result.Count > 0 && (Completion(result[^1]) & Flow.FallThrough) == Flow.None)
                break;
        }

        return Finish(block, result);
    }

    [Flags]
    private enum Flow
    {
        None = 0,
        FallThrough = 1,
        Break = 2
    }

    // Prune unreachable statements before CSE and hoisting can move their reads.
    // A nested loop consumes its own breaks; continue never reaches the next
    // statement in its block. Only a literal true guard excludes a loop exit.
    private static Flow Completion(IrStatement statement) => statement switch
    {
        IrReturnStatement or IrContinueStatement => Flow.None,
        IrBreakStatement => Flow.Break,
        IrIfStatement branch => Completion(branch.IfTrue) | (branch.IfFalse == null ? Flow.FallThrough : Completion(branch.IfFalse)),
        IrLoopStatement loop => loop.Condition is IrBoolLiteral { Value: true } && (Completion(loop.Body) & Flow.Break) == Flow.None ? Flow.None : Flow.FallThrough,
        _ => Flow.FallThrough
    };

    private static Flow Completion(IrBlock block)
    {
        Flow flow = Flow.FallThrough;
        foreach (IrStatement statement in block.Statements)
        {
            if ((flow & Flow.FallThrough) == Flow.None)
                break;

            flow = (flow & Flow.Break) | Completion(statement);
        }
        return flow;
    }

    private static IrBlock Finish(IrBlock source, List<IrStatement> statements)
    {
        bool same = statements.Count == source.Statements.Count;

        for (int i = 0; i < statements.Count && i < source.Statements.Count; i++)
        {
            IrStatement original = source.Statements[i];
            bool unchanged = (original, statements[i]) switch
            {
                (IrAssignmentStatement a, IrAssignmentStatement b) => a.VariableId == b.VariableId && ReferenceEquals(a.Value, b.Value),
                (IrReturnStatement a, IrReturnStatement b) => ReferenceEquals(a.Value, b.Value),
                (IrIfStatement a, IrIfStatement b) => ReferenceEquals(a.Condition, b.Condition) && ReferenceEquals(a.IfTrue, b.IfTrue) && ReferenceEquals(a.IfFalse, b.IfFalse),
                (IrLoopStatement a, IrLoopStatement b) => ReferenceEquals(a.Condition, b.Condition) && ReferenceEquals(a.Body, b.Body),
                _ => ReferenceEquals(original, statements[i])
            };

            if (unchanged)
                statements[i] = original;
            else
                same = false;
        }

        return same ? source : new IrBlock(statements.ToArray());
    }

    private IrExpression? Conditional(IrExpression condition, IrExpression yes, IrExpression no)
    {
        if (ReferenceEquals(yes, no) && _context.Discardable(condition))
            return yes;

        if (yes is IrBoolLiteral y)
            return y.Value ? OrElse(condition, no) : AndAlso(IrExpressionReducer.Negate(condition), no);

        if (no is IrBoolLiteral n)
            return n.Value ? OrElse(IrExpressionReducer.Negate(condition), yes) : AndAlso(condition, yes);

        return null;
    }

    private IrExpression Prepare(IrExpression root, List<IrStatement> statements)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();

        if (root is IrLogicalExpression log)
            return Logical(log, statements);

        // No sharing or hoisting around unknown effects, including mutations of memory read by a sibling.
        if (!_context.Reusable(root))
            return root;

        Dictionary<IrExpression, int> uses = new Dictionary<IrExpression, int>(ReferenceEqualityComparer.Instance);

        void Count(IrExpression expression)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();

            if (uses.TryGetValue(expression, out int count))
            {
                uses[expression] = count + 1;
                return;
            }

            uses.Add(expression, 1);

            // Each short-circuit operand is a separate evaluation region.
            if (expression is IrLogicalExpression)
                return;

            foreach (IrExpression child in IrOptimizationContext.Children(expression))
                Count(child);
        }

        Count(root);
        Dictionary<IrExpression, IrExpression> values = new Dictionary<IrExpression, IrExpression>(ReferenceEqualityComparer.Instance);

        // Temporaries run before everything left inline, so a partial (possibly trapping) computation may only be
        // materialized when no partial computation remains inline ahead of it; otherwise the first trap would change.
        bool partialInline = false;

        IrExpression Rewrite(IrExpression expression)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (values.TryGetValue(expression, out IrExpression? cached))
                return cached;

            bool partialBefore = partialInline;
            IrExpression value = expression switch
            {
                IrBinaryExpression b => Binary(b.Operation, Rewrite(b.Left), Rewrite(b.Right)),
                IrConversionExpression c => new IrConversionExpression(c.Type, c.Conversion, Rewrite(c.Operand)),
                IrIndexExpression i => Index(Rewrite(i.Collection), Rewrite(i.Index)),
                IrFieldExpression f => Field(Rewrite(f.Receiver), f.FieldId),
                IrFunctionCallExpression c => Call(c.FunctionId, c.Arguments.Select(Rewrite).ToArray()),
                IrLogicalExpression l => LogicalOperand(l, partialBefore),
                _ => expression
            };

            value = _context.Intern(value);
            bool total = _context.Discardable(expression);

            if (uses[expression] > 1 && _context.Cost.Work(expression) >= SharingWeight && (total || !partialBefore))
            {
                IrVariableExpression temporary = Temporary(expression.Type);
                statements.Add(Assign(temporary.VariableId, value));
                value = temporary;

                // Partial work inside the temporary now runs in its own statement, in order.
                partialInline = partialBefore;
            }
            else if (!total)
                partialInline = true;

            values.Add(expression, value);
            return value;
        }

        // A short-circuit operand that needs statements would hoist them ahead of earlier partial inline work.
        IrExpression LogicalOperand(IrLogicalExpression logical, bool partialBefore)
        {
            List<IrStatement> lowered = new List<IrStatement>();
            int locals = _locals.Count;
            IrExpression result = Logical(logical, lowered);

            if (partialBefore && lowered.Count > 0)
            {
                _locals.RemoveRange(locals, _locals.Count - locals);
                return logical;
            }

            statements.AddRange(lowered);
            return result;
        }

        return Rewrite(root);
    }

    private IrExpression Logical(IrLogicalExpression logical, List<IrStatement> statements)
    {
        IrExpression left = Prepare(logical.Left, statements);
        List<IrStatement> rightStatements = new List<IrStatement>();
        IrExpression right = Prepare(logical.Right, rightStatements);
        if (rightStatements.Count == 0)
            return ReferenceEquals(left, logical.Left) && ReferenceEquals(right, logical.Right) ? logical : new IrLogicalExpression(logical.Operation, left, right);

        IrVariableExpression temporary = Temporary(IrType.Bool);
        statements.Add(Assign(temporary.VariableId, left));
        rightStatements.Add(Assign(temporary.VariableId, right));
        IrExpression condition = logical.Operation == LogicalOperation.AndAlso ? temporary : IrExpressionReducer.Negate(temporary);
        statements.Add(new IrIfStatement(condition, new IrBlock(rightStatements.ToArray())));
        return temporary;
    }
}