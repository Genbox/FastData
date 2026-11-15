using System.Numerics;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

// Z3 AST wrappers share the short-lived native context; contexts, solvers, parameters and models are disposed explicitly.
#pragma warning disable IDISP001, IDISP003, IDISP004

internal static class IrSmtVerifier
{
    private const uint TimeoutMilliseconds = 10000;
    private const int MaxBooleanCaseSplitParameters = 3;

    internal static IrSmtInductiveVerifier.Result CheckInductiveEquivalent(IrFunction before, IrFunction after, IrSmtInductiveVerifier.Certificate certificate, IrProgram? beforeProgram = null, IrProgram? afterProgram = null, IrOptimizerOptions? options = null)
    {
        RequireSameContext(beforeProgram, afterProgram);
        return IrSmtInductiveVerifier.Check(before, after, certificate, beforeProgram, afterProgram, options);
    }

    internal static IrSmtInductiveVerifier.Result CheckInductiveEquivalent(IrFunction before, IrFunction after, IrSmtInductiveVerifier.Plan plan, IrProgram? beforeProgram = null, IrProgram? afterProgram = null, IrOptimizerOptions? options = null)
    {
        RequireSameContext(beforeProgram, afterProgram);
        return IrSmtCompositionalVerifier.Check(before, after, plan, beforeProgram, afterProgram, options);
    }

    internal static void AssertInductiveEquivalent(IrFunction before, IrFunction after, IrSmtInductiveVerifier.Certificate certificate, IrProgram? beforeProgram = null, IrProgram? afterProgram = null, IrOptimizerOptions? options = null)
    {
        IrSmtInductiveVerifier.Result result = CheckInductiveEquivalent(before, after, certificate, beforeProgram, afterProgram, options);
        Assert.True(result.Status == IrSmtInductiveVerifier.ProofStatus.ProvenEquivalent, result.Diagnostic);
    }

    internal static void AssertInductiveEquivalent(IrFunction before, IrFunction after, IrSmtInductiveVerifier.Plan plan, IrProgram? beforeProgram = null, IrProgram? afterProgram = null, IrOptimizerOptions? options = null)
    {
        IrSmtInductiveVerifier.Result result = CheckInductiveEquivalent(before, after, plan, beforeProgram, afterProgram, options);
        Assert.True(result.Status == IrSmtInductiveVerifier.ProofStatus.ProvenEquivalent, result.Diagnostic);
    }

