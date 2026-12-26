using System.Numerics;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

internal static class IrSmtVerifier
{
    private const int MaxBooleanCaseSplitParameters = 3;
    private static readonly string?[] BoundedTactics = [null, "qfaufbv", "smt"];

    internal static IrSmtCompositionalVerifier.Result CheckInductiveEquivalent(IrFunction before, IrFunction after, IrSmtCompositionalVerifier.Plan plan, IrProgram? beforeProgram = null, IrProgram? afterProgram = null, IrOptimizerOptions? options = null) => IrSmtCompositionalVerifier.Check(before, after, plan, beforeProgram, afterProgram, options);

    internal static void AssertInductiveEquivalent(IrFunction before, IrFunction after, IrSmtCompositionalVerifier.Plan plan, IrProgram? beforeProgram = null, IrProgram? afterProgram = null, IrOptimizerOptions? options = null)
    {
        IrSmtCompositionalVerifier.Result result = CheckInductiveEquivalent(before, after, plan, beforeProgram, afterProgram, options);
        Assert.True(result.Status == IrSmtCompositionalVerifier.ProofStatus.ProvenEquivalent, result.Diagnostic);
    }

    internal static Result CheckEquivalent(IrExpression before, IrExpression after, IrTextEncoding encoding = IrTextEncoding.Utf16, IrProgram? program = null) => GuardSetup(() => CheckEquivalentCore(before, after, encoding, program));

    internal static Result CheckEquivalent(IrFunction before, IrFunction after, IrProgram? beforeProgram = null, IrProgram? afterProgram = null, IrOptimizerOptions? options = null) => GuardSetup(() => CheckEquivalentCore(before, after, beforeProgram, afterProgram, options));

    internal static void AssertEquivalent(IrExpression before, IrExpression after, IrTextEncoding encoding = IrTextEncoding.Utf16, IrProgram? program = null)
    {
        Result result = CheckEquivalent(before, after, encoding, program);
        Assert.True(result.Status == Status.UNSATISFIABLE, result.Diagnostic);
    }

    // Small queries take less time than creating a context, so they share one. Every pair still gets its own encoder and solver.
    internal static void AssertEquivalent(IEnumerable<(IrExpression Before, IrExpression After)> pairs, IrTextEncoding encoding = IrTextEncoding.Utf16)
    {
        using Context context = new Context();

        foreach ((IrExpression before, IrExpression after) in pairs)
        {
            Result result = GuardSetup(() => CheckEquivalentCore(context, before, after, encoding, null));
            Assert.True(result.Status == Status.UNSATISFIABLE, result.Diagnostic);
        }
    }

    internal static void AssertSimplifiedEquivalent(IEnumerable<IrExpression> expressions, IrTextEncoding encoding = IrTextEncoding.Utf16)
        => AssertEquivalent(expressions.Select(expression => (expression, IrOptimizer.Simplify(expression, encoding: encoding))), encoding);

    internal static void AssertEquivalent(IrFunction before, IrFunction after, IrProgram? beforeProgram = null, IrProgram? afterProgram = null, IrOptimizerOptions? options = null)
    {
        Result result = CheckEquivalent(before, after, beforeProgram, afterProgram, options);
        Assert.True(result.Status == Status.UNSATISFIABLE, result.Diagnostic);
    }

    internal static BoundedResult CheckBoundedEquivalent(IrFunction before, IrFunction after, int maxLoopIterations, IrProgram? beforeProgram = null, IrProgram? afterProgram = null, IrOptimizerOptions? options = null,
                                                         Action<IrSmtQueryAbstraction.Observation>? observeArithmetic = null, bool useOptimizedEncoding = true, IrSmtProducts products = IrSmtProducts.Automatic)
    {
        try { return CheckBoundedEquivalentCore(before, after, maxLoopIterations, beforeProgram, afterProgram, options, observeArithmetic, useOptimizedEncoding, products); }
        catch (Exception exception) when (IsSetupLimit(exception))
        {
            return new BoundedResult(BoundedStatus.Unknown, maxLoopIterations, "Bounded verification setup inconclusive; no bounded equivalence result or full proof. " + exception.Message);
        }
    }

    internal static void AssertBoundedEquivalent(IrFunction before, IrFunction after, int maxLoopIterations, IrProgram? beforeProgram = null, IrProgram? afterProgram = null, IrOptimizerOptions? options = null)
    {
        BoundedResult result = CheckBoundedEquivalent(before, after, maxLoopIterations, beforeProgram, afterProgram, options);
        Assert.True(result.Status == BoundedStatus.EquivalentWithinBound, result.Diagnostic);
    }

    internal static void AssertMatchesInterpreter(IrProgram program, IrFunctionId id, IrLiteral[] arguments, int? maxLoopIterations = null, IrExternalHandler? handler = null, IrOptimizerOptions? options = null,
                                                  bool assumeSourceReadStability = true, IrExternalSlotHandler? slotHandler = null) => AssertMatchesInterpreterCases(program, id, [arguments], maxLoopIterations, handler, options, assumeSourceReadStability: assumeSourceReadStability, slotHandler: slotHandler);

