using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using static Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Library.Ir.Optimization;

/// <summary>Variable reads, assignments and rewrites shared by the intra-procedural dataflow passes.</summary>
internal static class IrVariableUsage
{
    // Operands of an expression, including those of extension expressions, which the optimizer treats as opaque but whose reads still count.
    internal static IEnumerable<IrExpression> Operands(IrExpression expression) => expression is IrExtensionExpression extension ? extension.Children : IrOptimizationContext.Children(expression);

    /// <summary>Adds every variable read by the expression and reports whether it contains a function call. Visits shared nodes once without recursion.</summary>
    internal static bool Reads(IrExpression root, HashSet<int> result)
    {
        Stack<IrExpression> pending = new Stack<IrExpression>();
        HashSet<IrExpression> seen = new HashSet<IrExpression>(ReferenceEqualityComparer.Instance);
        bool containsCall = false;
        pending.Push(root);

        while (pending.Count > 0)
        {
            IrExpression node = pending.Pop();
            if (!seen.Add(node))
                continue;

            if (node is IrVariableExpression variable)
            {
                result.Add(variable.VariableId.Value);
                continue;
            }

            containsCall |= node is IrFunctionCallExpression;

            foreach (IrExpression child in Operands(node))
                pending.Push(child);
        }

        return containsCall;
    }

    /// <summary>Adds every variable that is read or assigned anywhere in the block.</summary>
    internal static void Mentioned(IrBlock block, HashSet<int> result)
    {
        foreach (IrStatement statement in block.Statements)
        {
            switch (statement)
            {
                case IrAssignmentStatement assignment:
                    result.Add(assignment.VariableId.Value);
                    Reads(assignment.Value, result);
                    break;
                case IrReturnStatement value:
                    Reads(value.Value, result);
                    break;
                case IrIfStatement branch:
                    Reads(branch.Condition, result);
                    Mentioned(branch.IfTrue, result);
                    if (branch.IfFalse != null)
                        Mentioned(branch.IfFalse, result);

                    break;
                case IrLoopStatement loop:
                    Reads(loop.Condition, result);
                    Mentioned(loop.Body, result);
                    break;
            }
        }
    }

    /// <summary>Rebuilds the expression with replacements applied top-down. Nodes without a replacement keep their identity when none of their operands change.</summary>
    internal static IrExpression Substitute(IrExpression expression, Func<IrExpression, IrExpression?> replace, Dictionary<IrExpression, IrExpression> memo)
    {
        if (memo.TryGetValue(expression, out IrExpression? known))
            return known;

        IrExpression result = replace(expression) ?? RewriteChildren(expression, (replace, memo), static (state, child) => Substitute(child, state.replace, state.memo));
        memo.Add(expression, result);
        return result;
    }

    internal static IrExpression RewriteChildren<TState>(IrExpression expression, TState state, Func<TState, IrExpression, IrExpression> visit)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();