    internal static Result CheckEquivalent(IrExpression before, IrExpression after, IrTextEncoding encoding = IrTextEncoding.Utf16, IrProgram? program = null)
    {
        if (before.Type != after.Type)
            throw new InvalidOperationException("SMT expression equivalence requires matching result types.");

        using Context context = new Context();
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

    internal static Result CheckEquivalent(IrFunction before, IrFunction after, IrProgram? beforeProgram = null, IrProgram? afterProgram = null, IrOptimizerOptions? options = null)
    {
        if (before.ReturnType != after.ReturnType || !before.Parameters.Select(variable => variable.Type).SequenceEqual(after.Parameters.Select(variable => variable.Type)))
            throw new InvalidOperationException("SMT function equivalence requires matching parameter and return types.");

        using Context context = new Context();
        RequireSameContext(beforeProgram, afterProgram);
        IrSmtEncoder inputs = new IrSmtEncoder(context, program: beforeProgram);
        IrSmtExternalModel? externals = CreateExternalModel(context, inputs, beforeProgram, options);
        IrSmtFunctionEncoder.Outcome a = new IrSmtFunctionEncoder(context, inputs, beforeProgram, externalModel: externals, assumeSourceReadStability: true).Encode(before);
        IrSmtFunctionEncoder.Outcome b = new IrSmtFunctionEncoder(context, inputs, afterProgram, externalModel: externals).Encode(after);
        ObserveEffects(context, inputs, externals, a, b);
        BoolExpr different = context.MkOr(context.MkNot(context.MkEq(a.Value.Trap, b.Value.Trap)),
            context.MkNot(context.MkEq(a.Returned, b.Returned)),
            context.MkNot(context.MkEq(a.Effects, b.Effects)),
            context.MkAnd(a.Returned, b.Returned, context.MkNot(context.MkEq(a.Value.Result, b.Value.Result))));

        string description = $"Before:\n{IrOptimizerSnapshotFormatter.Format(before)}\nAfter:\n{IrOptimizerSnapshotFormatter.Format(after)}\nReturned before: {a.Returned}\nReturned after: {b.Returned}";
        return Check(context, inputs, different, description, a.Value, b.Value);
    }

    internal static void AssertEquivalent(IrExpression before, IrExpression after, IrTextEncoding encoding = IrTextEncoding.Utf16, IrProgram? program = null)
    {
        Result result = CheckEquivalent(before, after, encoding, program);
        Assert.True(result.Status == Status.UNSATISFIABLE, result.Diagnostic);
    }

    internal static void AssertEquivalent(IrFunction before, IrFunction after, IrProgram? beforeProgram = null, IrProgram? afterProgram = null, IrOptimizerOptions? options = null)
    {
        Result result = CheckEquivalent(before, after, beforeProgram, afterProgram, options);
        Assert.True(result.Status == Status.UNSATISFIABLE, result.Diagnostic);
    }

    internal static BoundedResult CheckBoundedEquivalent(IrFunction before, IrFunction after, int maxLoopIterations, IrProgram? beforeProgram = null, IrProgram? afterProgram = null, IrOptimizerOptions? options = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxLoopIterations);

        if (before.ReturnType != after.ReturnType || !before.Parameters.Select(variable => variable.Type).SequenceEqual(after.Parameters.Select(variable => variable.Type)))
            throw new InvalidOperationException("SMT function equivalence requires matching parameter and return types.");

        using Context context = new Context();
        RequireSameContext(beforeProgram, afterProgram);
        IrSmtEncoder inputs = new IrSmtEncoder(context, program: beforeProgram);
        IrSmtExternalModel? externals = CreateExternalModel(context, inputs, beforeProgram, options);
        IrSmtFunctionEncoder.Outcome a = new IrSmtFunctionEncoder(context, inputs, beforeProgram, maxLoopIterations, externals, true).Encode(before);
        IrSmtFunctionEncoder.Outcome b = new IrSmtFunctionEncoder(context, inputs, afterProgram, maxLoopIterations, externals).Encode(after);
        ObserveEffects(context, inputs, externals, a, b);
        string description = $"Bounded check: at most {maxLoopIterations} body executions per loop invocation; not a full proof.\nBefore:\n{IrOptimizerSnapshotFormatter.Format(before)}\nAfter:\n{IrOptimizerSnapshotFormatter.Format(after)}";
        BoolExpr covered = context.MkNot(context.MkOr(a.BoundExceeded, b.BoundExceeded));
        BoolExpr different = context.MkOr(context.MkNot(context.MkEq(a.Value.Trap, b.Value.Trap)),
            context.MkNot(context.MkEq(a.Returned, b.Returned)),
            context.MkNot(context.MkEq(a.Effects, b.Effects)),
            context.MkAnd(a.Returned, b.Returned, context.MkNot(context.MkEq(a.Value.Result, b.Value.Result))));

        // Exhaustive Boolean cases simplify control-dependent merges before bit-blasting.
        // Split at most three parameters (eight cases); all remaining inputs stay symbolic.
        List<BoolExpr> controls = new List<BoolExpr>();

        for (int i = 0; i < before.Parameters.Count && controls.Count < MaxBooleanCaseSplitParameters; i++)
        {
            if (before.Parameters[i].Type == IrType.Bool)
                controls.Add((BoolExpr)inputs.Encode(IrFactory.Read(new IrVariableId(i, IrType.Bool))).Result);
        }

        Result comparison = Check(context, inputs, context.MkAnd(covered, different), description, "SMT counterexample", controls.ToArray(), a.Value, b.Value);
        if (comparison.Status == Status.SATISFIABLE)
            return new BoundedResult(BoundedStatus.Counterexample, maxLoopIterations, comparison.Diagnostic);

        if (comparison.Status == Status.UNKNOWN)
            return new BoundedResult(BoundedStatus.Unknown, maxLoopIterations, description + "\n" + comparison.Diagnostic);

        // A cutoff is not a return, a trap, or evidence of divergence. Check coverage
        // independently, without excluding inputs on which either version exceeded its bound.
        Result coverage = Check(context, inputs, context.MkOr(a.BoundExceeded, b.BoundExceeded), description, "SMT bound-exhaustion witness", a.Value, b.Value);

        if (coverage.Status == Status.SATISFIABLE)
        {
            return new BoundedResult(BoundedStatus.BoundExceeded, maxLoopIterations,
                "Bounded check inconclusive: no counterexample where both versions complete within the bound; other inputs exceed the bound. Cutoff code 3 is not an IR trap.\n" + coverage.Diagnostic);
        }

        if (coverage.Status == Status.UNKNOWN)
            return new BoundedResult(BoundedStatus.Unknown, maxLoopIterations, description + "\n" + coverage.Diagnostic);

        return new BoundedResult(BoundedStatus.EquivalentWithinBound, maxLoopIterations,
            $"Equivalent within bound {maxLoopIterations}; no reachable cutoff under the encoded input assumptions. Reported as a bounded check, not a full proof.");
    }

    internal static void AssertBoundedEquivalent(IrFunction before, IrFunction after, int maxLoopIterations, IrProgram? beforeProgram = null, IrProgram? afterProgram = null, IrOptimizerOptions? options = null)
    {
        BoundedResult result = CheckBoundedEquivalent(before, after, maxLoopIterations, beforeProgram, afterProgram, options);
        Assert.True(result.Status == BoundedStatus.EquivalentWithinBound, result.Diagnostic);
    }

