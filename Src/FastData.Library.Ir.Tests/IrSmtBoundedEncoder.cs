using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

internal sealed class IrSmtBoundedEncoder(
    Context context, IrSmtEncoder inputs, int bound, IrProgram? program = null,
    IrSmtExternalModel? externals = null, bool assumeSourceReadStability = false, IrSmtBoundedState? state = null, bool recordLoopStates = false)
{
    private readonly bool _assumeSourceReadStability = assumeSourceReadStability;
    private readonly int _bound = bound;
    private readonly IrSmtExternalModel? _externals = externals;
    private readonly IrSmtEncoder _inputs = inputs;
    private readonly IrSmtPredicateProver _predicates = new IrSmtPredicateProver(context);
    private readonly IrProgram? _program = program;
    private readonly bool _recordLoopStates = recordLoopStates;
    private readonly IrSmtBoundedState _state = state ?? new IrSmtBoundedState();

    internal IrSmtFunctionEncoder.Outcome Encode(IrFunction function, IReadOnlyList<Expr>? boundArguments = null)
    {
        if (!IrSmtFunctionEncoder.Supports(function, _program, true, _externals != null))
            throw new NotSupportedException("Bounded SMT encoding requires supported, acyclic functions.");

        IrSmtCompositionalVerifier.Validate(function, _program);

        Expr[] arguments = boundArguments?.ToArray() ?? IrSmtFunctionEncoder.Arguments(context, _inputs, function);
        return Execute(function, arguments, context.MkTrue(), _externals?.CreateState().Trace ?? context.MkInt(0));
    }

    private Expr Share(Expr expression)
    {
        expression = expression.Simplify();

        // Keep small terms transparent across CSE temporaries, but cap the tree
        // occurrence count so repeated products cannot expand without bound.
        if (expression.IsConst || Small(expression))
            return expression;

        if (_state.SharedValues.TryGetValue(expression, out Expr? existing))
            return existing;

        Expr value = context.MkFreshConst("value", expression.Sort);
        _state.SharedValues.Add(expression, value);
        _state.Definitions.Add(value, expression);

        // A fresh, acyclic definition is satisfiable for every valuation of the
        // existing symbols. It never assumes a range or an optimizer identity.
        _inputs.Assumptions.Add(context.MkEq(value, expression));
        return value;
    }

    private BoolExpr And(BoolExpr a, BoolExpr b) => (BoolExpr)context.MkAnd(a, b).Simplify();

    private State? WithPath(State state, BoolExpr path)
    {
        if (path.IsFalse)
            return null;

        if (path.Equals(state.Path))
            return state;

        int remaining = 512;

        BoolExpr Expand(BoolExpr expression, int depth)
        {
            if (depth == 0 || --remaining < 0)
                return expression;

            if (_state.Definitions.TryGetValue(expression, out Expr? definition) && definition is BoolExpr boolean)
                return Expand(boolean, depth - 1);

            // Arithmetic predicates stay opaque atoms. Only exact Boolean
            // definitions/connectives are exposed, so Q and !Q can cancel even
            // when control guards were shared through different fresh symbols.
            if (!expression.IsApp || expression.IsConst || expression.Args.Any(child => child is not BoolExpr))
                return expression;

            return (BoolExpr)expression.FuncDecl.Apply(expression.Args.Select(child => Expand((BoolExpr)child, depth)).ToArray());
        }

        path = (BoolExpr)Expand(path, 8).Simplify();
        return path.IsFalse ? null : state with { Path = (BoolExpr)Share(path) };
    }

    private bool Impossible(BoolExpr path)
    {
        if (path.IsTrue)
            return false;

        if (_state.Feasibility.TryGetValue(path, out bool impossible))
            return impossible;

        if (_predicates.ImpossiblePath(path, _state.Definitions))
        {
            _state.Feasibility.Add(path, true);
            return true;
        }

        using Solver solver = IrSmtSolver.CreateSimple(context);
        int domainBits = 0;

        // Only exact definitions in the query dependency cone are needed. Omitting
        // contracts and unrelated facts enlarges the domain, so UNSAT is still a
        // valid theorem, while unrelated nonlinear arithmetic cannot impede it.
        HashSet<Expr> visited = new HashSet<Expr>();
        Stack<Expr> pending = new Stack<Expr>();
        pending.Push(path);

        while (pending.TryPop(out Expr? expression))
        {
            if (!visited.Add(expression))
                continue;

            if (_state.Definitions.TryGetValue(expression, out Expr? definition))
            {
                solver.Assert(context.MkEq(expression, definition));
                pending.Push(definition);
            }
            else if (expression.IsApp)
            {
                if (expression.FuncDecl.DeclKind == Z3_decl_kind.Z3_OP_UNINTERPRETED)
                    domainBits = Math.Min(9, domainBits + (expression.IsConst ? expression switch { BitVecExpr bits => (int)bits.SortSize, BoolExpr => 1, _ => 9 } : 9));

                foreach (Expr child in expression.Args)
                    pending.Push(child);
            }
        }

        IrSmtSolver.Configure(context, solver, domainBits <= 8 ? 1000U : 10U);
        solver.Assert(path);
        bool proven = solver.Check() == Status.UNSATISFIABLE;
        _state.Feasibility.Add(path, proven);
        if (!proven)
            return false;

        // The proof justifies pruning directly. Reasserting the redundant path
        // lemma would keep dead arithmetic live in the final solver problem.
        // Definitions stay exact, and UNKNOWN never permits pruning.
        return true;
    }

    private BoolExpr Predicate(BoolExpr predicate)
    {
        predicate = (BoolExpr)predicate.Simplify();
        if (predicate.IsTrue || predicate.IsFalse)
            return predicate;

        BoolExpr reduced = _predicates.Reduce(predicate);

        if (!reduced.Equals(predicate))
        {
            _inputs.Assumptions.Add(context.MkEq(predicate, reduced));
            predicate = reduced;
            if (predicate.IsTrue || predicate.IsFalse)
                return predicate;
        }

        if (Impossible(predicate))
            return context.MkFalse();

        return Impossible(context.MkNot(predicate)) ? context.MkTrue() : predicate;
    }

    private State? Merge(IReadOnlyList<State> states)
    {
        if (states.Count == 0)
            return null;

        State result = states[0];

        for (int index = 1; index < states.Count; index++)
        {
            State next = states[index];
            Expr[] variables = new Expr[result.Variables.Length];

            for (int variable = 0; variable < variables.Length; variable++)
            {
                variables[variable] = result.Variables[variable].Equals(next.Variables[variable])
                    ? result.Variables[variable]
                    : Share(context.MkITE(next.Path, next.Variables[variable], result.Variables[variable]));
            }

            Expr effects = result.Effects.Equals(next.Effects) ? result.Effects : Share(context.MkITE(next.Path, next.Effects, result.Effects));
            result = new State((BoolExpr)Share(context.MkOr(result.Path, next.Path)), variables, effects);
        }

        return result;
    }

    private IrSmtFunctionEncoder.Outcome Execute(IrFunction function, IReadOnlyList<Expr> arguments, BoolExpr path, Expr initialEffects, IrSmtExternalModel.Region? enclosingRegion = null)
    {
        Expr[] variables = new Expr[function.VariableCount];
        for (int index = 0; index < arguments.Count; index++)
            variables[index] = arguments[index];

        for (int index = arguments.Count; index < variables.Length; index++)
            variables[index] = _inputs.Encode(IrFactory.Default(function.Locals[index - arguments.Count].Type)).Result;

        Expr defaultResult = _inputs.Encode(IrFactory.Default(function.ReturnType)).Result;
        ExecutionFrame frame = new ExecutionFrame(this, context, function, enclosingRegion);
        return frame.Run(variables, defaultResult, path, initialEffects);
    }

    private static bool Small(Expr expression)
    {
        int remaining = 128;
        Stack<Expr> pending = new Stack<Expr>();
        pending.Push(expression);

        while (pending.TryPop(out Expr? current))
        {
            if (--remaining < 0)
                return false;

            if (current.IsApp)
            {
                foreach (Expr child in current.Args)
                    pending.Push(child);
            }
        }

        return true;
    }

    private sealed class ExecutionFrame(IrSmtBoundedEncoder owner, Context context, IrFunction function, IrSmtExternalModel.Region? enclosingRegion)
    {
        private readonly List<Observation> _observations = new List<Observation>();
        private readonly List<string> _scopes = new List<string>();
        private BoolExpr _cutoff = context.MkFalse();

        private string Scope() => function.Name + "/" + string.Join('/', _scopes);

        private void Observe(State state, IntExpr trap, Expr? result = null, bool loopCutoff = false)
        {
            if (!state.Path.IsFalse && !owner.Impossible(state.Path))
                _observations.Add(new Observation(state.Path, trap, result, state.Effects, loopCutoff));
        }

        internal IrSmtFunctionEncoder.Outcome Run(Expr[] variables, Expr defaultResult, BoolExpr path, Expr initialEffects)
        {
            _ = Block(function.Body, owner.WithPath(new State(path, variables, initialEffects), path));
            Expr result = defaultResult;
            IntExpr trap = context.MkInt(0);
            Expr finalEffects = initialEffects;
            BoolExpr returned = context.MkFalse();

            foreach (Observation observation in _observations)
            {
                finalEffects = context.MkITE(observation.Path, observation.Effects, finalEffects);
                trap = (IntExpr)context.MkITE(observation.Path, observation.Trap, trap);

                if (observation.Result != null)
                {
                    result = context.MkITE(observation.Path, observation.Result, result);
                    returned = context.MkOr(returned, observation.Path);
                }

                if (observation.LoopCutoff)
                    _cutoff = context.MkOr(_cutoff, observation.Path);
            }

            return new IrSmtFunctionEncoder.Outcome(new IrSmtEncoder.Value(owner.Share(result), (IntExpr)owner.Share(trap)),
                (BoolExpr)owner.Share(returned), (BoolExpr)owner.Share(_cutoff), owner.Share(finalEffects));
        }

        private (State? Success, Expr Value) Evaluate(IrExpression expression, State state)
        {
            IrSmtExternalModel.State? effects = owner._externals?.CreateState();
            if (effects != null)
                effects.Trace = state.Effects;

            IrSmtExternalModel.Region? region = enclosingRegion ?? (owner._assumeSourceReadStability && owner._externals != null ? new IrSmtExternalModel.Region() : null);

            IrSmtEncoder.Value Invoke(IrFunctionId id, IReadOnlyList<Expr> values, BoolExpr relativePath)
            {
                BoolExpr callPath = owner.And(state.Path, relativePath);

                if (owner._program!.ResolveCallable(id) is IrFunction defined)
                {
                    Expr previous = effects?.Trace ?? context.MkInt(0);
                    IrSmtExternalModel.Region? inherited = region != null && owner._externals!.IsReadOnly(defined, owner._program) ? region : null;
                    IrSmtFunctionEncoder.Outcome called = owner.Execute(defined, values, callPath, previous, inherited);

                    // The callee's cutoff already includes its actual global call
                    // guard, including short-circuit and argument evaluation order.
                    _cutoff = context.MkOr(_cutoff, called.BoundExceeded);
                    if (effects != null)
                        effects.Trace = context.MkITE(relativePath, called.Effects, previous);

                    return called.Value;
                }

                if (owner._state.LoopLemmas != null && owner._externals!.HasObservableEffects(id))
                {
                    (IReadOnlyList<Expr> aligned, Expr history) = owner._state.LoopLemmas.Call(Scope(), id, callPath, values, effects!.Trace, owner._recordLoopStates);
                    values = aligned;
                    effects.Trace = context.MkITE(relativePath, history, effects.Trace);
                }

                return owner._externals!.Invoke(id, values, callPath, effects!, region, relativePath);
            }

            // Values and histories describe this live path only. Relative expression
            // guards preserve short-circuit/argument order; contracts use global paths.
            IrSmtEncoder encoder = new IrSmtEncoder(context, id => state.Variables[id.Value], Invoke, owner._inputs.Aggregates, owner._program, owner._inputs.Work);
            IrSmtEncoder.Value value = encoder.Encode(expression);
            State evaluated = state with { Effects = owner.Share(effects?.Trace ?? state.Effects) };
            BoolExpr succeeds = owner.Predicate(encoder.Succeeds(value));
            State? failed = owner.WithPath(evaluated, owner.And(state.Path, context.MkNot(succeeds)));
            if (failed != null)
                Observe(failed, (IntExpr)value.Trap.Simplify());

            Expr result = value.Result.Simplify();
            if (result is BoolExpr predicate)
                result = owner.Predicate(predicate);

            return (owner.WithPath(evaluated, owner.And(state.Path, succeeds)), result);
        }

        private Flow Block(IrBlock block, State? entry)
        {
            State? current = entry;
            List<State> breaks = new List<State>();
            List<State> continues = new List<State>();

            foreach (IrStatement statement in block.Statements)
            {
                if (current == null)
                    break;

                switch (statement)
                {
                    case IrAssignmentStatement assignment:
                        current = Assign(assignment, current);
                        break;
                    case IrReturnStatement returned:
                    {
                        (State? success, Expr value) = Evaluate(returned.Value, current);
                        if (success != null)
                            Observe(success, context.MkInt(0), value);

                        current = null;
                        break;
                    }
                    case IrIfStatement branch:
                        current = Branch(branch, current, breaks, continues);
                        break;
                    case IrLoopStatement loop:
                        current = Loop(loop, current);
                        break;
                    case IrBreakStatement:
                        if (!owner.Impossible(current.Path))
                            breaks.Add(current);

                        current = null;
                        break;
                    case IrContinueStatement:
                        continues.Add(current);
                        current = null;
                        break;
                    default:
                        throw new NotSupportedException($"Unsupported bounded statement {statement.GetType().Name}.");
                }
            }

            return new Flow(current, breaks, continues);
        }

        private State? Assign(IrAssignmentStatement assignment, State previous)
        {
            (State? current, Expr value) = Evaluate(assignment.Value, previous);
            if (current == null)
                return null;

            Expr[] updated = (Expr[])current.Variables.Clone();
            int variable = assignment.VariableId.Value;
            updated[variable] = owner.Share(value);

            if (owner._state.LoopLemmas != null && (!updated[variable].Equals(previous.Variables[variable])
                                                    || !current.Path.Equals(previous.Path) || !current.Effects.Equals(previous.Effects)))
            {
                (BoolExpr path, Expr aligned, Expr history) = owner._state.LoopLemmas.Assignment(Scope(), variable, current.Path, updated[variable], current.Effects, owner._recordLoopStates);
                updated[variable] = aligned;
                current = current with { Path = path, Effects = history };
            }

            return current with { Variables = updated };
        }

        private State? Branch(IrIfStatement branch, State current, List<State> breaks, List<State> continues)
        {
            (State? success, Expr value) = Evaluate(branch.Condition, current);
            if (success == null)
                return null;

            BoolExpr test = (BoolExpr)value;
            if (!test.IsTrue && !test.IsFalse)
                owner._state.Decisions?.Add(test);

            State? yesEntry = owner.WithPath(success, owner.And(success.Path, test));
            if (yesEntry != null && owner.Impossible(yesEntry.Path))
                yesEntry = null;

            Flow yes = Block(branch.IfTrue, yesEntry);
            State? noEntry = owner.WithPath(success, owner.And(success.Path, context.MkNot(test)));
            if (noEntry != null && owner.Impossible(noEntry.Path))
                noEntry = null;

            Flow no = branch.IfFalse == null ? new Flow(noEntry, [], []) : Block(branch.IfFalse, noEntry);
            breaks.AddRange(yes.Breaks);
            breaks.AddRange(no.Breaks);
            continues.AddRange(yes.Continues);
            continues.AddRange(no.Continues);
            if (yes.Normal == null || no.Normal == null)
                return yes.Normal ?? no.Normal;

            Expr[] joined = new Expr[success.Variables.Length];

            for (int index = 0; index < joined.Length; index++)
            {
                joined[index] = yes.Normal.Variables[index].Equals(no.Normal.Variables[index])
                    ? yes.Normal.Variables[index]
                    : owner.Share(context.MkITE(test, yes.Normal.Variables[index], no.Normal.Variables[index]));
            }

            Expr effects = yes.Normal.Effects.Equals(no.Normal.Effects)
                ? yes.Normal.Effects
                : owner.Share(context.MkITE(test, yes.Normal.Effects, no.Normal.Effects));

            return new State((BoolExpr)owner.Share(context.MkOr(yes.Normal.Path, no.Normal.Path)), joined, effects);
        }

        private State? Loop(IrLoopStatement loop, State current)
        {
            if (owner.Impossible(current.Path))
                return null;

            int counter = -1;

            foreach (IrStatement candidate in loop.Body.Statements)
            {
                if (candidate is IrAssignmentStatement increment && increment.Value is IrBinaryExpression { Left: IrVariableExpression read, Right: IrU32Literal { Value: 1 } }
                                                                 && read.VariableId == increment.VariableId)
                {
                    counter = increment.VariableId.Value;
                    break;
                }
            }

            List<State> exits = new List<State>();
            State? head = current;

            for (int iteration = 0; iteration <= owner._bound && head != null; iteration++)
            {
                (State? success, Expr value) = Evaluate(loop.Condition, head);
                if (success == null)
                    break;

                BoolExpr test = (BoolExpr)value;
                if (!test.IsTrue && !test.IsFalse)
                    owner._state.Decisions?.Add(test);

                State? exited = owner.WithPath(success, owner.And(success.Path, context.MkNot(test)));
                if (exited != null && !owner.Impossible(exited.Path))
                    exits.Add(exited);

                State? bodyEntry = owner.WithPath(success, owner.And(success.Path, test));
                if (bodyEntry == null || owner.Impossible(test) || owner.Impossible(bodyEntry.Path))
                    break;

                if (iteration == owner._bound)
                {
                    Observe(bodyEntry, context.MkInt(3), loopCutoff: true);
                    break;
                }

                _scopes.Add(counter + "@" + iteration);
                Flow bodyFlow;

                try
                {
                    bodyFlow = Block(loop.Body, bodyEntry);
                }
                finally
                {
                    _scopes.RemoveAt(_scopes.Count - 1);
                }

                exits.AddRange(bodyFlow.Breaks);
                List<State> backedges = bodyFlow.Continues;
                if (bodyFlow.Normal != null)
                    backedges.Add(bodyFlow.Normal);

                head = owner.Merge(backedges);
            }

            State? exit = owner.Merge(exits);
            if (exit != null)
                owner._state.LoopLemmas?.Observe(function, loop, exit.Path, exit.Variables, exit.Effects, owner._recordLoopStates, Scope());

            return exit;
        }
    }

    private sealed record State(BoolExpr Path, Expr[] Variables, Expr Effects);
    private sealed record Flow(State? Normal, List<State> Breaks, List<State> Continues);
    private sealed record Observation(BoolExpr Path, IntExpr Trap, Expr? Result, Expr Effects, bool LoopCutoff);
}