    internal static void AssertMatchesInterpreterCases(IrProgram program, IrFunctionId id, IReadOnlyList<IrLiteral[]> cases, int? maxLoopIterations = null, IrExternalHandler? handler = null, IrOptimizerOptions? options = null,
                                                       Func<IrExternalHandler>? handlerFactory = null, bool assumeSourceReadStability = true, IrExternalSlotHandler? slotHandler = null, Func<IrExternalSlotHandler>? slotHandlerFactory = null)
    {
        using Context context = new Context();
        IrFunction function = program.Resolve(id);
        IrSmtAggregateModel aggregates = new IrSmtAggregateModel(context, program: program);
        Expr[] parameters = function.Parameters.Select(parameter => context.MkFreshConst("input", aggregates.Sort(parameter.Type))).ToArray();
        IrSmtEncoder inputs = new IrSmtEncoder(context, variable => parameters[variable.Value], aggregates: aggregates, program: program);
        IrSmtExternalModel? externals = IrSmtCompositionalVerifier.ExternalModel(context, inputs, program, options);
        IrTestInterpreter interpreter = new IrTestInterpreter(program);
        IrSmtFunctionEncoder.Outcome? shared = maxLoopIterations.HasValue
            ? null
            : new IrSmtFunctionEncoder(context, inputs, program, externalModel: externals, assumeSourceReadStability: assumeSourceReadStability).Encode(function);

        int baseAssumptions = inputs.Assumptions.Count;

        // External handlers can retain and mutate the caller's arrays. Bind the
        // execution snapshot, captured before any user handler/factory runs.
        IrLiteral[][] capturedCases = cases.Select(arguments => arguments.ToArray()).ToArray();

        foreach (IrLiteral[] arguments in capturedCases)
        {
            // Share the encoded program, but never concrete facts, observations or
            // solver assertions between executions (external environments may differ).
            inputs.Assumptions.RemoveRange(baseAssumptions, inputs.Assumptions.Count - baseAssumptions);

            try
            {
                CheckCase(arguments);
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"SMT/interpreter input: [{string.Join(", ", arguments.Select(value => value.ToString()))}]", exception);
            }
        }

