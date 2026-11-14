using System.Globalization;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

internal sealed class IrFunctionOptimizer
{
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

    internal IrFunction Optimize()
    {
        IrBlock body = Block(_source.Body);
        if (ReferenceEquals(body, _source.Body) && _locals.Count == _source.Locals.Count) return _source;
        return new IrFunction(_source.Name, _source.ReturnType, _source.Parameters, _locals.ToArray(), body);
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
                        if (selected != null) result.AddRange(Block(selected).Statements);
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
                    if (condition is IrBoolLiteral { Value: false }) break;
                    List<IrStatement> test = new List<IrStatement>();
                    IrExpression prepared = Prepare(condition, test);
                    IrBlock body = Block(loop.Body);

                    if (test.Count == 0) result.Add(new IrLoopStatement(prepared, body));
                    else
                    {
                        // Recompute condition temporaries on every test, including after continue.
                        test.Add(If(IrExpressionReducer.Negate(prepared), new IrBreakStatement()));
                        test.AddRange(body.Statements);
                        result.Add(new IrLoopStatement(Bool(true), new IrBlock(test.ToArray())));
                    }

                    break;
                }
                default: result.Add(statement); break;
            }

            if (result.Count > 0 && result[^1] is IrReturnStatement or IrBreakStatement or IrContinueStatement)
                break;
        }

        return Finish(block, result);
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
            if (unchanged) statements[i] = original;
            else same = false;
        }

        return same ? source : new IrBlock(statements.ToArray());
    }

    private IrExpression? Conditional(IrExpression condition, IrExpression yes, IrExpression no)
    {
        if (ReferenceEquals(yes, no) && _context.Discardable(condition)) return yes;
        if (yes is IrBoolLiteral y) return y.Value ? OrElse(condition, no) : AndAlso(IrExpressionReducer.Negate(condition), no);
        if (no is IrBoolLiteral n) return n.Value ? OrElse(IrExpressionReducer.Negate(condition), yes) : AndAlso(condition, yes);
        return null;
    }

    private IrExpression Prepare(IrExpression root, List<IrStatement> statements)
    {
        if (root is IrLogicalExpression logical) return Logical(logical, statements);

        // No sharing or hoisting around unknown effects, including mutations of memory read by a sibling.
        if (!_context.Reusable(root)) return root;
        Dictionary<IrExpression, int> uses = new Dictionary<IrExpression, int>(ReferenceEqualityComparer.Instance);

        void Count(IrExpression expression)
        {
            if (uses.TryGetValue(expression, out int count))
            {
                uses[expression] = count + 1;
                return;
            }

            uses.Add(expression, 1);

            // Each short-circuit operand is a separate evaluation region.
            if (expression is IrLogicalExpression) return;
            foreach (IrExpression child in IrOptimizationContext.Children(expression)) Count(child);
        }

        Count(root);
        Dictionary<IrExpression, IrExpression> values = new Dictionary<IrExpression, IrExpression>(ReferenceEqualityComparer.Instance);

        IrExpression Rewrite(IrExpression expression)
        {
            if (values.TryGetValue(expression, out IrExpression? cached)) return cached;
            IrExpression value = expression switch
            {
                IrBinaryExpression b => Binary(b.Operation, Rewrite(b.Left), Rewrite(b.Right)),
                IrConversionExpression c => new IrConversionExpression(c.Type, c.Conversion, Rewrite(c.Operand)),
                IrIndexExpression i => Index(Rewrite(i.Collection), Rewrite(i.Index)),
                IrFieldExpression f => Field(Rewrite(f.Receiver), f.FieldId),
                IrFunctionCallExpression c => Call(c.FunctionId, c.Arguments.Select(Rewrite).ToArray()),
                IrLogicalExpression l => Logical(l, statements),
                _ => expression
            };
            value = _context.Intern(value);

            if (uses[expression] > 1 && Weight(expression, SharingWeight) >= SharingWeight)
            {
                IrVariableExpression temporary = Temporary(expression.Type);
                statements.Add(Assign(temporary.VariableId, value));
                value = temporary;
            }

            values.Add(expression, value);
            return value;
        }

        return Rewrite(root);
    }

    // A temporary costs a local and an assignment, so only expressions with at least two operations are shared.
    // Conversions are free and calls always qualify. A parent never weighs less than its children, so skipping
    // a cheap parent cannot hide a child that should have been shared.
    private const int SharingWeight = 2;

    private static int Weight(IrExpression expression, int limit)
    {
        int own = expression switch
        {
            IrLiteral or IrVariableExpression or IrDataExpression or IrConversionExpression => 0,
            IrFunctionCallExpression => limit,
            _ => 1
        };

        foreach (IrExpression child in IrOptimizationContext.Children(expression))
        {
            if (own >= limit) break;
            own += Weight(child, limit - own);
        }

        return own;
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