        switch (expression)
        {
            case IrBinaryExpression b:
            {
                IrExpression left = visit(state, b.Left);
                IrExpression right = visit(state, b.Right);
                return ReferenceEquals(left, b.Left) && ReferenceEquals(right, b.Right) ? b : Binary(b.Operation, left, right);
            }
            case IrLogicalExpression l:
            {
                IrExpression left = visit(state, l.Left);
                IrExpression right = visit(state, l.Right);
                return ReferenceEquals(left, l.Left) && ReferenceEquals(right, l.Right) ? l : new IrLogicalExpression(l.Operation, left, right);
            }
            case IrConversionExpression c:
            {
                IrExpression operand = visit(state, c.Operand);
                return ReferenceEquals(operand, c.Operand) ? c : new IrConversionExpression(c.Type, c.Conversion, operand);
            }
            case IrIndexExpression i:
            {
                IrExpression collection = visit(state, i.Collection);
                IrExpression index = visit(state, i.Index);
                return ReferenceEquals(collection, i.Collection) && ReferenceEquals(index, i.Index) ? i : Index(collection, index);
            }
            case IrFieldExpression f:
            {
                IrExpression receiver = visit(state, f.Receiver);
                return ReferenceEquals(receiver, f.Receiver) ? f : Field(receiver, f.FieldId);
            }
            case IrFunctionCallExpression call:
            {
                IrExpression[]? arguments = null;

                for (int i = 0; i < call.Arguments.Count; i++)
                {
                    IrExpression argument = visit(state, call.Arguments[i]);
                    if (arguments == null && ReferenceEquals(argument, call.Arguments[i]))
                        continue;

                    if (arguments == null)
                    {
                        arguments = new IrExpression[call.Arguments.Count];

                        for (int j = 0; j < i; j++)
                            arguments[j] = call.Arguments[j];
                    }

                    arguments[i] = argument;
                }

                return arguments == null ? call : Call(call.FunctionId, arguments);
            }
            default:
                return expression;
        }
    }

    /// <summary>Renumbers the variables at or above <paramref name="first" /> through <paramref name="map" />, which is indexed by the old ID minus <paramref name="first" />.</summary>
    internal static IrBlock Remap(IrBlock block, int first, int[] map, Dictionary<IrExpression, IrExpression> memo)
    {
        IrVariableId RemapId(IrVariableId id) => id.Value < first ? id : new IrVariableId(map[id.Value - first], id.Type);

        IrExpression? Replace(IrExpression node)
        {
            if (node is not IrVariableExpression variable)
                return null;

            IrVariableId id = RemapId(variable.VariableId);
            return id == variable.VariableId ? null : Read(id);
        }

        return RewriteBlock(block, expression => Substitute(expression, Replace, memo), RemapId);
    }

    internal static IrBlock RewriteBlock(IrBlock block, Func<IrExpression, IrExpression> visit, Func<IrVariableId, IrVariableId>? remap = null, Func<IrBlock, bool>? skip = null)
    {
        if (skip?.Invoke(block) == true)
            return block;

        IrStatement[] result = new IrStatement[block.Statements.Count];
        bool changed = false;

        for (int i = 0; i < result.Length; i++)
        {
            IrStatement original = block.Statements[i];
            IrStatement statement;

            switch (original)
            {
                case IrAssignmentStatement assignment:
                {
                    IrVariableId id = remap?.Invoke(assignment.VariableId) ?? assignment.VariableId;
                    IrExpression value = visit(assignment.Value);
                    statement = id == assignment.VariableId && ReferenceEquals(value, assignment.Value) ? assignment : new IrAssignmentStatement(id, value);
                    break;
                }
                case IrReturnStatement value:
                {
                    IrExpression expression = visit(value.Value);
                    statement = ReferenceEquals(expression, value.Value) ? value : new IrReturnStatement(expression);
                    break;
                }
                case IrIfStatement branch:
                {
                    IrExpression condition = visit(branch.Condition);
                    IrBlock yes = RewriteBlock(branch.IfTrue, visit, remap, skip);
                    IrBlock? no = branch.IfFalse == null ? null : RewriteBlock(branch.IfFalse, visit, remap, skip);
                    statement = ReferenceEquals(condition, branch.Condition) && ReferenceEquals(yes, branch.IfTrue) && ReferenceEquals(no, branch.IfFalse) ? branch : new IrIfStatement(condition, yes, no);
                    break;
                }
                case IrLoopStatement loop:
                {
                    IrExpression condition = visit(loop.Condition);
                    IrBlock body = RewriteBlock(loop.Body, visit, remap, skip);
                    statement = ReferenceEquals(condition, loop.Condition) && ReferenceEquals(body, loop.Body) ? loop : new IrLoopStatement(condition, body);
                    break;
                }
                default:
                    statement = original;
                    break;
            }

            result[i] = statement;
            changed |= !ReferenceEquals(statement, original);
        }

        return changed ? new IrBlock(result) : block;
    }
}