        void CheckCase(IrLiteral[] arguments)
        {
            IrExternalHandler? caseHandler = handlerFactory?.Invoke() ?? handler;
            IrExternalSlotHandler? caseSlotHandler = slotHandlerFactory?.Invoke() ?? slotHandler;
            List<ExternalObservation> observations = new List<ExternalObservation>();
            Dictionary<Type, int> exceptionClasses = new Dictionary<Type, int>();

            int ExceptionCode(Exception exception)
            {
                if (exception is IrExecutionException)
                    return 1;

                if (exception is DivideByZeroException)
                    return 2;

                if (!exceptionClasses.TryGetValue(exception.GetType(), out int code))
                {
                    code = 5 + exceptionClasses.Count;
                    exceptionClasses.Add(exception.GetType(), code);
                }

                return code;
            }

            IrLiteral External(IrFunctionId externalId, IrExternalFunction function, IReadOnlyList<IrLiteral> values)
            {
                if (caseHandler == null && caseSlotHandler == null)
                    throw new NotSupportedException("Concrete external verification requires a handler.");

                IrLiteral[] captured = values.ToArray();

                try
                {
                    IrLiteral value = caseSlotHandler != null ? caseSlotHandler(externalId, function, values) : caseHandler!(function, values);
                    if (value == null || value.Type != function.Signature.ReturnType)
                        throw new ReplayContractException($"External #{externalId.Value} returned {value?.Type.ToString() ?? "no IR literal"}, expected {function.Signature.ReturnType}.");

                    // Validate aggregate layout, text encoding and nested literals
                    // against the declaration context before recording an outcome.
                    if (value.Type.AcceptsNull)
                    {
                        try { _ = new IrProgram(program.Callables, [.. program.Data, new IrData("replayResult", value)], program.Records, program.TextEncoding); }
                        catch (Exception invalid) { throw new ReplayContractException("External replay result violates its declared IR layout.", invalid); }
                    }

                    observations.Add(new ExternalObservation(externalId, captured, value, 0));
                    return value;
                }
                catch (Exception exception) when (exception is not ReplayContractException)
                {
                    observations.Add(new ExternalObservation(externalId, captured, null, ExceptionCode(exception)));
                    throw;
                }
            }

            IrLiteral? expected = null;
            int trap = 0;

            try
            {
                expected = interpreter.Invoke(id, arguments, slotHandler: External);
            }
            catch (Exception exception) when (exception is IrExecutionException or DivideByZeroException || exceptionClasses.ContainsKey(exception.GetType()))
            {
                trap = ExceptionCode(exception);
            }

            // Bind loop inputs before unrolling. This independently checks the
            // bounded encoder against execution without expanding unrelated paths.
            // Full-domain optimization verification remains a separate obligation.
            IrSmtFunctionEncoder.Outcome actual = shared ?? new IrSmtBoundedEncoder(context, inputs, maxLoopIterations!.Value, program, externals, assumeSourceReadStability)
                .Encode(function, arguments.Select(argument => inputs.Encode(argument).Result).ToArray());

            using Solver solver = IrSmtSolver.CreateSimple(context);

            for (int i = 0; i < arguments.Length; i++)
            {
                Expr parameter = parameters[i];
                solver.Assert(context.MkEq(parameter, inputs.Encode(arguments[i]).Result), aggregates.WellFormed(function.Parameters[i].Type, parameter, arguments[i]));
            }

            IrSmtExternalModel.State? observedState = externals?.CreateState();

            foreach (ExternalObservation observation in observations)
            {
                Expr[] values = observation.Arguments.Select(value => inputs.Encode(value).Result).ToArray();
                IrSmtEncoder.Value modeled = externals!.Invoke(observation.Id, values, context.MkTrue(), observedState!);
                solver.Assert(context.MkEq(modeled.Trap, context.MkInt(observation.Trap)));
                if (observation.Result != null)
                    solver.Assert(context.MkEq(modeled.Result, inputs.Encode(observation.Result).Result));
            }

            solver.Assert(inputs.Assumptions.ToArray());

            // Every concrete execution must have a model, also without external calls.
            // Otherwise an encoding bug that excludes the input could make the
            // disagreement query vacuously unsatisfiable and hide the bug.
            Assert.Equal(Status.SATISFIABLE, solver.Check());

            BoolExpr different = context.MkOr(actual.BoundExceeded,
                context.MkNot(context.MkEq(actual.Value.Trap, context.MkInt(trap))),
                context.MkNot(context.MkEq(actual.Returned, context.MkBool(expected != null))));

            if (observedState != null)
                different = context.MkOr(different, context.MkNot(context.MkEq(actual.Effects, observedState.Trace)));

            if (expected != null)
                different = context.MkOr(different, context.MkNot(context.MkEq(actual.Value.Result, inputs.Encode(expected).Result)));

            solver.Assert(different);
            Assert.Equal(Status.UNSATISFIABLE, solver.Check());
        }
    }

    internal static void AssertRangeSound(params IEnumerable<IrExpression> expressions)
    {
        using Context context = new Context();
        foreach (IrExpression expression in expressions)
            AssertRangeSound(context, expression);
    }

    private static void AssertRangeSound(Context context, IrExpression expression)
    {
        IrSmtEncoder encoder = new IrSmtEncoder(context);
        IrSmtEncoder.Value value = encoder.Encode(expression);
        IrOptimizationContext analysis = new IrOptimizationContext(new IrOptimizerOptions(), IrTextEncoding.Utf16);
        IrValueRange range = analysis.Range(expression);
        Result result = CheckRange(context, encoder, value, expression, range);
        Assert.True(result.Status == Status.UNSATISFIABLE, result.Diagnostic);

        // Check that a range-based totality decision cannot hide overflow, an invalid count,
        // or a zero divisor. Do not assume either the inferred range or totality in the query.
        if (analysis.Discardable(expression))
        {
            string description = $"Expression:\n{IrOptimizerSnapshotFormatter.Format(expression)}\nClaimed total";
            Result totality = Check(context, encoder, context.MkNot(encoder.Succeeds(value)), description, value);
            Assert.True(totality.Status == Status.UNSATISFIABLE, totality.Diagnostic);
        }
    }

    internal static void RequireSameContext(IrProgram? before, IrProgram? after)
    {
        if ((before?.TextEncoding ?? IrTextEncoding.Utf16) != (after?.TextEncoding ?? IrTextEncoding.Utf16))
            throw new InvalidOperationException("SMT function verification requires the same text encoding in both programs.");

        IReadOnlyList<IrRecord> left = before?.Records ?? [];
        IReadOnlyList<IrRecord> right = after?.Records ?? [];
        if (left.Count != right.Count)
            throw new InvalidOperationException("SMT function verification requires matching nominal record layouts.");

        for (int i = 0; i < left.Count; i++)
        {
            if (!left[i].Fields.Select(field => field.Type).SequenceEqual(right[i].Fields.Select(field => field.Type)))
                throw new InvalidOperationException("SMT function verification requires matching nominal record layouts.");
        }

        int count = Math.Max(before?.Callables.Count ?? 0, after?.Callables.Count ?? 0);

        for (int i = 0; i < count; i++)
        {
            IrExternalFunction? a = i < (before?.Callables.Count ?? 0) ? before!.Callables[i] as IrExternalFunction : null;
            IrExternalFunction? b = i < (after?.Callables.Count ?? 0) ? after!.Callables[i] as IrExternalFunction : null;
            if (a == null && b == null)
                continue;

            if (a == null || b == null || !string.Equals(a.Symbol, b.Symbol, StringComparison.Ordinal)
                || a.Signature.ReturnType != b.Signature.ReturnType || !a.Signature.Parameters.SequenceEqual(b.Signature.Parameters))
                throw new InvalidOperationException("SMT function verification requires matching external declarations and identities.");
        }
    }

    internal static Result CheckRange(IrExpression expression, IrValueRange range) => GuardSetup(() => CheckRangeCore(expression, range));

    internal static bool IsSetupLimit(Exception exception) => exception is InsufficientExecutionStackException or IrSmtResourceLimitException;

    private static Result CheckEquivalentCore(IrExpression before, IrExpression after, IrTextEncoding encoding, IrProgram? program)
    {
        using Context context = new Context();
        return CheckEquivalentCore(context, before, after, encoding, program);
    }

    private static Result CheckEquivalentCore(Context context, IrExpression before, IrExpression after, IrTextEncoding encoding, IrProgram? program)
    {
        if (before.Type != after.Type)
            throw new InvalidOperationException("SMT expression equivalence requires matching result types.");

        IrSmtEncoder encoder = new IrSmtEncoder(context, aggregates: new IrSmtAggregateModel(context, encoding, program), program: program);
        IrSmtEncoder.Value a = encoder.Encode(before);
        IrSmtEncoder.Value b = encoder.Encode(after);

        // Result equivalence is bit-exact for floating-point values; IEEE equality is
        // used only inside IR comparisons, where signed zeros and NaNs behave differently.
        BoolExpr different = context.MkOr(context.MkNot(context.MkEq(a.Trap, b.Trap)),
            context.MkAnd(encoder.Succeeds(a), encoder.Succeeds(b), context.MkNot(context.MkEq(a.Result, b.Result))));

        return Check(context, encoder, different,
            $"Before:\n{IrOptimizerSnapshotFormatter.Format(before)}\nAfter:\n{IrOptimizerSnapshotFormatter.Format(after)}", a, b);
    }

    private static Result CheckEquivalentCore(IrFunction before, IrFunction after, IrProgram? beforeProgram, IrProgram? afterProgram, IrOptimizerOptions? options)
    {
        if (before.ReturnType != after.ReturnType || !before.Parameters.Select(variable => variable.Type).SequenceEqual(after.Parameters.Select(variable => variable.Type)))
            throw new InvalidOperationException("SMT function equivalence requires matching parameter and return types.");

        using Context context = new Context();
        RequireSameContext(beforeProgram, afterProgram);
        IrSmtEncoder inputs = new IrSmtEncoder(context, program: beforeProgram);
        IrSmtExternalModel? externals = IrSmtCompositionalVerifier.ExternalModel(context, inputs, beforeProgram, options);
        IrSmtFunctionEncoder.Outcome a = new IrSmtFunctionEncoder(context, inputs, beforeProgram, externalModel: externals, assumeSourceReadStability: true).Encode(before);
        IrSmtFunctionEncoder.Outcome b = new IrSmtFunctionEncoder(context, inputs, afterProgram, externalModel: externals).Encode(after);
        ObserveEffects(context, inputs, externals, a, b);
        BoolExpr different = context.MkOr(context.MkNot(context.MkEq(a.Value.Trap, b.Value.Trap)),
            context.MkNot(context.MkEq(a.Returned, b.Returned)),
            context.MkNot(context.MkEq(a.Effects, b.Effects)),
            context.MkAnd(a.Returned, b.Returned, context.MkNot(context.MkEq(a.Value.Result, b.Value.Result))));

        different = SimplifySmallPredicates(context, inputs, different);

        // Exhaustive Boolean cases also keep loop-free, branch-heavy fuzz queries
        // from bit-blasting arithmetic that is irrelevant to a selected path.
        List<BoolExpr> controls = new List<BoolExpr>();

        for (int i = 0; i < before.Parameters.Count && controls.Count < MaxBooleanCaseSplitParameters; i++)
        {
            if (before.Parameters[i].Type == IrType.Bool)
                controls.Add((BoolExpr)inputs.Encode(IrFactory.Read(new IrVariableId(i, IrType.Bool))).Result);
        }

        string description = $"Before:\n{IrOptimizerSnapshotFormatter.Format(before, beforeProgram)}\nAfter:\n{IrOptimizerSnapshotFormatter.Format(after, afterProgram)}\nReturned before: {a.Returned}\nReturned after: {b.Returned}";
        return Check(context, inputs, different, description, "SMT counterexample", controls.ToArray(), a.Value, b.Value);
    }

    private static BoolExpr SimplifySmallPredicates(Context context, IrSmtEncoder inputs, BoolExpr different)
    {
        IrSmtPredicateProver predicates = new IrSmtPredicateProver(context);
        Dictionary<Expr, Expr> constants = new Dictionary<Expr, Expr>();
        HashSet<Expr> visited = new HashSet<Expr>();
        Stack<Expr> pending = new Stack<Expr>(inputs.Assumptions.Append(different).Select(expression => expression.Simplify()));

        while (pending.TryPop(out Expr? expression))
        {
            if (!visited.Add(expression) || expression.IsQuantifier || !expression.IsApp)
                continue;

            Expr[] children = expression.Args;
            foreach (Expr child in children)
                pending.Push(child);

            if (expression is not BoolExpr predicate || children.Length == 0 || children[0] is not BitVecExpr)
                continue;

            BoolExpr reduced = predicates.Reduce(predicate);

            if (reduced.IsTrue || reduced.IsFalse)
            {
                constants.Add(predicate, reduced);
                continue;
            }

            if (!SmallDomain(predicate))
                continue;

            // Prove a constant over ALL valuations of these symbols, without
            // input constraints, inferred ranges or external-call contracts.
            using Solver solver = IrSmtSolver.CreateSimple(context, 100);
            solver.Push();
            solver.Assert(predicate);
            Status positive = solver.Check();
            solver.Pop();

            if (positive == Status.UNSATISFIABLE)
                constants.Add(predicate, context.MkFalse());
            else
            {
                solver.Assert(context.MkNot(predicate));
                if (solver.Check() == Status.UNSATISFIABLE)
                    constants.Add(predicate, context.MkTrue());
            }
        }

        if (constants.Count == 0)
            return different;

        Expr[] from = constants.Keys.ToArray();
        Expr[] to = constants.Values.ToArray();
        BoolExpr Reduce(BoolExpr expression) => (BoolExpr)expression.Simplify().Substitute(from, to).Simplify();
        for (int i = 0; i < inputs.Assumptions.Count; i++)
            inputs.Assumptions[i] = Reduce(inputs.Assumptions[i]);

        return Reduce(different);
    }

    private static bool SmallDomain(Expr expression)
    {
        int bits = 0;
        HashSet<Expr> visited = new HashSet<Expr>();
        Stack<Expr> pending = new Stack<Expr>();
        pending.Push(expression);

        while (pending.TryPop(out Expr? current))
        {
            if (!visited.Add(current))
                continue;

            if (current.IsVar || current.IsQuantifier)
                return false;

            if (!current.IsApp)
                continue;

            if (current.FuncDecl.DeclKind == Z3_decl_kind.Z3_OP_UNINTERPRETED)
            {
                if (!current.IsConst)
                    return false;

                bits += current switch { BitVecExpr value => (int)value.SortSize, BoolExpr => 1, _ => 9 };
                if (bits > 8)
                    return false;
            }

            foreach (Expr child in current.Args)
                pending.Push(child);
        }

        return true;
    }

    private static BoundedResult CheckBoundedEquivalentCore(IrFunction before, IrFunction after, int maxLoopIterations, IrProgram? beforeProgram, IrProgram? afterProgram, IrOptimizerOptions? options,
                                                            Action<IrSmtQueryAbstraction.Observation>? observeArithmetic, bool useOptimizedEncoding, IrSmtProducts products)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxLoopIterations);

        if (before.ReturnType != after.ReturnType || !before.Parameters.Select(variable => variable.Type).SequenceEqual(after.Parameters.Select(variable => variable.Type)))
            throw new InvalidOperationException("SMT function equivalence requires matching parameter and return types.");

        // Prefer one query over the complete symbolic domain. Exhaustive root
        // cases are a refinement for hard queries, not a restriction on inputs.
        BoundedResult complete = CheckBoundedCase(before, after, maxLoopIterations, beforeProgram, afterProgram, options, [], 0, observeArithmetic, useOptimizedEncoding, products);
        if (complete.Status != BoundedStatus.Unknown)
            return complete;

        int[] controls = Enumerable.Range(0, before.Parameters.Count).Where(index => before.Parameters[index].Type == IrType.Bool)
                                   .Take(MaxBooleanCaseSplitParameters).ToArray();

        if (controls.Length == 0)
            return complete;

        BoundedResult? inconclusive = null;

        for (int mask = 0; mask < 1 << controls.Length; mask++)
        {
            BoundedResult result = CheckBoundedCase(before, after, maxLoopIterations, beforeProgram, afterProgram, options, controls, mask, observeArithmetic, useOptimizedEncoding, products);
            if (result.Status == BoundedStatus.Counterexample)
                return result;

            if (result.Status != BoundedStatus.EquivalentWithinBound
                && (!inconclusive.HasValue || (result.Status == BoundedStatus.Unknown && inconclusive.Value.Status != BoundedStatus.Unknown)))
                inconclusive = result;
        }

        if (inconclusive.HasValue)
            return inconclusive.Value;

        return new BoundedResult(BoundedStatus.EquivalentWithinBound, maxLoopIterations,
            $"Equivalent within bound {maxLoopIterations}; every Boolean case has no difference or reachable cutoff. Bounded check, not a full proof.");
    }

    private static BoundedResult CheckBoundedCase(IrFunction before, IrFunction after, int maxLoopIterations, IrProgram? beforeProgram,
                                                  IrProgram? afterProgram, IrOptimizerOptions? options, int[] controls, int mask, Action<IrSmtQueryAbstraction.Observation>? observeArithmetic, bool useOptimizedEncoding, IrSmtProducts products)
    {
        try { return CheckBoundedCaseCore(before, after, maxLoopIterations, beforeProgram, afterProgram, options, controls, mask, observeArithmetic, useOptimizedEncoding, products); }
        catch (Exception exception) when (IsSetupLimit(exception))
        {
            return new BoundedResult(BoundedStatus.Unknown, maxLoopIterations, $"Bounded verification setup inconclusive in Boolean case {mask}; no proof. " + exception.Message);
        }
    }

    private static BoundedResult CheckBoundedCaseCore(IrFunction before, IrFunction after, int maxLoopIterations, IrProgram? beforeProgram,
                                                      IrProgram? afterProgram, IrOptimizerOptions? options, int[] controls, int mask, Action<IrSmtQueryAbstraction.Observation>? observeArithmetic, bool useOptimizedEncoding, IrSmtProducts products)
    {
        using Context context = new Context();
        RequireSameContext(beforeProgram, afterProgram);
        IrSmtEncoder inputs = new IrSmtEncoder(context, program: beforeProgram);
        IrSmtExternalModel? externals = IrSmtCompositionalVerifier.ExternalModel(context, inputs, beforeProgram, options);
        Expr[] arguments = IrSmtFunctionEncoder.Arguments(context, inputs, before, after);

        for (int index = 0; index < controls.Length; index++)
        {
            BoolExpr selected = context.MkBool((mask & (1 << index)) != 0);
            inputs.Assumptions.Add(context.MkEq(arguments[controls[index]], selected));
            arguments[controls[index]] = selected;
        }

        IrSmtBoundedState state = new IrSmtBoundedState { Decisions = new List<BoolExpr>() };
        state.LoopLemmas = useOptimizedEncoding ? new IrSmtLoopLemmas(context, inputs, state.Definitions) : null;
        IrSmtFunctionEncoder.Outcome a = useOptimizedEncoding
            ? new IrSmtBoundedEncoder(context, inputs, maxLoopIterations, beforeProgram, externals, true, state, true).Encode(before, arguments)
            : new IrSmtFunctionEncoder(context, inputs, beforeProgram, maxLoopIterations, externals, true, definitions: state.Definitions).Encode(before);

        IrSmtFunctionEncoder.Outcome b = useOptimizedEncoding
            ? new IrSmtBoundedEncoder(context, inputs, maxLoopIterations, afterProgram, externals, state: state).Encode(after, arguments)
            : new IrSmtFunctionEncoder(context, inputs, afterProgram, maxLoopIterations, externals, definitions: state.Definitions).Encode(after);

        ObserveEffects(context, inputs, externals, a, b);
        string description = $"Bounded check: at most {maxLoopIterations} body executions per loop invocation; not a full proof. Prefix lemmas: {state.LoopLemmas?.ProvedCount ?? 0}/{state.LoopLemmas?.Attempts ?? 0}; optimized encoding={useOptimizedEncoding}.\nBefore:\n{IrOptimizerSnapshotFormatter.Format(before, beforeProgram)}\nAfter:\n{IrOptimizerSnapshotFormatter.Format(after, afterProgram)}";
        BoolExpr covered = context.MkNot(context.MkOr(a.BoundExceeded, b.BoundExceeded));

        // Cases are bound before encoding. Every selected Boolean assignment is
        // checked by the caller, with all unselected inputs still symbolic.
        // Exact cuts retain their relationship to integer inputs and external
        // environments: Check also asserts each original predicate's chosen value.
        BoolExpr[] refinements = state.Decisions.Distinct().Take(4).ToArray();

        Result CheckGoal(BoolExpr goal, string witness)
        {
            if (IrSmtQueryAbstraction.Check(context, [.. inputs.Assumptions, goal], IrSmtSolver.TimeoutMilliseconds, state.Definitions,
                    observe: observeArithmetic == null ? null : (observation, _) => observeArithmetic(observation), products: products).Status == Status.UNSATISFIABLE)
                return new Result(Status.UNSATISFIABLE, string.Empty);

            BoolExpr[][] cases = refinements.Length == 0 ? [Array.Empty<BoolExpr>()] : [Array.Empty<BoolExpr>(), refinements];
            Result result = new Result(Status.UNKNOWN, string.Empty);

            foreach (BoolExpr[] controls in cases)
            {
                foreach (string? tactic in BoundedTactics)
                {
                    result = CheckCases(context, inputs, goal, description, witness, controls, tactic, preprocessUnknown: true, simple: false, a.Value, b.Value);
                    if (result.Status != Status.UNKNOWN)
                        return result;
                }
            }

            return result;
        }

        Dictionary<(Expr Trap, int Code), BoolExpr> classified = new Dictionary<(Expr Trap, int Code), BoolExpr>();

        BoolExpr Classify(IntExpr trap, int code)
        {
            if (classified.TryGetValue((trap, code), out BoolExpr? cached))
                return cached;

            BoolExpr result;

            if (trap is IntNum literal)
                result = context.MkBool(code < 0 ? literal.Int is < 0 or > 4 : literal.Int == code);
            else if (state.Definitions.TryGetValue(trap, out Expr? definition))
                result = Classify((IntExpr)definition, code);
            else if (trap.IsITE)
                result = (BoolExpr)context.MkITE((BoolExpr)trap.Args[0], Classify((IntExpr)trap.Args[1], code), Classify((IntExpr)trap.Args[2], code)).Simplify();
            else
            {
                result = code < 0
                    ? context.MkAnd(Enumerable.Range(0, 5).Select(value => context.MkNot(context.MkEq(trap, context.MkInt(value)))).ToArray())
                    : context.MkEq(trap, context.MkInt(code));
            }

            classified.Add((trap, code), result);
            return result;
        }

        // Push class tests through the exact trap-selection ITEs. This exposes
        // Boolean control flow instead of introducing unbounded Int variables
        // for a finite set of intrinsic traps. Arbitrary external exception
        // classes remain exact in the guarded residual equality obligation.
        List<(string Name, BoolExpr Difference)> facets = new List<(string Name, BoolExpr Difference)>();
        for (int code = 0; code <= 4; code++)
            facets.Add(($"trap class {code}", context.MkNot(context.MkEq(Classify(a.Value.Trap, code), Classify(b.Value.Trap, code)))));

        facets.Add(("other trap classes", context.MkAnd(Classify(a.Value.Trap, -1), Classify(b.Value.Trap, -1), context.MkNot(context.MkEq(a.Value.Trap, b.Value.Trap)))));
        facets.Add(("returns", context.MkNot(context.MkEq(a.Returned, b.Returned))));
        facets.Add(("effects", context.MkNot(context.MkEq(a.Effects, b.Effects))));
        facets.Add(("results", context.MkAnd(a.Returned, b.Returned, context.MkNot(context.MkEq(a.Value.Result, b.Value.Result)))));
        Result? inconclusive = null;

        foreach ((string name, BoolExpr difference) in facets)
        {
            BoolExpr goal = context.MkAnd(covered, difference);
            if (useOptimizedEncoding)
                goal = SimplifySmallPredicates(context, inputs, goal);

            Result comparison = CheckGoal(goal, "SMT counterexample");
            if (comparison.Status == Status.SATISFIABLE)
                return new BoundedResult(BoundedStatus.Counterexample, maxLoopIterations, comparison.Diagnostic);

            if (comparison.Status == Status.UNKNOWN)
                inconclusive ??= comparison with { Diagnostic = $"Bounded equivalence query inconclusive ({name}).\n" + description + "\n" + comparison.Diagnostic };
        }

        if (inconclusive.HasValue)
            return new BoundedResult(BoundedStatus.Unknown, maxLoopIterations, inconclusive.Value.Diagnostic);

        // A cutoff is not a return, a trap, or evidence of divergence. Check coverage
        // independently, without excluding inputs on which either version exceeded its bound.
        BoolExpr cutoff = context.MkOr(a.BoundExceeded, b.BoundExceeded);
        Result coverage = CheckGoal(cutoff, "SMT bound-exhaustion witness");

        if (coverage.Status == Status.SATISFIABLE)
        {
            return new BoundedResult(BoundedStatus.BoundExceeded, maxLoopIterations,
                "Bounded check inconclusive: no counterexample where both versions complete within the bound; other inputs exceed the bound. Cutoff code 3 is not an IR trap.\n" + coverage.Diagnostic);
        }

        if (coverage.Status == Status.UNKNOWN)
            return new BoundedResult(BoundedStatus.Unknown, maxLoopIterations, "Bounded cutoff query inconclusive.\n" + description + "\n" + coverage.Diagnostic);

        return new BoundedResult(BoundedStatus.EquivalentWithinBound, maxLoopIterations,
            $"Equivalent within bound {maxLoopIterations}; no reachable cutoff under the encoded input assumptions. Reported as a bounded check, not a full proof.");
    }

    private static void ObserveEffects(Context context, IrSmtEncoder inputs, IrSmtExternalModel? externals, IrSmtFunctionEncoder.Outcome before, IrSmtFunctionEncoder.Outcome after)
    {
        if (externals == null)
            return;

        inputs.Assumptions.Add(context.MkEq(context.MkConst("before_effects", before.Effects.Sort), before.Effects));
        inputs.Assumptions.Add(context.MkEq(context.MkConst("after_effects", after.Effects.Sort), after.Effects));
    }

    private static Result CheckRangeCore(IrExpression expression, IrValueRange range)
    {
        using Context context = new Context();
        IrSmtEncoder encoder = new IrSmtEncoder(context);
        return CheckRange(context, encoder, encoder.Encode(expression), expression, range);
    }

    private static Result CheckRange(Context context, IrSmtEncoder encoder, IrSmtEncoder.Value value, IrExpression expression, IrValueRange range)
    {
        IrType type = expression.Type;
        int width = type.BitWidth;
        bool signed = type.IsSignedIntegral;

        // Compute type limits independently of IrValueRange.Full/Fits and avoid truncating
        // out-of-domain interval endpoints into bit-vector bounds.
        BigInteger minimum = signed ? -(BigInteger.One << (width - 1)) : BigInteger.Zero;
        BigInteger maximum = (BigInteger.One << (signed ? width - 1 : width)) - 1;
        BitVecExpr bits = (BitVecExpr)value.Result;

        BoolExpr Outside(BigInteger bound, bool lower)
        {
            if (bound < minimum)
                return context.MkBool(!lower);

            if (bound > maximum)
                return context.MkBool(lower);

            BitVecExpr endpoint = encoder.Bits(bound, width);
            if (lower)
                return signed ? context.MkBVSLT(bits, endpoint) : context.MkBVULT(bits, endpoint);

            return signed ? context.MkBVSGT(bits, endpoint) : context.MkBVUGT(bits, endpoint);
        }

        BoolExpr below = Outside(range.Min, true);
        BoolExpr above = Outside(range.Max, false);
        string description = $"Expression:\n{IrOptimizerSnapshotFormatter.Format(expression)}\nInferred range: [{range.Min}, {range.Max}]";
        return Check(context, encoder, context.MkAnd(encoder.Succeeds(value), context.MkOr(below, above)), description, value);
    }

    private static Result Check(Context context, IrSmtEncoder encoder, BoolExpr counterexample, string description, params IrSmtEncoder.Value[] values) => Check(context, encoder, counterexample, description, "SMT counterexample", values);

    private static Result Check(Context context, IrSmtEncoder encoder, BoolExpr counterexample, string description, string witnessLabel, params IrSmtEncoder.Value[] values) => CheckCases(context, encoder, counterexample, description, witnessLabel, [], null, preprocessUnknown: false, simple: true, values);

    private static Result Check(Context context, IrSmtEncoder encoder, BoolExpr counterexample, string description, string witnessLabel, BoolExpr[] controls, params IrSmtEncoder.Value[] values) => CheckCases(context, encoder, counterexample, description, witnessLabel, controls, null, values);

    private static Result CheckCases(Context context, IrSmtEncoder encoder, BoolExpr counterexample, string description, string witnessLabel, BoolExpr[] controls, string? tactic, params IrSmtEncoder.Value[] values) => CheckCases(context, encoder, counterexample, description, witnessLabel, controls, tactic, preprocessUnknown: false, simple: false, values);

    private static Result CheckCases(Context context, IrSmtEncoder encoder, BoolExpr counterexample, string description, string witnessLabel, BoolExpr[] controls, string? tactic, bool preprocessUnknown, bool simple, params IrSmtEncoder.Value[] values)
    {
        Expr[] symbols = controls;
        Result? inconclusive = null;

        for (int mask = 0; mask < 1 << controls.Length; mask++)
        {
            using Solver solver = simple ? IrSmtSolver.CreateSimple(context) : IrSmtSolver.Create(context, tactic: tactic);

            if (controls.Length == 0)
            {
                solver.Assert(encoder.Assumptions.ToArray());
                solver.Assert(counterexample);
            }
            else
            {
                Expr[] assignment = controls.Select((_, index) => (Expr)context.MkBool((mask & (1 << index)) != 0)).ToArray();
                BoolExpr Reduce(BoolExpr expression) => (BoolExpr)expression.Substitute(symbols, assignment).Simplify();

                solver.Assert(encoder.Assumptions.Select(Reduce).ToArray());
                solver.Assert(Reduce(counterexample));

                // Retain the selected inputs in counterexample models so the original
                // outcome terms and parameter values can still be evaluated directly.
                solver.Assert(controls.Select((control, index) => context.MkEq(control, assignment[index])).ToArray());
            }

            BoolExpr[] asserted = solver.Assertions;
            Status status = solver.Check();

            if (preprocessUnknown && status == Status.UNKNOWN)
            {
                // The original case plus explicit bindings and the substituted
                // case are equivalent. Preserve both useful arithmetic shapes.
                BoolExpr[] bindings = controls.Select((control, index) => context.MkEq(control, context.MkBool((mask & (1 << index)) != 0))).ToArray();
                BoolExpr[] originalCase = [.. encoder.Assumptions, counterexample, .. bindings];

                // Never add old definition metadata to the substituted problem,
                // or report a transformed SAT model as an IR counterexample.
                if (IrSmtQueryAbstraction.TryProvePreprocessed(context, originalCase, IrSmtSolver.TimeoutMilliseconds)
                    || IrSmtQueryAbstraction.TryProvePreprocessed(context, asserted, IrSmtSolver.TimeoutMilliseconds))
                    status = Status.UNSATISFIABLE;
            }

            if (status == Status.UNSATISFIABLE)
                continue;

            if (status == Status.UNKNOWN)
            {
                inconclusive ??= new Result(status, $"SMT verification was inconclusive in case {mask} with a {IrSmtSolver.TimeoutMilliseconds} ms solver budget: {solver.ReasonUnknown}\n{description}\n{IrSmtSolver.FormatProblem(context, asserted, tactic)}");
                continue;
            }

            using Microsoft.Z3.Model model = solver.Model;
            string outcomes = string.Join('\n', values.Select(value => $"Value: {model.Evaluate(value.Result, true)}; trap: {model.Evaluate(value.Trap, true)}"));
            return new Result(status, $"{witnessLabel}:\n{model}\n{outcomes}\n{description}\n{IrSmtSolver.FormatProblem(context, asserted, tactic)}");
        }

        // SAT takes precedence over earlier UNKNOWN cases. An equivalence proof
        // still requires every Boolean assignment to be unsatisfiable.
        return inconclusive ?? new Result(Status.UNSATISFIABLE, string.Empty);
    }

    private static Result GuardSetup(Func<Result> verify)
    {
        try { return verify(); }
        catch (Exception exception) when (IsSetupLimit(exception))
        {
            return new Result(Status.UNKNOWN, "SMT verification setup inconclusive; no proof. " + exception.Message);
        }
    }

    internal readonly record struct Result(Status Status, string Diagnostic);

    internal enum BoundedStatus
    {
        EquivalentWithinBound,
        Counterexample,
        BoundExceeded,
        Unknown
    }

    internal readonly record struct BoundedResult(BoundedStatus Status, int MaxLoopIterations, string Diagnostic);

    private sealed class ReplayContractException(string message, Exception? inner = null) : Exception(message, inner);

    private sealed record ExternalObservation(IrFunctionId Id, IrLiteral[] Arguments, IrLiteral? Result, int Trap);
}