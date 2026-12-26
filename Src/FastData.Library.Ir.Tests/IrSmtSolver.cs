using System.Globalization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

internal static class IrSmtSolver
{
    internal static uint TimeoutMilliseconds { get; } = ReadTimeout();

    internal static Solver Create(Context context, uint? timeout = null, string? tactic = null)
    {
        using Tactic? strategy = tactic == null ? null : context.MkTactic(tactic);
        Solver solver = strategy?.Solver ?? context.MkSolver();
        Configure(context, solver, timeout);
        return solver;
    }

    // For easy queries that come in large numbers: creating the default solver takes longer than solving most of them.
    // Whole functions and inductive obligations need the default solver, since this one can run out of time on them.
    internal static Solver CreateSimple(Context context, uint? timeout = null)
    {
        Solver solver = context.MkSimpleSolver();
        Configure(context, solver, timeout);
        return solver;
    }

    internal static void Configure(Context context, Solver solver, uint? timeout = null)
    {
        using Params parameters = context.MkParams();
        parameters.Add("timeout", Math.Min(TimeoutMilliseconds, timeout ?? TimeoutMilliseconds));
        solver.Parameters = parameters;
    }

    internal static string FormatProblem(Context context, BoolExpr[] assertions, string? tactic = null)
    {
        // Serialize original assertions without preprocessing model converters.
        using Solver problem = context.MkSolver();
        problem.Assert(assertions);
        string command = tactic == null ? "(check-sat)" : $"(check-sat-using {tactic})";
        return $"(reset)\n(set-option :timeout {TimeoutMilliseconds})\n{problem}\n{command}\n";
    }

    private static uint ReadTimeout()
    {
        string? configured = Environment.GetEnvironmentVariable("FASTDATA_IR_SMT_TIMEOUT_MS");
        if (configured == null)
            return 10000;

        if (!uint.TryParse(configured, NumberStyles.None, CultureInfo.InvariantCulture, out uint timeout) || timeout == 0)
            throw new InvalidOperationException("FASTDATA_IR_SMT_TIMEOUT_MS must be a positive number of milliseconds.");

        return timeout;
    }
}