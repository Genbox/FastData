using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

/// <summary>Propagates scalar values and reuses computations already stored in variables.</summary>
internal sealed class IrForwardValues(IrOptimizationContext context, IrExpressionReducer reducer, IrBlockSummaries blocks, int sharingWeight)
{
    internal IrBlock Run(IrBlock body) => RewriteBlock(body, new Facts());

    private IrBlock RewriteBlock(IrBlock block, Facts facts)
    {
        IrStatement[] statements = new IrStatement[block.Statements.Count];
        bool changed = false;

        for (int i = 0; i < statements.Length; i++)
        {
            IrStatement original = block.Statements[i];
            statements[i] = RewriteStatement(original, facts);
            changed |= !ReferenceEquals(statements[i], original);
        }

        return changed ? new IrBlock(statements) : block;
    }

    private IrBlock RewriteNestedBlock(IrBlock block, Facts facts)
    {
        int checkpoint = facts.BeginScope();

        try
        {
            return RewriteBlock(block, facts);
        }
        finally
        {
            facts.EndScope(checkpoint);
        }
    }

    private IrStatement RewriteStatement(IrStatement statement, Facts facts)
    {
        switch (statement)
        {
            case IrAssignmentStatement assignment:
            {
                IrVariableId variable = assignment.VariableId;
                IrExpression value = Rewrite(assignment.Value, facts, out IrExpression propagated);
                facts.InvalidateVariable(variable.Value);

                // Large literals stay in their variable instead of being copied into each read.
                if (value is IrVariableExpression copy ? copy.VariableId != variable : value is IrLiteral and not (IrArrayLiteralBase or IrRecordLiteral or IrStringLiteral or IrNullLiteral))
                    Record(facts, Read(variable), value, variable, value);

                RecordComputation(facts, propagated, variable);
                if (!ReferenceEquals(value, propagated))
                    RecordComputation(facts, value, variable);

                return ReferenceEquals(value, assignment.Value) ? assignment : new IrAssignmentStatement(variable, value);
            }
            case IrReturnStatement exit:
            {
                IrExpression value = Rewrite(exit.Value, facts, out _);
                return ReferenceEquals(value, exit.Value) ? exit : new IrReturnStatement(value);
            }
            case IrIfStatement branch:
            {
                IrExpression condition = Rewrite(branch.Condition, facts, out _);
                IrBlock yes = RewriteNestedBlock(branch.IfTrue, facts);
                IrBlock? no = branch.IfFalse == null ? null : RewriteNestedBlock(branch.IfFalse, facts);
                InvalidateBlockFacts(facts, branch.IfTrue, branch.IfFalse);
                return ReferenceEquals(condition, branch.Condition) && ReferenceEquals(yes, branch.IfTrue) && ReferenceEquals(no, branch.IfFalse) ? branch : new IrIfStatement(condition, yes, no);
            }
            case IrLoopStatement loop:
            {
                // The condition and body can also run after any write in an earlier iteration.
                InvalidateBlockFacts(facts, loop.Body);
                IrExpression condition = Rewrite(loop.Condition, facts, out _);
                IrBlock body = RewriteNestedBlock(loop.Body, facts);
                return ReferenceEquals(condition, loop.Condition) && ReferenceEquals(body, loop.Body) ? loop : new IrLoopStatement(condition, body);
            }
            default:
                return statement;
        }
    }

    private IrExpression Rewrite(IrExpression expression, Facts facts, out IrExpression propagated)
    {
        propagated = expression;
        if (facts.IsEmpty)
            return expression;

        Dictionary<IrExpression, IrExpression> memo = new Dictionary<IrExpression, IrExpression>(ReferenceEqualityComparer.Instance);
        propagated = IrVariableUsage.Substitute(expression, node => node is IrVariableExpression ? facts.Replacement(node) : null, memo);
        if (!ReferenceEquals(propagated, expression))
            propagated = reducer.Visit(propagated);

        // Unknown effects may change the state observed by earlier calls.
        if (facts.HasCalls && !context.Reusable(propagated))
            facts.InvalidateCalls();

        if (facts.IsEmpty)
            return propagated;

        memo.Clear();
        return IrVariableUsage.Substitute(propagated, node => node is IrLiteral or IrVariableExpression or IrDataExpression ? null : facts.Replacement(node), memo);
    }

    private void RecordComputation(Facts facts, IrExpression expression, IrVariableId variable)
    {
        if (context.Reusable(expression) && context.Cost.Work(expression) >= sharingWeight)
            Record(facts, expression, Read(variable), variable, expression);
    }

    private void InvalidateBlockFacts(Facts facts, IrBlock first, IrBlock? second = null)
    {
        if (facts.IsEmpty)
            return;

        facts.Invalidate(blocks.Get(first));
        if (second != null && !facts.IsEmpty)
            facts.Invalidate(blocks.Get(second));
    }

