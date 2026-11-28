using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

// All native terms are owned by the enclosing verification context.
#pragma warning disable IDISP001, IDISP003, IDISP004

internal sealed class IrSmtLoopLemmas(Context context, IrSmtEncoder inputs, IReadOnlyDictionary<Expr, Expr> definitions)
{
    private readonly Dictionary<string, List<Snapshot>> _source = new Dictionary<string, List<Snapshot>>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _positions = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly List<BoolExpr> _proved = new List<BoolExpr>();
    private readonly Dictionary<BoolExpr, int> _failed = new Dictionary<BoolExpr, int>();
    private readonly Dictionary<string, List<Snapshot>> _assignments = new Dictionary<string, List<Snapshot>>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _assignmentPositions = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Snapshot>> _calls = new Dictionary<string, List<Snapshot>>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _callPositions = new Dictionary<string, int>(StringComparer.Ordinal);

    internal int ProvedCount => _proved.Count;
    internal int Attempts { get; private set; }

    internal void Observe(IrFunction function, IrLoopStatement loop, BoolExpr path, Expr[] variables, Expr effects, bool source, string scope)
    {
        SortedSet<int> counters = new SortedSet<int>();
        void Scan(IrBlock block)
        {
            foreach (IrStatement statement in block.Statements)
            {
                if (statement is IrAssignmentStatement assignment && assignment.VariableId.Value >= function.Parameters.Count
                    && assignment.Value is IrBinaryExpression { Operation: BinaryOperation.Add, Left: IrVariableExpression read, Right: IrU32Literal { Value: 1 } }
                    && read.VariableId == assignment.VariableId)
                    counters.Add(assignment.VariableId.Value);
                else if (statement is IrIfStatement branch)
                {
                    Scan(branch.IfTrue);
                    if (branch.IfFalse != null)
                        Scan(branch.IfFalse);
                }
            }
        }
        Scan(loop.Body);
        if (counters.Count == 0)
            return;

        // This is only a candidate-selection heuristic. No correspondence,
        // equality or invariant is assumed from names, IDs or encounter order.
        string key = scope + ":" + string.Join(',', counters);
        if (source)
        {
            if (!_source.TryGetValue(key, out List<Snapshot>? states))
            {
                states = new List<Snapshot>();
                _source.Add(key, states);
            }

            states.Add(new Snapshot(path, variables, effects));
            return;
        }

        int position = _positions.GetValueOrDefault(key);
        _positions[key] = position + 1;
        if (!_source.TryGetValue(key, out List<Snapshot>? candidates) || position >= candidates.Count)
            return;

        Snapshot before = candidates[position];
        Learn(context.MkEq(before.Path, path));
        BoolExpr both = context.MkAnd(before.Path, path);
        for (int index = 0; index < function.Parameters.Count; index++)
        {
            if (!before.Variables[index].Equals(variables[index]) && before.Variables[index].Sort.Equals(variables[index].Sort))
                Learn(context.MkImplies(both, context.MkEq(before.Variables[index], variables[index])));
        }

        if (!before.Effects.Equals(effects))
            Learn(context.MkImplies(both, context.MkEq(before.Effects, effects)));
    }

    internal (BoolExpr Path, Expr Value, Expr Effects) Assignment(string function, int variable, BoolExpr path, Expr value, Expr effects, bool source)
    {
        Snapshot? before = Match(_assignments, _assignmentPositions, function + ":" + variable, new Snapshot(path, [value], effects), source);
        if (before == null || !before.Variables[0].Sort.Equals(value.Sort)
            || (before.Path.Equals(path) && before.Variables[0].Equals(value) && before.Effects.Equals(effects)))
            return (path, value, effects);

        BoolExpr alignedPath = Learn(context.MkEq(before.Path, path)) ? before.Path : path;
        Expr aligned = Learn(context.MkImplies(path, context.MkEq(before.Variables[0], value))) ? before.Variables[0] : value;
        Expr history = Learn(context.MkImplies(path, context.MkEq(before.Effects, effects))) ? before.Effects : effects;
        // The current state is observed only under path. Its replacement has
        // been proved equal there; no equality is assumed outside that guard.
        return (alignedPath, aligned, history);
    }

    internal (IReadOnlyList<Expr> Arguments, Expr Effects) Call(string function, IrFunctionId id, BoolExpr path, IReadOnlyList<Expr> arguments, Expr effects, bool source)
    {
        if (path.IsFalse)
            return (arguments, effects);

        Snapshot? before = Match(_calls, _callPositions, function + ":" + id.Value, new Snapshot(path, arguments.ToArray(), effects), source);
        if (before == null || before.Variables.Length != arguments.Count
            || (before.Path.Equals(path) && before.Effects.Equals(effects) && before.Variables.SequenceEqual(arguments)))
            return (arguments, effects);

        Expr[] aligned = arguments.ToArray();
        for (int index = 0; index < aligned.Length; index++)
        {
            if (before.Variables[index].Sort.Equals(aligned[index].Sort)
                && Learn(context.MkImplies(path, context.MkEq(before.Variables[index], aligned[index]))))
                aligned[index] = before.Variables[index];
        }
        Expr history = Learn(context.MkImplies(path, context.MkEq(before.Effects, effects))) ? before.Effects : effects;
        return (aligned, history);
    }

    private static Snapshot? Match(Dictionary<string, List<Snapshot>> states, Dictionary<string, int> positions, string key, Snapshot current, bool source)
    {
        if (source)
        {
            if (!states.TryGetValue(key, out List<Snapshot>? snapshots))
            {
                snapshots = new List<Snapshot>();
                states.Add(key, snapshots);
            }

            snapshots.Add(current);
            return null;
        }

        int position = positions.GetValueOrDefault(key);
        positions[key] = position + 1;
        return states.TryGetValue(key, out List<Snapshot>? candidates) && position < candidates.Count ? candidates[position] : null;
    }

    private bool Learn(BoolExpr lemma)
    {
        lemma = (BoolExpr)lemma.Simplify();
        if (lemma.IsTrue || _proved.Contains(lemma))
            return true;

        if (_failed.TryGetValue(lemma, out int revision) && revision == _proved.Count)
            return false;

        Attempts++;
        using Solver solver = IrSmtSolver.Create(context, 100);
        solver.Assert(_proved.ToArray());
        solver.Assert(context.MkNot(lemma));
        HashSet<Expr> visited = new HashSet<Expr>();
        Stack<Expr> pending = new Stack<Expr>(_proved.Cast<Expr>().Append(lemma));
        while (pending.TryPop(out Expr? expression))
        {
            if (!visited.Add(expression))
                continue;

            if (definitions.TryGetValue(expression, out Expr? definition))
            {
                solver.Assert(context.MkEq(expression, definition));
                pending.Push(definition);
            }
            else if (expression.IsApp)
            {
                foreach (Expr child in expression.Args)
                    pending.Push(child);
            }
        }

        // Definitions and earlier discharged lemmas are the only premises.
        // SAT/UNKNOWN add nothing; a bad rewrite cannot manufacture alignment.
        if (!IrSmtQueryAbstraction.TryProve(context, [context.MkNot(lemma)], 500, definitions, refinement: IrSmtRefinement.Coarse) && solver.Check() != Status.UNSATISFIABLE)
        {
            _failed[lemma] = _proved.Count;
            return false;
        }

        _proved.Add(lemma);
        inputs.Assumptions.Add(lemma);
        return true;
    }

    private sealed record Snapshot(BoolExpr Path, Expr[] Variables, Expr Effects);
}