using System.Globalization;
using System.Text;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

public sealed class IrOptimizerFuzzTests
{
    private const int ProgramsPerSeed = 400;
    private const int InputsPerProgram = 8;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void OptimizerPreservesBehaviorOnRandomPrograms(int seed)
    {
        for (int index = 0; index < ProgramsPerSeed; index++)
        {
            IrOptimizerFuzzGenerator generator = new IrOptimizerFuzzGenerator(new Random((seed * 1000003) + index));
            IrProgram original = generator.Build();
            IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = generator.GetEffects };

            IrProgram once = IrOptimizer.Optimize(original, options);
            IrProgram twice = IrOptimizer.Optimize(once, options);

            for (int t = 0; t < InputsPerProgram; t++)
            {
                IrLiteral[] input = generator.Inputs();
                Outcome expected = Run(original, generator, input);
                Check(seed, index, input, "optimized once", expected, Run(once, generator, input), original, once);
                Check(seed, index, input, "optimized twice", expected, Run(twice, generator, input), original, twice);
            }
        }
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

    private static Outcome Run(IrProgram program, IrOptimizerFuzzGenerator generator, IrLiteral[] input)
    {
        List<string> trace = new List<string>();

        try
        {
            IrInterpreter interpreter = new IrInterpreter(program, (function, arguments) =>
            {
                uint x = ((IrU32Literal)arguments[0]).Value;

                switch (function.Symbol)
                {
                    case "unk":
                        trace.Add(x.ToString(CultureInfo.InvariantCulture));
                        return U32(unchecked((x * 7) + 3));
                    case "pure":
                        if (x % 5 == 3)
                            throw new IrExecutionException("pure trap");

                        return U32(unchecked((x * 31) + 7));
                    default:
                        return U32(unchecked(x ^ 0x55));
                }
            });

            IrLiteral result = interpreter.Invoke(generator.FunctionId, input);
            return new Outcome(result.ToString()!, string.Join(',', trace));
        }
        catch (Exception e) when (e is IrExecutionException or DivideByZeroException)
        {
            // A trap is compared by class only: the optimizer may legitimately report a different message.
            return new Outcome("TRAP:" + e.GetType().Name, string.Join(',', trace));
        }
    }

    private readonly record struct Outcome(string Result, string Trace);
}