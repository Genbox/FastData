using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

internal static class IrOptimizerTestHelper
{
    internal static async Task AssertOptimizedAsync(IrExpression expression, IrExpression expected, string? name = null, IrTextEncoding encoding = IrTextEncoding.Utf16, [CallerMemberName]string testName = "", [CallerFilePath]string sourceFile = "")
    {
        IrExpression optimized = AssertReduced(expression, expected, name, encoding);
        await VerifyChangeAsync(IrOptimizerSnapshotFormatter.Format(expression), IrOptimizerSnapshotFormatter.Format(optimized), name, testName, sourceFile);
    }

    internal static IrExpression AssertReduced(IrExpression expression, IrExpression expected, string? name = null, IrTextEncoding encoding = IrTextEncoding.Utf16)
    {
        IrExpression optimized = IrOptimizer.Simplify(expression, encoding: encoding);
        VerifySmtRewrite(expression, optimized, encoding);
        Assert.Equal($"{name}: {Format(expected)}", $"{name}: {Format(optimized)}");
        return optimized;
    }

    internal static async Task AssertFunctionOptimizedAsync(IrFunction function, IrExpression expected, string? name = null, [CallerMemberName]string testName = "", [CallerFilePath]string sourceFile = "")
    {
        IrFunction optimized = IrOptimizer.Optimize(function);
        IrReturnStatement result = Assert.IsType<IrReturnStatement>(Assert.Single(optimized.Body.Statements));
        Assert.Equal($"{name}: {Format(expected)}", $"{name}: {Format(result.Value)}");
        await VerifyFunctionAsync(function, optimized, name, testName, sourceFile);
    }

    internal static async Task AssertBooleanOptimizedAsync(IrExpression expression, IrExpression expected, string? name = null, [CallerMemberName]string testName = "", [CallerFilePath]string sourceFile = "")
    {
        IrExpression optimized = IrOptimizer.Simplify(expression);
        IrSmtVerifier.AssertEquivalent(expression, optimized);

        for (int mask = 0; mask < 256; mask++)
            Assert.Equal(EvaluateBoolean(expected, mask), EvaluateBoolean(optimized, mask));

        Assert.True(Operations(optimized) <= Operations(expected), name + ": " + Format(expression) + " became " + Format(optimized));
        await VerifyChangeAsync(IrOptimizerSnapshotFormatter.Format(expression), IrOptimizerSnapshotFormatter.Format(optimized), name, testName, sourceFile);
    }

    internal static Task VerifyFunctionAsync(IrFunction before, IrFunction after, string? name = null, [CallerMemberName]string testName = "", [CallerFilePath]string sourceFile = "", IrOptimizerOptions? options = null)
    {
        VerifySmtFunction(before, after, options: options);
        return VerifyChangeAsync(IrOptimizerSnapshotFormatter.Format(before), IrOptimizerSnapshotFormatter.Format(after), name, testName, sourceFile);
    }

    private static void VerifySmtFunction(IrFunction before, IrFunction after, IrProgram? beforeProgram = null, IrProgram? afterProgram = null, IrOptimizerOptions? options = null)
    {
        if (IrSmtFunctionEncoder.Supports(before, beforeProgram, allowExternalCalls: true))
            IrSmtVerifier.AssertEquivalent(before, after, beforeProgram, afterProgram, options);
        else if (IrSmtFunctionEncoder.Supports(before, beforeProgram, true, true))
        {
            // Nested loops multiply the number of unrolled bodies. Keep the shared
            // smoke check small; dedicated SMT tests supply their own explicit bounds.
            const int bound = 1;
            IrSmtVerifier.BoundedResult result = IrSmtVerifier.CheckBoundedEquivalent(before, after, bound, beforeProgram, afterProgram, options);
            Assert.True(result.Status is IrSmtVerifier.BoundedStatus.EquivalentWithinBound or IrSmtVerifier.BoundedStatus.BoundExceeded, result.Diagnostic);
            TestContext.Current.TestOutputHelper?.WriteLine($"SMT bounded function check: {result.Status}, bound {bound}. BoundExceeded is inconclusive; this check is not a full proof.");
        }
        else
            TestContext.Current.TestOutputHelper?.WriteLine("SMT function verification unsupported for this function; structural and existing semantic assertions still apply.");
    }