    private static void Record(Facts facts, IrExpression key, IrExpression replacement, IrVariableId variable, IrExpression dependency)
    {
        HashSet<int> dependencies = new HashSet<int>();
        bool hasCall = false;
        if (dependency is IrVariableExpression read)
            dependencies.Add(read.VariableId.Value);
        else if (dependency is not IrLiteral)
            hasCall = IrVariableUsage.Reads(dependency, dependencies);

        // A write invalidates the fact whether it changes the stored value or one of its inputs.
        if (!dependencies.Add(variable.Value))
            return;

        facts.Add(key, new Fact(replacement, dependencies, hasCall));
    }

    private sealed class Facts
    {
        private readonly List<(IrExpression Key, Fact? Previous)> _changes = [];
        private readonly Dictionary<IrExpression, Fact> _expressions = new Dictionary<IrExpression, Fact>(IrExpressionComparer.Instance);
        private readonly Dictionary<int, HashSet<IrExpression>> _variables = new Dictionary<int, HashSet<IrExpression>>();
        private HashSet<IrExpression>? _calls;
        private int _scopeDepth;

        internal bool IsEmpty => _expressions.Count == 0;
        internal bool HasCalls => _calls is { Count: > 0 };

        internal IrExpression? Replacement(IrExpression expression) => _expressions.TryGetValue(expression, out Fact? fact) ? fact.Replacement : null;

        internal int BeginScope()
        {
            _scopeDepth++;
            return _changes.Count;
        }

        internal void EndScope(int checkpoint)
        {
            // Reverse the changes to restore both the lookup and its dependency indexes.
            for (int i = _changes.Count - 1; i >= checkpoint; i--)
            {
                (IrExpression key, Fact? previous) = _changes[i];

                if (previous == null)
                    RemoveFact(key, _expressions[key]);
                else
                {
                    _expressions.Add(key, previous);
                    IndexDependencies(key, previous);
                }
            }

            _changes.RemoveRange(checkpoint, _changes.Count - checkpoint);
            _scopeDepth--;
        }

        internal void Add(IrExpression key, Fact fact)
        {
            if (!_expressions.TryAdd(key, fact))
                return;

            IndexDependencies(key, fact);
            if (_scopeDepth != 0)
                _changes.Add((key, null));
        }

        private void IndexDependencies(IrExpression key, Fact fact)
        {
            foreach (int variable in fact.Dependencies)
            {
                if (!_variables.TryGetValue(variable, out HashSet<IrExpression>? dependents))
                {
                    dependents = new HashSet<IrExpression>(ReferenceEqualityComparer.Instance);
                    _variables.Add(variable, dependents);
                }

                dependents.Add(key);
            }

            if (fact.HasCall)
                (_calls ??= new HashSet<IrExpression>(ReferenceEqualityComparer.Instance)).Add(key);
        }

        internal void InvalidateVariable(int variable)
        {
            if (!_variables.Remove(variable, out HashSet<IrExpression>? dependents))
                return;

            foreach (IrExpression key in dependents)
                Remove(key);
        }

        internal void Invalidate(IrBlockSummaries.Summary block)
        {
            if (block.Writes.Count <= _variables.Count)
            {
                foreach (int variable in block.Writes)
                    InvalidateVariable(variable);
            }
            else
            {
                List<int>? affected = null;

                foreach (int variable in _variables.Keys)
                {
                    if (block.Writes.Contains(variable))
                        (affected ??= new List<int>()).Add(variable);
                }

                if (affected != null)
                {
                    foreach (int variable in affected)
                        InvalidateVariable(variable);
                }
            }

            if (block.HasUnknownEffects)
                InvalidateCalls();
        }

        internal void InvalidateCalls()
        {
            if (_calls == null)
                return;

            HashSet<IrExpression> calls = _calls;
            _calls = null;
            foreach (IrExpression key in calls)
                Remove(key);
        }

        private void Remove(IrExpression key)
        {
            Fact fact = _expressions[key];
            RemoveFact(key, fact);
            if (_scopeDepth != 0)
                _changes.Add((key, fact));
        }

        private void RemoveFact(IrExpression key, Fact fact)
        {
            _expressions.Remove(key);
            if (fact.HasCall)
                _calls?.Remove(key);

            foreach (int variable in fact.Dependencies)
            {
                if (!_variables.TryGetValue(variable, out HashSet<IrExpression>? dependents))
                    continue;

                dependents.Remove(key);
                if (dependents.Count == 0)
                    _variables.Remove(variable);
            }
        }
    }

    private sealed record Fact(IrExpression Replacement, IReadOnlySet<int> Dependencies, bool HasCall);
}