using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Tests;

// The union graph covers proof dependencies in both versions, including wrappers.
internal sealed class IrSmtCallGraph
{
    private readonly Dictionary<int, Component> _recursive = new Dictionary<int, Component>();

    internal IrSmtCallGraph(IrProgram? before, IrProgram? after)
    {
        Dictionary<int, IrFunctionId> ids = new Dictionary<int, IrFunctionId>();
        Dictionary<int, HashSet<int>> edges = new Dictionary<int, HashSet<int>>();

        foreach (IrProgram? program in new[] { before, after })
        {
            if (program == null)
                continue;

            for (int i = 0; i < program.Callables.Count; i++)
            {
                if (program.Callables[i] is not IrFunction function)
                    continue;

                ids.TryAdd(i, new IrFunctionId(i, function.ReturnType));

                if (!edges.TryGetValue(i, out HashSet<int>? children))
                {
                    children = new HashSet<int>();
                    edges.Add(i, children);
                }

                Visit(function.Body, expression =>
                {
                    if (expression is IrFunctionCallExpression call && program.ResolveCallable(call.FunctionId) is IrFunction)
                        children.Add(call.FunctionId.Value);
                });
            }
        }

        int next = 0;
        Dictionary<int, int> index = new Dictionary<int, int>();
        Dictionary<int, int> low = new Dictionary<int, int>();
        Stack<int> stack = new Stack<int>();
        HashSet<int> active = new HashSet<int>();

        void Connect(int vertex)
        {
            index.Add(vertex, next);
            low.Add(vertex, next++);
            stack.Push(vertex);
            active.Add(vertex);

            foreach (int child in edges[vertex])
            {
                if (!index.TryGetValue(child, out int childIndex))
                {
                    Connect(child);
                    low[vertex] = Math.Min(low[vertex], low[child]);
                }
                else if (active.Contains(child))
                    low[vertex] = Math.Min(low[vertex], childIndex);
            }

            if (low[vertex] != index[vertex])
                return;

            List<int> members = new List<int>();
            int member;

            do
            {
                member = stack.Pop();
                active.Remove(member);
                members.Add(member);
            } while (member != vertex);

            if (members.Count == 1 && !edges[vertex].Contains(vertex))
                return;

            Component component = new Component(members.Min(), members.Order().Select(value => ids[value]).ToArray());

            foreach (int value in members)
                _recursive.Add(value, component);
        }

        foreach (int vertex in ids.Keys)
        {
            if (!index.ContainsKey(vertex))
                Connect(vertex);
        }
    }

    internal Component? Recursive(IrFunctionId id) => _recursive.GetValueOrDefault(id.Value);

    private static void Visit(IrBlock block, Action<IrExpression> action)
    {
        void Expression(IrExpression expression)
        {
            action(expression);

            switch (expression)
            {
                case IrFunctionCallExpression call:
                    foreach (IrExpression argument in call.Arguments)
                        Expression(argument);

                    break;
                case IrBinaryExpression binary:
                    Expression(binary.Left);
                    Expression(binary.Right);
                    break;
                case IrLogicalExpression logical:
                    Expression(logical.Left);
                    Expression(logical.Right);
                    break;
                case IrConversionExpression conversion:
                    Expression(conversion.Operand);
                    break;
                case IrIndexExpression index:
                    Expression(index.Collection);
                    Expression(index.Index);
                    break;
                case IrFieldExpression field:
                    Expression(field.Receiver);
                    break;
            }
        }

        foreach (IrStatement statement in block.Statements)
        {
            switch (statement)
            {
                case IrAssignmentStatement assignment:
                    Expression(assignment.Value);
                    break;
                case IrReturnStatement exit:
                    Expression(exit.Value);
                    break;
                case IrIfStatement branch:
                    Expression(branch.Condition);
                    Visit(branch.IfTrue, action);
                    if (branch.IfFalse != null)
                        Visit(branch.IfFalse, action);

                    break;
                case IrLoopStatement loop:
                    Expression(loop.Condition);
                    Visit(loop.Body, action);
                    break;
            }
        }
    }

    internal sealed record Component(int Key, IrFunctionId[] Members);
}