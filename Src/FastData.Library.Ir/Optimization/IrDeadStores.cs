using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Optimization;

/// <summary>Removes local stores whose values never reach an observable read.</summary>
/// <remarks>Resolves reaching definitions through joins and preserves parameter stores, effects, and traps.</remarks>
internal sealed class IrDeadStores(IrOptimizationContext context, IrBlockSummaries blocks, int parameterCount)
{
    private readonly Dictionary<IrExpression, int[]> _reads = new Dictionary<IrExpression, int[]>(ReferenceEqualityComparer.Instance);
    private readonly Stack<Statement> _liveStatements = new Stack<Statement>();
    private readonly Stack<(Join Join, int Variable)> _liveInputs = new Stack<(Join Join, int Variable)>();

    internal IrBlock Run(IrBlock block)
    {
        Block body = Build(block, new State(ImmutableDictionary<int, IDefinition>.Empty), null, null, out _);
        ResolveReads();
        return Rewrite(body);
    }

    private Block Build(IrBlock source, State? state, Statement? owner, (Join Break, Join Continue)? loopTargets, out State? exit)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        List<Statement> statements = new List<Statement>(source.Statements.Count);

        foreach (IrStatement original in source.Statements)
        {
            if (state == null)
                break;

            Statement statement = new Statement(original, owner);
            statements.Add(statement);

            switch (original)
            {
                case IrAssignmentStatement assignment:
                {
                    int variable = assignment.VariableId.Value;
                    if (assignment.Value is IrVariableExpression self && self.VariableId == assignment.VariableId)
                        break;

                    BindReads(statement, assignment.Value, state.Definitions);
                    state = state.Define(variable, statement);
                    if (variable < parameterCount || !context.Discardable(assignment.Value))
                        Keep(statement);

                    break;
                }
                case IrReturnStatement result:
                    BindReads(statement, result.Value, state.Definitions);
                    Keep(statement);
                    state = null;
                    break;
                case IrBreakStatement:
                    Keep(statement);
                    loopTargets?.Break.AddChanges(state);
                    state = null;
                    break;
                case IrContinueStatement:
                    Keep(statement);
                    loopTargets?.Continue.AddChanges(state);
                    state = null;
                    break;
                case IrIfStatement branch:
                {
                    BindReads(statement, branch.Condition, state.Definitions);
                    if (!context.Discardable(branch.Condition))
                        Keep(statement);

                    statement.Body = Build(branch.IfTrue, state, statement, loopTargets, out State? trueExit);
                    State? falseExit = state;
                    if (branch.IfFalse != null)
                        statement.Otherwise = Build(branch.IfFalse, state, statement, loopTargets, out falseExit);

                    state = MergeBranches(branch, state, trueExit, falseExit);
                    break;
                }
                case IrLoopStatement loop:
                {
                    IReadOnlySet<int> writes = blocks.Get(loop.Body).Writes;
                    Join reentry = new Join(state.Definitions);
                    ImmutableDictionary<int, IDefinition> head = ApplyJoin(state.Definitions, writes, reentry);
                    Join follow = new Join(head);
                    BindReads(statement, loop.Condition, head);
                    Keep(statement);

                    State bodyEntry = new State(head, trackLoopChanges: true);
                    statement.Body = Build(loop.Body, bodyEntry, statement, (follow, reentry), out State? bodyExit);
                    reentry.AddChanges(bodyExit);
                    reentry.Complete();
                    follow.Complete();

                    // Unchanged values keep their entry definition, including when this loop is nested in another one.
                    foreach (int variable in reentry.ChangedVariables)
                    {
                        if (!follow.HasChanges(variable))
                            state = state.Define(variable, reentry);
                    }

                    foreach (int variable in follow.ChangedVariables)
                        state = state.Define(variable, follow);

                    break;
                }
                default:
                    Keep(statement);
                    break;
            }
        }

