using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Tests;

// Compute recursion in each actual program. Overlapping recursive components
// share one atomic proof group; alternating acyclic edges never invent recursion.
internal sealed class IrSmtCallGraph
{
    private readonly Dictionary<int, Component> _recursive = new Dictionary<int, Component>();

    internal IrSmtCallGraph(IrSmtCallGraph before, IrSmtCallGraph after)
    {
        List<HashSet<IrFunctionId>> groups = new List<HashSet<IrFunctionId>>();
        foreach (Component component in before._recursive.Values.Concat(after._recursive.Values).Distinct())
        {
            HashSet<IrFunctionId> members = new HashSet<IrFunctionId>(component.Members);
            for (int i = groups.Count - 1; i >= 0; i--)
            {
                if (!groups[i].Overlaps(members))
                    continue;

                members.UnionWith(groups[i]);
                groups.RemoveAt(i);
            }
            groups.Add(members);
        }
        foreach (HashSet<IrFunctionId> members in groups)
        {
            Component component = new Component(members.Min(id => id.Value), members.OrderBy(id => id.Value).ToArray());
            foreach (IrFunctionId id in members)
                _recursive.Add(id.Value, component);
        }
    }

    internal IrSmtCallGraph(IrProgram? program)
    {
        Dictionary<int, IrFunctionId> ids = new Dictionary<int, IrFunctionId>();
        Dictionary<int, HashSet<int>> edges = new Dictionary<int, HashSet<int>>();

        if (program != null)
        {
            for (int i = 0; i < program.Callables.Count; i++)
            {
                if (program.Callables[i] is not IrFunction function)
                    continue;

                ids.Add(i, new IrFunctionId(i, function.ReturnType));
                HashSet<int> children = new HashSet<int>();
                edges.Add(i, children);
                foreach (IrFunctionCallExpression call in IrSmtTraversal.Nodes(function.Body).OfType<IrFunctionCallExpression>())
                {
                    if (program.ResolveCallable(call.FunctionId) is IrFunction)
                        children.Add(call.FunctionId.Value);
                }
            }
        }

        int next = 0;
        Dictionary<int, int> index = new Dictionary<int, int>();
        Dictionary<int, int> low = new Dictionary<int, int>();
        Stack<int> stack = new Stack<int>();
        HashSet<int> active = new HashSet<int>();

        void Enter(int vertex)
        {
            index.Add(vertex, next);
            low.Add(vertex, next++);
            stack.Push(vertex);
            active.Add(vertex);
        }

        void Complete(int vertex)
        {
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
            if (index.ContainsKey(vertex))
                continue;

            // Explicit DFS frames implement the same Tarjan low-link updates,
            // including edges to active ancestors and completed child subtrees.
            Stack<(int Vertex, int[] Children, int Next)> pending = new Stack<(int, int[], int)>();
            Enter(vertex);
            pending.Push((vertex, edges[vertex].ToArray(), 0));
            while (pending.TryPop(out (int Vertex, int[] Children, int Next) frame))
            {
                if (frame.Next == frame.Children.Length)
                {
                    Complete(frame.Vertex);
                    if (pending.TryPeek(out (int Vertex, int[] Children, int Next) parent))
                        low[parent.Vertex] = Math.Min(low[parent.Vertex], low[frame.Vertex]);

                    continue;
                }

                int child = frame.Children[frame.Next];
                pending.Push((frame.Vertex, frame.Children, frame.Next + 1));
                if (!index.TryGetValue(child, out int childIndex))
                {
                    Enter(child);
                    pending.Push((child, edges[child].ToArray(), 0));
                }
                else if (active.Contains(child))
                    low[frame.Vertex] = Math.Min(low[frame.Vertex], childIndex);
            }
        }
    }

    internal Component? Recursive(IrFunctionId id) => _recursive.GetValueOrDefault(id.Value);

    internal sealed record Component(int Key, IrFunctionId[] Members);
}