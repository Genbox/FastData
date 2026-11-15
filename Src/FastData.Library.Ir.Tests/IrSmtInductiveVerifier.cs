using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

// AST wrappers belong to the proof session's disposable context.
#pragma warning disable IDISP001, IDISP003, IDISP004, IDISP015

internal static class IrSmtInductiveVerifier
{
    internal static Result Check(IrFunction before, IrFunction after, Certificate certificate, IrProgram? beforeProgram, IrProgram? afterProgram, IrOptimizerOptions? options)
    {
        IrLoopStatement[] a = before.Body.Statements.OfType<IrLoopStatement>().ToArray();
        IrLoopStatement[] b = after.Body.Statements.OfType<IrLoopStatement>().ToArray();
        if (a.Length != 1 || b.Length != 1)
            return new Result(ProofStatus.Inconclusive, 0, "Supply a Plan with a certificate for every matched loop; no full proof from a single certificate.");

        return IrSmtCompositionalVerifier.Check(before, after, new Plan([new LoopPair(a[0], b[0], certificate)]), beforeProgram, afterProgram, options);
    }

    internal static Result? Prove(Context context, IrSmtEncoder inputs, BoolExpr premise, BoolExpr conclusion, string obligation, string description, ref int proved)
    {
        using Solver solver = context.MkSolver();
        using Params parameters = context.MkParams();
        parameters.Add("timeout", 10000U);
        solver.Parameters = parameters;
        solver.Assert(inputs.Assumptions.ToArray());
        solver.Assert(context.MkAnd(premise, context.MkNot(conclusion)));
        Status status = solver.Check();

        if (status == Status.UNSATISFIABLE)
        {
            proved++;
            return null;
        }

        if (status == Status.UNKNOWN)
            return new Result(ProofStatus.Inconclusive, proved, $"Inductive obligation '{obligation}' is unknown: {solver.ReasonUnknown}. No full proof.\n{description}\n{solver}");

        using Microsoft.Z3.Model model = solver.Model;
        return new Result(ProofStatus.Inconclusive, proved,
            $"Inductive obligation '{obligation}' failed. This may reflect an insufficient invariant or an unreachable head state; it is not reported as a concrete program counterexample or a bounded result. No full proof.\n{model}\n{description}\n{solver}");
    }

    internal static BoolExpr Same(Context context, IrSmtFunctionEncoder.Transition a, IrSmtFunctionEncoder.Transition b) => context.MkAnd(context.MkEq(a.Value.Trap, b.Value.Trap), context.MkEq(a.Returned, b.Returned), context.MkEq(a.Effects, b.Effects),
        context.MkEq(context.MkOr(a.Active, a.Continued), context.MkOr(b.Active, b.Continued)), context.MkEq(a.Broken, b.Broken),
        context.MkImplies(context.MkAnd(a.Returned, b.Returned), context.MkEq(a.Value.Result, b.Value.Result)));

    internal static BoolExpr CompletedSame(Context context, IrSmtFunctionEncoder.Transition a, IrSmtFunctionEncoder.Transition b) => context.MkAnd(Same(context, a, b), context.MkNot(context.MkOr(a.Active, a.Continued, a.Broken, b.Active, b.Continued, b.Broken)));

    // Unsigned bit-vector order is precisely the natural-number order of its bit
    // patterns. Keeping that comparison in BV theory avoids expensive mixed BV/Int
    // conversions without changing the well-founded measure or its proof domain.
    internal static BoolExpr Nonnegative(Context context, Expr rank) => rank switch
    {
        BitVecExpr => context.MkTrue(),
        IntExpr integer => context.MkGe(integer, context.MkInt(0)),
        _ => throw new NotSupportedException("An inductive rank must be an integer or an unsigned bit-vector.")
    };

    internal static BoolExpr Decreases(Context context, Expr next, Expr previous) => (next, previous) switch
    {
        (BitVecExpr a, BitVecExpr b) => context.MkBVULT(a, b),
        (IntExpr a, IntExpr b) => context.MkLt(a, b),
        _ => throw new NotSupportedException("An inductive rank must have a consistent integer or unsigned bit-vector sort.")
    };