    // Call only with concrete cases known to terminate: the reference interpreter itself is unbounded.
    internal static void AssertMatchesInterpreter(IrProgram program, IrFunctionId id, IrLiteral[] arguments, int? maxLoopIterations = null, IrExternalHandler? handler = null, IrOptimizerOptions? options = null)
    {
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

        IrLiteral External(IrExternalFunction function, IReadOnlyList<IrLiteral> values)
        {
            if (handler == null)
                throw new NotSupportedException("Concrete external verification requires a handler.");

            int index = 0;

            while (!ReferenceEquals(program.Callables[index], function))
                index++;

            IrFunctionId externalId = new IrFunctionId(index, function.Signature.ReturnType);
            IrLiteral[] captured = values.ToArray();

            try
            {
                IrLiteral value = handler(function, values);
                observations.Add(new ExternalObservation(externalId, captured, value, 0));
                return value;
            }
            catch (Exception exception)
            {
                observations.Add(new ExternalObservation(externalId, captured, null, ExceptionCode(exception)));
                throw;
            }
        }

        IrLiteral? expected = null;
        int trap = 0;

        try
        {
            expected = new IrInterpreter(program, External).Invoke(id, arguments);
        }
        catch (Exception exception) when (exception is IrExecutionException or DivideByZeroException || exceptionClasses.ContainsKey(exception.GetType()))
        {
            trap = ExceptionCode(exception);
        }

        using Context context = new Context();
        IrSmtEncoder inputs = new IrSmtEncoder(context, program: program);
        IrSmtExternalModel? externals = CreateExternalModel(context, inputs, program, options);
        IrFunction function = program.Resolve(id);
        IrSmtFunctionEncoder.Outcome actual = new IrSmtFunctionEncoder(context, inputs, program, maxLoopIterations, externals, true).Encode(function);
        using Solver solver = context.MkSolver();
        using Params parameters = context.MkParams();
        parameters.Add("timeout", TimeoutMilliseconds);
        solver.Parameters = parameters;

        for (int i = 0; i < arguments.Length; i++)
        {
            Expr parameter = inputs.Encode(IrFactory.Read(new IrVariableId(i, function.Parameters[i].Type))).Result;
            solver.Assert(context.MkEq(parameter, inputs.Encode(arguments[i]).Result));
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

        // Reject contradictory fixture/contract bindings instead of proving a concrete
        // outcome vacuously from an impossible environment.
        if (externals != null)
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

    internal static void AssertRangeSound(IrExpression expression)
    {
        using Context context = new Context();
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

    private static void RequireSameContext(IrProgram? before, IrProgram? after)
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

    private static IrSmtExternalModel? CreateExternalModel(Context context, IrSmtEncoder inputs, IrProgram? program, IrOptimizerOptions? options) => program?.Callables.Any(callable => callable is IrExternalFunction) == true ? new IrSmtExternalModel(context, inputs, program, options) : null;

    private static void ObserveEffects(Context context, IrSmtEncoder inputs, IrSmtExternalModel? externals, IrSmtFunctionEncoder.Outcome before, IrSmtFunctionEncoder.Outcome after)
    {
        if (externals == null)
            return;

        inputs.Assumptions.Add(context.MkEq(context.MkConst("before_effects", before.Effects.Sort), before.Effects));
        inputs.Assumptions.Add(context.MkEq(context.MkConst("after_effects", after.Effects.Sort), after.Effects));
    }

    internal static Result CheckRange(IrExpression expression, IrValueRange range)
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

    private static Result Check(Context context, IrSmtEncoder encoder, BoolExpr counterexample, string description, string witnessLabel, params IrSmtEncoder.Value[] values) => Check(context, encoder, counterexample, description, witnessLabel, [], values);

    private static Result Check(Context context, IrSmtEncoder encoder, BoolExpr counterexample, string description, string witnessLabel, BoolExpr[] controls, params IrSmtEncoder.Value[] values)
    {
        Expr[] symbols = controls;

        for (int mask = 0; mask < 1 << controls.Length; mask++)
        {
            using Solver solver = context.MkSolver();
            using Params parameters = context.MkParams();
            parameters.Add("timeout", TimeoutMilliseconds);
            solver.Parameters = parameters;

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

            Status status = solver.Check();
            if (status == Status.UNSATISFIABLE)
                continue;

            if (status == Status.UNKNOWN)
                return new Result(status, $"SMT verification was inconclusive: {solver.ReasonUnknown}\n{description}\n{solver}");

            using Microsoft.Z3.Model model = solver.Model;
            string outcomes = string.Join('\n', values.Select(value => $"Value: {model.Evaluate(value.Result, true)}; trap: {model.Evaluate(value.Trap, true)}"));
            return new Result(status, $"{witnessLabel}:\n{model}\n{outcomes}\n{description}\n{solver}");
        }

        // Every Boolean assignment must be unsatisfiable. No case is sampled or omitted.
        return new Result(Status.UNSATISFIABLE, string.Empty);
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

    private sealed record ExternalObservation(IrFunctionId Id, IrLiteral[] Arguments, IrLiteral? Result, int Trap);
}