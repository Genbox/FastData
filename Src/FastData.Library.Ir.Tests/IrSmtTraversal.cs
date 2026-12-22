using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Tests;

// Structural queries visit shared nodes once. Certificate cutpoints use ordered loop occurrences.
internal static class IrSmtTraversal
{
    internal static IEnumerable<object> Nodes(IrBlock root, bool expressions = true, HashSet<object>? visited = null)
    {
        visited ??= new HashSet<object>(ReferenceEqualityComparer.Instance);
        Stack<object> pending = new Stack<object>();
        pending.Push(root);

        while (pending.TryPop(out object? node))
        {
            if ((!expressions && node is IrExpression) || !visited.Add(node))
                continue;

            yield return node;

            switch (node)
            {
                case IrBlock block:
                    foreach (IrStatement statement in block.Statements)
                        pending.Push(statement);

                    break;
                case IrAssignmentStatement assignment:
                    pending.Push(assignment.Value);
                    break;
                case IrReturnStatement returned:
                    pending.Push(returned.Value);
                    break;
                case IrIfStatement branch:
                    pending.Push(branch.Condition);
                    pending.Push(branch.IfTrue);
                    if (branch.IfFalse != null)
                        pending.Push(branch.IfFalse);

                    break;
                case IrLoopStatement loop:
                    pending.Push(loop.Condition);
                    pending.Push(loop.Body);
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
                    pending.Push(conversion.Operand);
                    break;
                case IrIndexExpression index:
                    pending.Push(index.Collection);
                    pending.Push(index.Index);
                    break;
                case IrFieldExpression field:
                    pending.Push(field.Receiver);
                    break;
                case IrFunctionCallExpression call:
                    foreach (IrExpression argument in call.Arguments)
                        pending.Push(argument);

                    break;
                case IrExtensionExpression extension:
                    foreach (IrExpression child in extension.Children)
                        pending.Push(child);

                    break;
            }
        }
    }

    // Certificates identify loops by occurrence, including both arms when they share a block.
    internal static IEnumerable<IrLoopStatement> LoopOccurrences(IrBlock block)
    {
        foreach (IrStatement statement in block.Statements)
        {
            if (statement is IrLoopStatement loop)
            {
                yield return loop;

                foreach (IrLoopStatement child in LoopOccurrences(loop.Body))
                    yield return child;
            }
            else if (statement is IrIfStatement branch)
            {
                foreach (IrLoopStatement child in LoopOccurrences(branch.IfTrue))
                    yield return child;

                if (branch.IfFalse != null)
                {
                    foreach (IrLoopStatement child in LoopOccurrences(branch.IfFalse))
                        yield return child;
                }
            }
        }
    }

    internal static bool ContainsLoop(IrBlock block) => Nodes(block, false).Any(node => node is IrLoopStatement);
    internal static bool ContainsReturn(IrBlock block) => Nodes(block, false).Any(node => node is IrReturnStatement);
    internal static HashSet<int> Writes(IrBlock block) => Nodes(block, false).OfType<IrAssignmentStatement>().Select(assignment => assignment.VariableId.Value).ToHashSet();

    internal static HashSet<int> ReferencedVariables(IrFunction function)
    {
        HashSet<int> variables = new HashSet<int>();

        foreach (object node in Nodes(function.Body))
        {
            if (node is IrAssignmentStatement assignment)
                variables.Add(assignment.VariableId.Value);
            else if (node is IrVariableExpression variable)
                variables.Add(variable.VariableId.Value);
        }

        return variables;
    }
}