    internal static IrSmtFunctionEncoder.Transition Fragment(Context context, IrSmtEncoder inputs, IrSmtExternalModel? externals, IrProgram? program, IrFunction function, IrBlock block, IReadOnlyList<Expr> variables, BoolExpr path, Expr? effects, bool source, Func<IrFunctionId, IReadOnlyList<Expr>, BoolExpr, Expr, IrSmtFunctionEncoder.CallOutcome?>? invokeDefined = null) => new IrSmtFunctionEncoder(context, inputs, program, externalModel: externals, assumeSourceReadStability: source, invokeDefined: invokeDefined)
        .EncodeFragment(function, block, variables, path, effects);

    internal static Expr[] Initial(IrSmtEncoder inputs, IrFunction function) => Enumerable.Range(0, function.VariableCount).Select(index => index < function.Parameters.Count
        ? inputs.Encode(IrFactory.Read(new IrVariableId(index, function.Parameters[index].Type))).Result
        : inputs.Encode(IrFactory.Default(function.Locals[index - function.Parameters.Count].Type)).Result).ToArray();

    internal static Expr[] Head(Context context, IrSmtEncoder inputs, IrFunction function, string name)
    {
        Expr[] variables = new Expr[function.VariableCount];

        for (int i = 0; i < variables.Length; i++)
        {
            IrType type = i < function.Parameters.Count ? function.Parameters[i].Type : function.Locals[i - function.Parameters.Count].Type;
            variables[i] = context.MkFreshConst(name + i, inputs.Aggregates.Sort(type));
            inputs.Assumptions.Add(inputs.Aggregates.WellFormed(type, variables[i]));
        }

        return variables;
    }

    internal static IrSmtExternalModel? ExternalModel(Context context, IrSmtEncoder inputs, IrProgram? program, IrOptimizerOptions? options) => program?.Callables.Any(callable => callable is IrExternalFunction) == true ? new IrSmtExternalModel(context, inputs, program, options) : null;

    internal static bool ContainsLoop(IrBlock block) => block.Statements.Any(statement => statement is IrLoopStatement
                                                                                          || (statement is IrIfStatement branch && (ContainsLoop(branch.IfTrue) || (branch.IfFalse != null && ContainsLoop(branch.IfFalse)))));

    internal static bool Supported(IrFunction function, IrProgram? program) => IrSmtFunctionEncoder.Supports(function, program, true, true, true);

    internal static void Validate(IrFunction function, IrProgram? program)
    {
        if (program == null)
            _ = new IrProgram([function]);
        else if (!program.Callables.Any(callable => ReferenceEquals(callable, function)))
            _ = new IrProgram([.. program.Callables, function], program.Data, program.Records, program.TextEncoding);
    }

    internal enum ProofStatus
    {
        ProvenEquivalent,
        Inconclusive,
        Unsupported
    }

    internal sealed record Certificate(Func<Context, IReadOnlyList<Expr>, IReadOnlyList<Expr>, BoolExpr> Invariant, Func<Context, IReadOnlyList<Expr>, IReadOnlyList<Expr>, Expr>? Rank, Func<Context, IReadOnlyList<Expr>, IReadOnlyList<Expr>, BoolExpr>? Summary = null, Func<Context, IReadOnlyList<Expr>, IReadOnlyList<Expr>, IReadOnlyList<Expr>, IReadOnlyList<Expr>, BoolExpr>? InvocationInvariant = null);

    internal sealed record LoopPair(IrLoopStatement Before, IrLoopStatement After, Certificate Certificate);
    internal sealed record CallCertificate(IrFunctionId Function, Func<Context, IReadOnlyList<Expr>, Expr, BoolExpr> Returns);

    internal sealed record RecursiveCertificate(IrFunctionId Function, Func<Context, IReadOnlyList<Expr>, Expr>? Rank, Func<Context, IReadOnlyList<Expr>, BoolExpr>? Entry = null);

    internal sealed record Plan(IReadOnlyList<LoopPair> Loops, IReadOnlyList<CallCertificate>? Calls = null, IReadOnlyList<RecursiveCertificate>? Recursion = null);

    internal readonly record struct Result(ProofStatus Status, int ObligationsProved, string Diagnostic);
}