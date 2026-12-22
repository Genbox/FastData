using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Tests;

// Structural capability checks only. No optimizer facts or input restrictions.
// Every cache belongs to this program and this capability-check invocation.
internal sealed class IrSmtSupport(IrProgram? program)
{
    private readonly Dictionary<IrType, byte> _types = new Dictionary<IrType, byte>(ReferenceEqualityComparer.Instance);

    private bool AllowExternalCalls { get; set; }

    internal bool Type(IrType root)
    {
        Stack<(IrType Type, bool Exit)> pending = new Stack<(IrType, bool)>();
        pending.Push((root, false));

        while (pending.TryPop(out (IrType Type, bool Exit) item))
        {
            if (item.Exit)
            {
                _types[item.Type] = 2;
                continue;
            }

            if (_types.TryGetValue(item.Type, out byte state))
            {
                if (state == 1)
                    return false;

                continue;
            }

            IrType current = item.Type;
            _types.Add(current, 1);
            pending.Push((current, true));

            if (current.Kind == IrTypeKind.Array)
                pending.Push((current.ElementType!, false));
            else if (current.Kind == IrTypeKind.Record)
            {
                if (program == null)
                    return false;

                foreach (IrField field in program.Resolve(current.RecordId!.Value).Fields)
                    pending.Push((field.Type, false));
            }
            else if (current != IrType.Bool && !current.IsIntegral && !current.IsFloatingPoint && current.Kind != IrTypeKind.Char && current != IrType.String)
                return false;
        }

        return true;
    }

    internal bool Expression(IrExpression root) => Expressions([root], null);

    private bool Expressions(IEnumerable<IrExpression> roots, List<IrFunction>? callees)
    {
        HashSet<IrExpression> visited = new HashSet<IrExpression>(ReferenceEqualityComparer.Instance);
        Stack<IrExpression> pending = new Stack<IrExpression>(roots);

        while (pending.TryPop(out IrExpression? expression))
        {
            if (!visited.Add(expression))
                continue;

            switch (expression)
            {
                case IrRecordLiteral record:
                    if (callees != null && program == null)
                        return false;

                    foreach (IrLiteral field in record.Fields)
                        pending.Push(field);

                    break;
                case IrArrayLiteralBase array:
                    if (!Type(array.Type))
                        return false;

                    for (int i = 0; i < array.Count; i++)
                        pending.Push(array.ElementAt(i));

                    break;
                case IrVariableExpression or IrLiteral:
                    if (!Type(expression.Type))
                        return false;

                    break;
                case IrDataExpression data:
                    if (program == null)
                        return false;

                    pending.Push(program.Resolve(data.DataId).Value);
                    break;
                case IrIndexExpression index:
                    pending.Push(index.Collection);
                    pending.Push(index.Index);
                    break;
                case IrFieldExpression field:
                    pending.Push(field.Receiver);
                    break;
                case IrBinaryExpression binary:
                    pending.Push(binary.Left);
                    pending.Push(binary.Right);
                    break;
                case IrLogicalExpression logical:
                    pending.Push(logical.Left);
                    pending.Push(logical.Right);
                    break;
                case IrConversionExpression conversion:
                    if (!IrSmtEncoder.SupportsConversion(conversion))
                        return false;

                    pending.Push(conversion.Operand);
                    break;
                case IrFunctionCallExpression call:
                    if (callees == null || program == null)
                        return false;

                    IrCallable callable = program.ResolveCallable(call.FunctionId);

                    if (callable is IrFunction function)
                        callees.Add(function);
                    else if (!AllowExternalCalls || !Type(callable.Signature.ReturnType))
                        return false;
                    else
                    {
                        foreach (IrType parameter in callable.Signature.Parameters)
                        {
                            if (!Type(parameter))
                                return false;
                        }
                    }

                    foreach (IrExpression argument in call.Arguments)
                        pending.Push(argument);

                    break;
                default:
                    return false;
            }
        }

        return true;
    }

    [SuppressMessage("Usage", "SS004:ElementaryMethodsOfTypeInCollectionNotOverridden", Justification = "Graph discovery and cycle detection track function and block identity with explicit reference comparers.")]
    internal bool Function(IrFunction root, bool allowLoops, bool allowExternalCalls, bool allowRecursiveCalls)
    {
        AllowExternalCalls = allowExternalCalls;
        Dictionary<IrFunction, List<IrFunction>> graph = new Dictionary<IrFunction, List<IrFunction>>(ReferenceEqualityComparer.Instance);
        Stack<IrFunction> pending = new Stack<IrFunction>();
        pending.Push(root);

        while (pending.TryPop(out IrFunction? function))
        {
            if (graph.ContainsKey(function))
                continue;

            if (!Type(function.ReturnType))
                return false;

            foreach (IrVariable variable in function.Parameters.Concat(function.Locals))
            {
                if (!Type(variable.Type))
                    return false;
            }

            List<IrExpression> roots = new List<IrExpression>();
            HashSet<IrBlock> visited = new HashSet<IrBlock>(ReferenceEqualityComparer.Instance);
            Stack<IrBlock> blocks = new Stack<IrBlock>();
            blocks.Push(function.Body);

            while (blocks.TryPop(out IrBlock? block))
            {
                if (!visited.Add(block))
                    continue;

                foreach (IrStatement statement in block.Statements)
                {
                    switch (statement)
                    {
                        case IrAssignmentStatement assignment:
                            roots.Add(assignment.Value);
                            break;
                        case IrReturnStatement returned:
                            roots.Add(returned.Value);
                            break;
                        case IrIfStatement branch:
                            roots.Add(branch.Condition);
                            blocks.Push(branch.IfTrue);
                            if (branch.IfFalse != null)
                                blocks.Push(branch.IfFalse);

                            break;
                        case IrLoopStatement loop when allowLoops:
                            roots.Add(loop.Condition);
                            blocks.Push(loop.Body);
                            break;
                        case IrBreakStatement or IrContinueStatement when allowLoops:
                            break;
                        default:
                            return false;
                    }
                }
            }

            List<IrFunction> callees = new List<IrFunction>();
            if (!Expressions(roots, callees))
                return false;

            graph.Add(function, callees);
            foreach (IrFunction callee in callees)
                pending.Push(callee);
        }

        if (allowRecursiveCalls)
            return true;

        Dictionary<IrFunction, byte> states = new Dictionary<IrFunction, byte>(ReferenceEqualityComparer.Instance);
        Stack<(IrFunction Function, bool Exit)> visits = new Stack<(IrFunction, bool)>();
        visits.Push((root, false));

        while (visits.TryPop(out (IrFunction Function, bool Exit) item))
        {
            if (item.Exit)
            {
                states[item.Function] = 2;
                continue;
            }

            if (states.TryGetValue(item.Function, out byte state))
            {
                if (state == 1)
                    return false;

                continue;
            }

            states.Add(item.Function, 1);
            visits.Push((item.Function, true));
            foreach (IrFunction callee in graph[item.Function])
                visits.Push((callee, false));
        }

        return true;
    }
}