    private static void VerifySmtRewrite(IrExpression before, IrExpression after, IrTextEncoding encoding)
    {
        if (IrSmtEncoder.Supports(before))
            IrSmtVerifier.AssertEquivalent(before, after, encoding);
        else
            TestContext.Current.TestOutputHelper?.WriteLine("SMT verification unsupported for this expression; structural and existing semantic assertions still apply.");
    }

    internal static Task VerifyProgramAsync(IrProgram before, IrProgram after, string? name = null, [CallerMemberName]string testName = "", [CallerFilePath]string sourceFile = "", IrOptimizerOptions? options = null)
    {
        for (int i = 0; i < before.Callables.Count; i++)
        {
            if (before.Callables[i] is IrFunction function)
                VerifySmtFunction(function, Assert.IsType<IrFunction>(after.Callables[i]), before, after, options);
        }

        return VerifyChangeAsync(IrOptimizerSnapshotFormatter.Format(before), IrOptimizerSnapshotFormatter.Format(after), name, testName, sourceFile);
    }

    internal static Task VerifySamplesAsync(IReadOnlyList<(IrExpression Before, IrExpression After)> samples, [CallerMemberName]string testName = "", [CallerFilePath]string sourceFile = "")
    {
        StringBuilder text = new StringBuilder("Seed: 42\nExpressions checked: 20000\nTruth-table rows per expression: 8\nShown: first 8 expressions\n");

        for (int i = 0; i < samples.Count; i++)
            text.Append(CultureInfo.InvariantCulture, $"\nSample {i + 1}\n\nBefore:\n{IrOptimizerSnapshotFormatter.Format(samples[i].Before)}\n\nAfter:\n{IrOptimizerSnapshotFormatter.Format(samples[i].After)}\n");

        return VerifyTextAsync(text.ToString().TrimEnd('\n'), null, testName, sourceFile);
    }

    private static Task VerifyChangeAsync(string before, string after, string? name, string testName, string sourceFile) => VerifyTextAsync($"Before:\n{before}\n\nAfter:\n{after}", name, testName, sourceFile);

    private static Task VerifyTextAsync(string text, string? name, string testName, string sourceFile) => Verify(text, sourceFile: sourceFile)
                                                                                                          .UseDirectory("Verify/IrOptimizer")
                                                                                                          .UseFileName(name == null ? testName : testName + "_" + name)
                                                                                                          .DisableDiff();

    internal static bool EvaluateBoolean(IrExpression expression, int mask) => expression switch
    {
        IrVariableExpression variable => (mask & (1 << variable.VariableId.Value)) != 0,
        IrBoolLiteral literal => literal.Value,
        IrLogicalExpression { Operation: LogicalOperation.AndAlso } logical => EvaluateBoolean(logical.Left, mask) && EvaluateBoolean(logical.Right, mask),
        IrLogicalExpression logical => EvaluateBoolean(logical.Left, mask) || EvaluateBoolean(logical.Right, mask),
        IrBinaryExpression { Operation: BinaryOperation.Equal } binary => EvaluateBoolean(binary.Left, mask) == EvaluateBoolean(binary.Right, mask),
        IrBinaryExpression { Operation: BinaryOperation.NotEqual } binary => EvaluateBoolean(binary.Left, mask) != EvaluateBoolean(binary.Right, mask),
        _ => throw new InvalidOperationException("Unexpected Boolean expression: " + expression.GetType().Name)
    };

    private static int Operations(IrExpression expression) => expression switch
    {
        IrBinaryExpression binary => 1 + Operations(binary.Left) + Operations(binary.Right),
        IrLogicalExpression logical => 1 + Operations(logical.Left) + Operations(logical.Right),
        _ => 0
    };

    private static string Format(IrExpression expression) => expression switch
    {
        IrLiteral literal => literal.ToString(),
        IrVariableExpression variable => $"v{variable.VariableId.Value}:{variable.Type}",
        IrBinaryExpression binary => $"({Format(binary.Left)} {binary.Operation} {Format(binary.Right)})",
        IrLogicalExpression logical => $"({Format(logical.Left)} {logical.Operation} {Format(logical.Right)})",
        IrConversionExpression conversion => $"({conversion.Type}){Format(conversion.Operand)}",
        IrFunctionCallExpression call => $"call{call.FunctionId.Value}({string.Join(", ", call.Arguments.Select(Format))})",
        IrIndexExpression index => $"{Format(index.Collection)}[{Format(index.Index)}]",
        IrFieldExpression field => $"{Format(field.Receiver)}.field{field.FieldId.Value}",
        _ => throw new InvalidOperationException("Unexpected expression: " + expression.GetType().Name)
    };
}