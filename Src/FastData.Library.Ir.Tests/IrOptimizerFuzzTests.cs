using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrSmtTraversal;

public sealed class IrOptimizerFuzzTests
{
    private const int ProgramsPerSeed = 400;
    private const int InputsPerProgram = 8;
    private const int CoveragePrograms = 4;
    // Four source body executions plus the lowered condition/exit guard.
    private const int LoopBound = 5;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void OptimizerPreservesBehaviorOnRandomPrograms(int seed)
    {
        TestContext.Current.TestOutputHelper?.WriteLine($"SMT fuzz seed={seed}: verification timeout {IrSmtSolver.TimeoutMilliseconds} ms per solver check.");
        IrFuzzTransformCoverage.Run(seed);
        int proved = 0;
        int loopPrograms = 0;
        int boundedEquivalent = 0;
        int concreteChecks = 0;
        int programsChecked = 0;
        List<string> inconclusive = new List<string>();
        IrFuzzCoverage coverage = new IrFuzzCoverage();
        for (int index = -CoveragePrograms; index < ProgramsPerSeed; index++)
        {
            programsChecked++;
            if (index > 0 && index % 100 == 0)
                TestContext.Current.TestOutputHelper?.WriteLine($"SMT fuzz seed={seed}: checked {index}/{ProgramsPerSeed} programs; {proved} full proofs, {boundedEquivalent} bounded equivalents, {inconclusive.Count} inconclusive.");

            IrProgram? original = null;
            try
            {
                IrOptimizerFuzzGenerator generator = new IrOptimizerFuzzGenerator(new Random((seed * 1000003) + index));
                original = index < 0 ? generator.BuildCoverage(index) : generator.Build();
                IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = generator.GetEffects };

                IrProgram once = IrOptimizer.Optimize(original, options);
                IrProgram twice = IrOptimizer.Optimize(once, options);
                bool loopFree = !ContainsLoop(original.Resolve(generator.FunctionId).Body);
                bool checkOriginal = IrSmtFunctionEncoder.Supports(original.Resolve(generator.FunctionId), original, allowLoops: true, allowExternalCalls: true);
                bool checkOnce = IrSmtFunctionEncoder.Supports(once.Resolve(generator.FunctionId), once, allowLoops: true, allowExternalCalls: true);
                bool checkTwice = IrSmtFunctionEncoder.Supports(twice.Resolve(generator.FunctionId), twice, allowLoops: true, allowExternalCalls: true);
                IrTestInterpreter originalInterpreter = new IrTestInterpreter(original);
                IrTestInterpreter onceInterpreter = new IrTestInterpreter(once);
                IrTestInterpreter twiceInterpreter = new IrTestInterpreter(twice);

                List<IrLiteral[]> cases = new List<IrLiteral[]>();
                for (int t = 0; t < InputsPerProgram; t++)
                {
                    IrLiteral[] input = generator.Inputs();
                    cases.Add(input);
                    Outcome expected = Run(seed, index, "original", originalInterpreter, original, generator.FunctionId, input, coverage);
                    Check(seed, index, input, "optimized once", expected, Run(seed, index, "optimized once", onceInterpreter, once, generator.FunctionId, input), original, once);
                    Check(seed, index, input, "optimized twice", expected, Run(seed, index, "optimized twice", twiceInterpreter, twice, generator.FunctionId, input), original, twice);
                }

                if (checkOriginal)
                    VerifyEncoding(seed, index, "original", original, generator.FunctionId, cases, options, ref concreteChecks);

                if (checkOnce)
                    VerifyEncoding(seed, index, "optimized once", once, generator.FunctionId, cases, options, ref concreteChecks);

                if (checkTwice)
                    VerifyEncoding(seed, index, "optimized twice", twice, generator.FunctionId, cases, options, ref concreteChecks);

                if (!loopFree)
                {
                    loopPrograms++;
                    VerifyBoundedSmt(seed, index, "optimized once", original, once, generator.FunctionId, options, inconclusive, ref boundedEquivalent);
                    VerifyBoundedSmt(seed, index, "optimized twice", original, twice, generator.FunctionId, options, inconclusive, ref boundedEquivalent);
                    continue;
                }

                VerifySmt(seed, index, "optimized once", original, once, generator.FunctionId, options, inconclusive, ref proved);
                VerifySmt(seed, index, "optimized twice", original, twice, generator.FunctionId, options, inconclusive, ref proved);
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"Fuzz case seed={seed}, program={index}\n{(original == null ? "<construction incomplete>" : IrOptimizerSnapshotFormatter.Format(original))}", exception);
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"SMT fuzz seed={seed}: {proved} full proofs; {boundedEquivalent} equivalent within bound {LoopBound} (bounded checks, not full proofs); {inconclusive.Count} inconclusive comparisons. {loopPrograms} loop programs. Interpreter checked all {programsChecked} programs ({ProgramsPerSeed} random and {CoveragePrograms} required) on {InputsPerProgram} inputs against both optimization runs. {concreteChecks} SMT/interpreter cross-checks.");
        Assert.Equal(programsChecked * InputsPerProgram * 3, concreteChecks);
        Assert.True(loopPrograms > 0 && boundedEquivalent > 0);
        coverage.Require();
        TestContext.Current.TestOutputHelper?.WriteLine(coverage.Summary);
        Assert.True(inconclusive.Count == 0, "SMT fuzz verification was inconclusive; no full proof or complete bounded result for these comparisons:\n" + string.Join('\n', inconclusive));
    }

    private static void VerifyEncoding(int seed, int index, string label, IrProgram program, IrFunctionId function, List<IrLiteral[]> cases,
        IrOptimizerOptions options, ref int concreteChecks)
    {
        int? bound = ContainsLoop(program.Resolve(function).Body) ? LoopBound : null;
        string scope = bound.HasValue ? $"loop replay within bound {bound.Value}; bounded checks are not full proofs" : "loop-free replay";
        try
        {
            IrSmtVerifier.AssertMatchesInterpreterCases(program, function, cases, maxLoopIterations: bound, options: options,
                handlerFactory: static () => new ExternalEnvironment().Invoke, assumeSourceReadStability: label == "original");
            concreteChecks += cases.Count;
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException($"SMT/interpreter cross-check failed: seed={seed} program={index} ({label}, {scope})\n{IrOptimizerSnapshotFormatter.Format(program)}", exception);
        }
    }

    private static void VerifyBoundedSmt(int seed, int index, string label, IrProgram original, IrProgram optimized, IrFunctionId function,
        IrOptimizerOptions options, List<string> inconclusive, ref int boundedEquivalent)
    {
        string identity = $"seed={seed} program={index} ({label}), bound={LoopBound}; bounded check, not a full proof";
        IrFunction before = original.Resolve(function);
        IrFunction after = optimized.Resolve(function);
        if (!IrSmtFunctionEncoder.Supports(before, original, allowLoops: true, allowExternalCalls: true)
            || !IrSmtFunctionEncoder.Supports(after, optimized, allowLoops: true, allowExternalCalls: true))
        {
            string unsupported = "SMT bounded inconclusive (unsupported IR): " + identity;
            inconclusive.Add(unsupported);
            TestContext.Current.TestOutputHelper?.WriteLine(unsupported);
            return;
        }

        Stopwatch timer = Stopwatch.StartNew();
        IrSmtVerifier.BoundedResult result = IrSmtVerifier.CheckBoundedEquivalent(before, after, LoopBound, original, optimized, options);
        if (timer.ElapsedMilliseconds >= 10000)
            TestContext.Current.TestOutputHelper?.WriteLine($"SMT bounded timing: {identity}; status={result.Status}; elapsed={timer.ElapsedMilliseconds} ms; solver budget={IrSmtSolver.TimeoutMilliseconds} ms.");

        if (result.Status == IrSmtVerifier.BoundedStatus.EquivalentWithinBound)
        {
            boundedEquivalent++;
            return;
        }

        if (result.Status == IrSmtVerifier.BoundedStatus.Counterexample)
            Assert.Fail("SMT bounded fuzz counterexample: " + identity + "\n" + result.Diagnostic);

        string unknown = $"SMT bounded inconclusive ({result.Status}): " + identity;
        inconclusive.Add(unknown);
        string path = IrSmtDiagnosticFiles.Write("SmtFuzzDiagnostics", identity, result.Diagnostic, ".txt");
        TestContext.Current.TestOutputHelper?.WriteLine(unknown + "\nDiagnostic: " + path);
    }

    private static void VerifySmt(int seed, int index, string label, IrProgram original, IrProgram optimized, IrFunctionId function,
        IrOptimizerOptions options, List<string> inconclusive, ref int proved)
    {
        string identity = $"seed={seed} program={index} ({label})";
        IrFunction before = original.Resolve(function);
        IrFunction after = optimized.Resolve(function);
        if (!IrSmtFunctionEncoder.Supports(before, original, allowExternalCalls: true) || !IrSmtFunctionEncoder.Supports(after, optimized, allowExternalCalls: true))
        {
            string unsupported = "SMT inconclusive (unsupported IR): " + identity;
            inconclusive.Add(unsupported);
            TestContext.Current.TestOutputHelper?.WriteLine(unsupported);
            return;
        }

        Stopwatch timer = Stopwatch.StartNew();
        IrSmtVerifier.Result result = IrSmtVerifier.CheckEquivalent(before, after, original, optimized, options);
        if (timer.ElapsedMilliseconds >= 10000)
            TestContext.Current.TestOutputHelper?.WriteLine($"SMT loop-free timing: {identity}; status={result.Status}; elapsed={timer.ElapsedMilliseconds} ms; solver budget={IrSmtSolver.TimeoutMilliseconds} ms.");

        if (result.Status == Status.UNSATISFIABLE)
        {
            proved++;
            return;
        }

        if (result.Status == Status.SATISFIABLE)
            Assert.Fail("SMT fuzz counterexample: " + identity + "\n" + result.Diagnostic);

        string unknown = "SMT inconclusive (no full proof): " + identity;
        inconclusive.Add(unknown);
        TestContext.Current.TestOutputHelper?.WriteLine(unknown + "\n" + result.Diagnostic);
    }

    private static void Check(int seed, int index, IrLiteral[] input, string label, Outcome expected, Outcome actual, IrProgram original, IrProgram optimized)
    {
        if (expected.Result == actual.Result && expected.Trace == actual.Trace)
            return;

        StringBuilder sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"Divergence ({label}): seed={seed} program={index}\n");
        sb.Append(CultureInfo.InvariantCulture, $"Input: [{string.Join(", ", input.Select(x => x.ToString()))}]\n");
        sb.Append(CultureInfo.InvariantCulture, $"Expected result: {expected.Result}; unknown calls: [{expected.Trace}]\n");
        sb.Append(CultureInfo.InvariantCulture, $"Actual result:   {actual.Result}; unknown calls: [{actual.Trace}]\n\n");
        sb.Append("Before:\n").Append(IrOptimizerSnapshotFormatter.Format(original)).Append("\n\nAfter:\n").Append(IrOptimizerSnapshotFormatter.Format(optimized));
        Assert.Fail(sb.ToString());
    }

    private static Outcome Run(int seed, int index, string label, IrTestInterpreter interpreter, IrProgram program, IrFunctionId function, IrLiteral[] input, IrFuzzCoverage? coverage = null)
    {
        List<string> trace = new List<string>();

        try
        {
            ExternalEnvironment environment = new ExternalEnvironment(trace, coverage);
            IrLiteral result = interpreter.Invoke(function, input, environment.Invoke, coverage == null ? null : coverage.Observe);
            return new Outcome(result.ToString()!, string.Join(',', trace));
        }
        catch (Exception e) when (e is IrExecutionException or DivideByZeroException)
        {
            // A trap is compared by class only: the optimizer may legitimately report a different message.
            return new Outcome("TRAP:" + e.GetType().Name, string.Join(',', trace));
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException($"Interpreter execution failed: seed={seed} program={index} ({label}); input=[{string.Join(", ", input.Select(value => value.ToString()))}]\n{IrOptimizerSnapshotFormatter.Format(program)}", exception);
        }
    }

    private sealed class ExternalEnvironment(List<string>? trace = null, IrFuzzCoverage? coverage = null)
    {
        private uint _unknownCalls;

        internal IrLiteral Invoke(IrExternalFunction function, IReadOnlyList<IrLiteral> arguments)
        {
            uint x = ((IrU32Literal)arguments[0]).Value;
            switch (function.Symbol)
            {
                case "unk":
                    if (coverage != null)
                        coverage.UnknownCalls++;

                    trace?.Add(x.ToString(CultureInfo.InvariantCulture));
                    // An odd stride distinguishes repeated identical calls in the
                    // generated executions. Pure calls stay stateless.
                    return U32(unchecked((x * 7) + 3 + (++_unknownCalls * 0x9E3779B9U)));
                case "pure":
                    if (coverage != null)
                        coverage.PureCalls++;

                    if (x % 5 == 3)
                    {
                        if (coverage != null)
                            coverage.ExternalTraps++;

                        throw new IrExecutionException("pure trap");
                    }

                    return U32(unchecked((x * 31) + 7));
                default:
                    if (coverage != null)
                        coverage.TotalCalls++;

                    return U32(unchecked(x ^ 0x55));
            }
        }
    }

    private readonly record struct Outcome(string Result, string Trace);
}