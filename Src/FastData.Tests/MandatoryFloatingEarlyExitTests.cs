using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.EarlyExits;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Internal;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model;

namespace Genbox.FastData.Tests;

using static IrFactory;

public class MandatoryFloatingEarlyExitTests
{
    [Fact]
    public void Evaluate_NaNGuard_RejectsOnlyNaN()
    {
        Func<float, bool> rejects = Create<float>(new NaNEarlyExit());
        Assert.True(rejects(float.NaN));
        Assert.False(rejects(float.NegativeInfinity));
        Assert.False(rejects(float.PositiveInfinity));
        Assert.False(rejects(-0.0f));
        Assert.False(rejects(42.0f));
    }

    [Fact]
    public void Optimize_BoundsCoveredByPgmGuard_RemovesValueBounds()
    {
        NaNOrOutOfRangeEarlyExit<double> guard = new NaNOrOutOfRangeEarlyExit<double>(-2.0, 3.0);
        List<IEarlyExit> exits = EarlyExitPipeline.CombineAndDedup([guard], [new ValueLessThanEarlyExit<double>(-2.0), new ValueGreaterThanEarlyExit<double>(3.0), guard]);
        Assert.Equal(3, exits.Count);

        EarlyExitPipeline.Optimize(exits);
        Assert.Equal(guard, Assert.Single(exits));
    }

    [Fact]
    public void Evaluate_PgmGuard_RejectsNaNAndValuesOutsideInclusiveBounds()
    {
        Func<double, bool> rejects = Create<double>(new NaNOrOutOfRangeEarlyExit<double>(-2.0, 3.0));
        Assert.True(rejects(double.NaN));
        Assert.True(rejects(double.NegativeInfinity));
        Assert.True(rejects(double.PositiveInfinity));
        Assert.True(rejects(-3.0));
        Assert.True(rejects(4.0));
        Assert.False(rejects(-2.0));
        Assert.False(rejects(0.0));
        Assert.False(rejects(3.0));
    }

    private static Func<T, bool> Create<T>(IEarlyExit exit)
    {
        IrProgramBuilder program = new IrProgramBuilder();
        IrFunctionBuilder function = program.Function("Reject", IrType.Bool);
        function.Parameter("key", IrClrConverter.FromClrType(typeof(T)));
        function.Define(Block(Return(exit.GetCondition(new EarlyExitOperationCounter.Context(typeof(T))))));
        IrInterpreter interpreter = new IrInterpreter(program.Build());
        return key => ((IrBoolLiteral)interpreter.Invoke(function.Id, IrClrConverter.FromValue(key))).Value;
    }
}