        exit = state;
        return new Block(source, statements);
    }

    private State? MergeBranches(IrIfStatement branch, State entry, State? ifTrue, State? ifFalse)
    {
        if (ifTrue == null)
            return ifFalse;

        if (ifFalse == null || ReferenceEquals(ifTrue, ifFalse))
            return ifTrue;

        ImmutableHashSet<int> writes = blocks.Get(branch.IfTrue).Writes;
        if (branch.IfFalse != null)
            writes = writes.Union(blocks.Get(branch.IfFalse).Writes);

        // Reads of variables outside this set use the incoming definition directly.
        Join? join = null;
        State state = entry;
        foreach (int variable in writes)
        {
            IDefinition? left = ifTrue.Definitions.GetValueOrDefault(variable);
            IDefinition? right = ifFalse.Definitions.GetValueOrDefault(variable);
            if (ReferenceEquals(left, right))
            {
                if (left != null)
                    state = state.Define(variable, left);

                continue;
            }

            join ??= new Join();
            join.Add(variable, left);
            join.Add(variable, right);
            state = state.Define(variable, join);
        }

        return state;
    }

    private static ImmutableDictionary<int, IDefinition> ApplyJoin(ImmutableDictionary<int, IDefinition> state, IReadOnlySet<int> writes, Join join)
    {
        if (writes.Count == 0)
            return state;

        ImmutableDictionary<int, IDefinition>.Builder result = state.ToBuilder();
        foreach (int variable in writes)
            result[variable] = join;

        return result.ToImmutable();
    }

    private void BindReads(Statement statement, IrExpression expression, ImmutableDictionary<int, IDefinition> state)
    {
        if (!_reads.TryGetValue(expression, out int[]? variables))
        {
            HashSet<int> reads = new HashSet<int>();
            IrVariableUsage.Reads(expression, reads);
            variables = new int[reads.Count];
            reads.CopyTo(variables);
            _reads.Add(expression, variables);
        }

        if (variables.Length == 0)
            return;

        Read[] inputs = new Read[variables.Length];
        for (int i = 0; i < inputs.Length; i++)
            inputs[i] = new Read(variables[i], state.GetValueOrDefault(variables[i]));

        statement.Inputs = inputs;
    }

    private void Keep(Statement statement)
    {
        if (statement.Kept)
            return;

        statement.Kept = true;
        _liveStatements.Push(statement);
    }

    private void ResolveReads()
    {
        while (_liveStatements.Count > 0 || _liveInputs.Count > 0)
        {
            while (_liveStatements.TryPop(out Statement? statement))
            {
                if (statement.Owner != null)
                    Keep(statement.Owner);

                foreach (Read read in statement.Inputs)
                    read.Definition?.Require(read.Variable, this);
            }

            while (_liveInputs.TryPop(out (Join Join, int Variable) input))
                input.Join.Resolve(input.Variable, this);
        }
    }

    private static IrBlock Rewrite(Block block)
    {
        List<IrStatement> statements = new List<IrStatement>(block.Statements.Count);
        bool changed = block.Statements.Count != block.Source.Statements.Count;

        foreach (Statement statement in block.Statements)
        {
            if (!statement.Kept)
            {
                changed = true;
                continue;
            }

            IrStatement result = statement.Source;
            if (result is IrIfStatement branch)
            {
                IrBlock ifTrue = Rewrite(statement.Body!);
                IrBlock? ifFalse = statement.Otherwise == null ? null : Rewrite(statement.Otherwise);
                if (ifFalse is { Statements.Count: 0 })
                    ifFalse = null;

                if (!ReferenceEquals(ifTrue, branch.IfTrue) || !ReferenceEquals(ifFalse, branch.IfFalse))
                    result = new IrIfStatement(branch.Condition, ifTrue, ifFalse);
            }
            else if (result is IrLoopStatement loop)
            {
                IrBlock body = Rewrite(statement.Body!);
                if (!ReferenceEquals(body, loop.Body))
                    result = new IrLoopStatement(loop.Condition, body);
            }

            statements.Add(result);
            changed |= !ReferenceEquals(result, statement.Source);
        }

        return changed ? new IrBlock(statements.ToArray()) : block.Source;
    }

    private sealed record Block(IrBlock Source, List<Statement> Statements);

    private readonly record struct Read(int Variable, IDefinition? Definition);

    private sealed class State(ImmutableDictionary<int, IDefinition> definitions, bool trackLoopChanges = false, DeltaNode? loopChanges = null)
    {
        internal ImmutableDictionary<int, IDefinition> Definitions => definitions;
        internal DeltaNode? LoopChanges => loopChanges;

        internal State Define(int variable, IDefinition definition)
        {
            ImmutableDictionary<int, IDefinition> updated = definitions.SetItem(variable, definition);
            if (ReferenceEquals(updated, definitions))
                return this;

            DeltaNode? changes = trackLoopChanges ? DeltaNode.Set(loopChanges, variable, definition) : null;
            return new State(updated, trackLoopChanges, changes);
        }
    }

    // An immutable radix tree lets a join visit shared changes from different paths only once.
    private abstract class DeltaNode(int representative)
    {
        internal int Representative => representative;
        internal abstract uint SplitBit { get; }

        internal static DeltaNode Set(DeltaNode? root, int variable, IDefinition definition)
        {
            if (root == null)
                return new DeltaLeaf(variable, definition);

            uint difference = unchecked((uint)(variable ^ root.Representative));
            uint splitBit = difference == 0 ? 0 : 1U << BitOperations.Log2(difference);
            if (splitBit > root.SplitBit)
            {
                DeltaLeaf leaf = new DeltaLeaf(variable, definition);
                // The new key differs above this subtree's split, so the whole subtree stays shared.
                return HasBit(variable, splitBit) ? new DeltaBranch(splitBit, root, leaf) : new DeltaBranch(splitBit, leaf, root);
            }

            if (root is not DeltaBranch branch)
                return new DeltaLeaf(variable, definition);

            return HasBit(variable, branch.SplitBit) ? new DeltaBranch(branch.SplitBit, branch.Zero, Set(branch.One, variable, definition)) : new DeltaBranch(branch.SplitBit, Set(branch.Zero, variable, definition), branch.One);
        }

        private static bool HasBit(int variable, uint bit) => (unchecked((uint)variable) & bit) != 0;
    }

    private sealed class DeltaLeaf(int variable, IDefinition definition) : DeltaNode(variable)
    {
        internal IDefinition Definition => definition;
        internal override uint SplitBit => 0;
    }

    private sealed class DeltaBranch(uint splitBit, DeltaNode zero, DeltaNode one) : DeltaNode(zero.Representative)
    {
        internal override uint SplitBit => splitBit;
        internal DeltaNode Zero => zero;
        internal DeltaNode One => one;
    }

    private interface IDefinition
    {
        void Require(int variable, IrDeadStores analysis);
    }

    private sealed class Statement(IrStatement source, Statement? owner) : IDefinition
    {
        internal IrStatement Source => source;
        internal Statement? Owner => owner;
        internal bool Kept { get; set; }
        internal Read[] Inputs { get; set; } = [];
        internal Block? Body { get; set; }
        internal Block? Otherwise { get; set; }

        void IDefinition.Require(int variable, IrDeadStores analysis) => analysis.Keep(this);
    }

    private sealed class Join(ImmutableDictionary<int, IDefinition>? defaults = null) : IDefinition
    {
        private HashSet<int>? _incoming;
        private HashSet<DeltaNode>? _recordedChanges;
        private readonly Dictionary<int, HashSet<IDefinition>> _changes = new Dictionary<int, HashSet<IDefinition>>();

        internal IEnumerable<int> ChangedVariables => _changes.Keys;
        internal bool HasChanges(int variable) => _changes.ContainsKey(variable);

        internal void AddChanges(State? state)
        {
            if (state?.LoopChanges is {} changes)
                AddDelta(changes);
        }

        internal void Complete() => _recordedChanges = null;

        [SuppressMessage("Usage", "SS004:ElementaryMethodsOfTypeInCollectionNotOverridden", Justification = "Shared delta nodes are visited by reference.")]
        private void AddDelta(DeltaNode delta)
        {
            _recordedChanges ??= new HashSet<DeltaNode>(ReferenceEqualityComparer.Instance);
            if (!_recordedChanges.Add(delta))
                return;

            if (delta is DeltaBranch branch)
            {
                AddDelta(branch.Zero);
                AddDelta(branch.One);
                return;
            }

            DeltaLeaf leaf = (DeltaLeaf)delta;
            Add(leaf.Representative, leaf.Definition);
        }

        internal void Add(int variable, IDefinition? definition)
        {
            if (definition == null || ReferenceEquals(definition, this) || ReferenceEquals(definition, defaults?.GetValueOrDefault(variable)))
                return;

            if (!_changes.TryGetValue(variable, out HashSet<IDefinition>? definitions))
            {
                definitions = new HashSet<IDefinition>(ReferenceEqualityComparer.Instance);
                _changes.Add(variable, definitions);
            }

            definitions.Add(definition);
        }

        internal void Resolve(int variable, IrDeadStores analysis)
        {
            defaults?.GetValueOrDefault(variable)?.Require(variable, analysis);
            if (_changes.TryGetValue(variable, out HashSet<IDefinition>? definitions))
            {
                foreach (IDefinition definition in definitions)
                    definition.Require(variable, analysis);
            }
        }

        void IDefinition.Require(int variable, IrDeadStores analysis)
        {
            if ((_incoming ??= new HashSet<int>()).Add(variable))
                analysis._liveInputs.Push((this, variable));
        }
    }
}