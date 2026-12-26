using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

public sealed class IrOptimizerLoopSmtTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void CheckBoundedEquivalent_BooleanPartitions_CoversAllAssignments(int selection)
    {
        IrVariable[] parameters =
        [
            new IrVariable("a", IrType.Bool), new IrVariable("b", IrType.Bool),
            new IrVariable("c", IrType.Bool), new IrVariable("enabled", IrType.Bool),
            new IrVariable("value", IrType.U32), new IrVariable("count", IrType.U32)
        ];

        IrVariableId enabled = new IrVariableId(3, IrType.Bool);
        IrVariableId value = new IrVariableId(4, IrType.U32);
        IrVariableId count = new IrVariableId(5, IrType.U32);
        IrVariableId i = new IrVariableId(6, IrType.U32);
        IrExpression selected = AndAlso(Read(enabled), Equal(Read(value), U32(0xA5A5A5A5)));

        for (int index = 0; index < 3; index++)
            selected = AndAlso(Equal(Read(new IrVariableId(index, IrType.Bool)), Bool((selection & (1 << index)) != 0)), selected);

        IrFunction straightBefore = new IrFunction("StraightOriginal", IrType.U32, parameters, [], Block(Return(Read(value))));
        IrFunction straightChanged = new IrFunction("StraightChanged", IrType.U32, parameters, [],
            Block(If(selected, Return(Add(Read(value), U32(1)))), Return(Read(value))));

        Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(straightBefore, straightChanged).Status);

        IrStatement step = Assign(i, Add(Read(i), U32(1)));
        IrStatement loop = While(Less(Read(i), And(Read(count), U32(1))), step);
        IrVariable[] locals = [new IrVariable("i", IrType.U32)];
        IrFunction before = new IrFunction("Original", IrType.U32, parameters, locals,
            Block(Assign(i, U32(0)), loop, Return(Read(value))));

        IrFunction changed = new IrFunction("Changed", IrType.U32, parameters, locals,
            Block(Assign(i, U32(0)), loop, If(selected, Return(Add(Read(value), U32(1)))), Return(Read(value))));

        Assert.Equal(IrSmtVerifier.BoundedStatus.Counterexample, IrSmtVerifier.CheckBoundedEquivalent(before, changed, 1).Status);

        // The only cutoff also needs this Boolean assignment, a fourth Boolean, and
        // unrestricted integer inputs. The independent coverage query must find it.
        IrFunction cutoff = new IrFunction("Cutoff", IrType.U32, parameters, locals,
            Block(Assign(i, U32(0)), If(selected, While(Less(Read(i), Read(count)), step)), Return(Read(value))));

        Assert.Equal(IrSmtVerifier.BoundedStatus.BoundExceeded, IrSmtVerifier.CheckBoundedEquivalent(cutoff, cutoff, 1).Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void CheckBoundedEquivalent_ExactIterationBound_AllowsFinalFalseCondition(int iterations)
    {
        IrFunction function = CountingLoop((uint)iterations, U32(7));
        IrSmtVerifier.BoundedResult result = IrSmtVerifier.CheckBoundedEquivalent(function, IrOptimizer.Optimize(function), iterations);
        Assert.Equal(IrSmtVerifier.BoundedStatus.EquivalentWithinBound, result.Status);
        Assert.Equal(iterations, result.MaxLoopIterations);
        if (iterations > 0)
            Assert.Equal(IrSmtVerifier.BoundedStatus.BoundExceeded, IrSmtVerifier.CheckBoundedEquivalent(function, function, iterations - 1).Status);
    }

    [Fact]
    public void CheckBoundedEquivalent_CallCutoffs_RespectsEvaluationOrder()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder callee = builder.Function("Count", IrType.U32);
        IrVariableId n = callee.Parameter("n", IrType.U32);
        IrVariableId i = callee.Local("i", IrType.U32);
        callee.Define(Block(Assign(i, U32(0)), While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1)))), Return(Read(i))));
        IrFunctionBuilder root = builder.Function("Guarded", IrType.Bool);
        IrVariableId enabled = root.Parameter("enabled", IrType.Bool);
        IrVariableId limit = root.Parameter("limit", IrType.U32);
        root.Define(Block(Return(OrElse(Read(enabled), Equal(Call(callee.Id, Read(limit)), U32(0))))));
        IrFunctionBuilder first = builder.Function("TrapFirst", IrType.U32);
        first.Define(Block(Return(Add(Divide(U32(1), U32(0)), Call(callee.Id, U32(3))))));
        IrFunctionBuilder second = builder.Function("CutoffFirst", IrType.U32);
        second.Define(Block(Return(Add(Call(callee.Id, U32(3)), Divide(U32(1), U32(0))))));
        IrProgram before = builder.Build();
        IrProgram after = IrOptimizer.Optimize(before);
        Assert.Equal(IrSmtVerifier.BoundedStatus.BoundExceeded,
            IrSmtVerifier.CheckBoundedEquivalent(before.Resolve(root.Id), after.Resolve(root.Id), 2, before, after).Status);

        IrSmtVerifier.AssertMatchesInterpreter(before, root.Id, [Bool(true), U32(uint.MaxValue)], 2);
        IrSmtVerifier.AssertMatchesInterpreter(before, root.Id, [Bool(false), U32(2)], 2);
        IrSmtVerifier.AssertBoundedEquivalent(before.Resolve(first.Id), after.Resolve(first.Id), 2, before, after);
        Assert.Equal(IrSmtVerifier.BoundedStatus.BoundExceeded,
            IrSmtVerifier.CheckBoundedEquivalent(before.Resolve(second.Id), after.Resolve(second.Id), 2, before, after).Status);
    }

    [Fact]
    public void Optimize_ContinueInLoop_RetestsConditionAndPreservesTraps()
    {
        IrVariableId skip = new IrVariableId(0, IrType.Bool);
        IrVariableId i = new IrVariableId(1, IrType.U32);
        IrFunction before = new IrFunction("ConditionTrap", IrType.U32, [new IrVariable("skip", IrType.Bool)], [new IrVariable("i", IrType.U32)],
            Block(Assign(i, U32(0)),
                While(Less(Divide(U32(12), Subtract(U32(3), Read(i))), U32(100)),
                    Assign(i, Add(Read(i), U32(1))), If(Read(skip), new IrContinueStatement()), Return(Read(i))), Return(Read(i))));

        IrSmtVerifier.AssertBoundedEquivalent(before, IrOptimizer.Optimize(before), 3);
        IrProgram program = new IrProgram([before]);
        IrSmtVerifier.AssertMatchesInterpreter(program, new IrFunctionId(0, IrType.U32), [Bool(false)], 3);
        IrSmtVerifier.AssertMatchesInterpreter(program, new IrFunctionId(0, IrType.U32), [Bool(true)], 3);
    }

    [Fact]
    public void CheckBoundedEquivalent_UnsafeHoistingAndChangedControl_ReturnsCounterexample()
    {
        IrVariable[] parameters = [new IrVariable("enabled", IrType.Bool), new IrVariable("x", IrType.U32), new IrVariable("divisor", IrType.U32)];
        IrVariable[] locals = [new IrVariable("i", IrType.U32), new IrVariable("acc", IrType.U32)];
        IrVariableId enabled = new IrVariableId(0, IrType.Bool);
        IrVariableId x = new IrVariableId(1, IrType.U32);
        IrVariableId divisor = new IrVariableId(2, IrType.U32);
        IrVariableId i = new IrVariableId(3, IrType.U32);
        IrVariableId acc = new IrVariableId(4, IrType.U32);
        IrExpression division = Divide(Read(x), Read(divisor));
        IrExpression condition = Less(Read(i), U32(2));
        IrStatement increment = Assign(i, Add(Read(i), U32(1)));
        (IrBlock Before, IrBlock After)[] pairs =
        [
            (Block(While(Read(enabled), Assign(acc, division), new IrBreakStatement()), Return(Read(x))),
             Block(Assign(acc, division), While(Read(enabled), new IrBreakStatement()), Return(Read(x)))),
            (Block(Assign(i, U32(0)), While(condition, increment, new IrBreakStatement()), Return(Read(i))),
             Block(Assign(i, U32(0)), While(condition, increment, new IrContinueStatement()), Return(Read(i)))),
            (Block(Assign(i, U32(0)), Assign(acc, U32(0)), While(condition, increment, new IrContinueStatement(), Assign(acc, U32(1))), Return(Read(acc))),
             Block(Assign(i, U32(0)), Assign(acc, U32(0)), While(condition, increment, Assign(acc, U32(1))), Return(Read(acc)))),
            (Block(Assign(i, U32(0)), Assign(acc, U32(0)), While(condition, increment, Assign(acc, Add(Read(acc), Read(i)))), Return(Read(acc))),
             Block(Assign(i, U32(0)), Assign(acc, U32(0)), While(condition, increment, Assign(acc, Add(Read(acc), U32(0)))), Return(Read(acc))))
        ];

        foreach ((IrBlock before, IrBlock after) in pairs)
        {
            IrSmtVerifier.BoundedResult result = IrSmtVerifier.CheckBoundedEquivalent(new IrFunction("F", IrType.U32, parameters, locals, before), new IrFunction("F", IrType.U32, parameters, locals, after), 2);
            Assert.Equal(IrSmtVerifier.BoundedStatus.Counterexample, result.Status);
        }
    }

    [Fact]
    public void CheckBoundedEquivalent_OneOrTwoSidedCutoffs_ReturnsBoundExceeded()
    {
        IrFunction before = CountingLoop(3, U32(0));
        IrFunction after = CountingLoop(4, U32(1));
        Assert.Equal(IrSmtVerifier.BoundedStatus.BoundExceeded, IrSmtVerifier.CheckBoundedEquivalent(before, after, 2).Status);
        Assert.Equal(IrSmtVerifier.BoundedStatus.BoundExceeded, IrSmtVerifier.CheckBoundedEquivalent(before, after, 3).Status);
        Assert.Equal(IrSmtVerifier.BoundedStatus.Counterexample, IrSmtVerifier.CheckBoundedEquivalent(before, after, 4).Status);
    }

    [Fact]
    public void CheckBoundedEquivalent_SymbolicIterationCount_ReturnsBoundExceeded()
    {
        IrVariableId n = new IrVariableId(0, IrType.U32);
        IrVariableId i = new IrVariableId(1, IrType.U32);
        IrFunction function = new IrFunction("Symbolic", IrType.U32, [new IrVariable("n", IrType.U32)], [new IrVariable("i", IrType.U32)],
            Block(Assign(i, U32(0)), While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1)))), Return(Read(i))));

        IrSmtVerifier.BoundedResult result = IrSmtVerifier.CheckBoundedEquivalent(function, IrOptimizer.Optimize(function), 2);
        Assert.Equal(IrSmtVerifier.BoundedStatus.BoundExceeded, result.Status);

        IrFunction infinite = new IrFunction("Infinite", IrType.U32, [], [], Block(While(Bool(true), new IrContinueStatement()), Return(U32(0))));
        Assert.Equal(IrSmtVerifier.BoundedStatus.BoundExceeded, IrSmtVerifier.CheckBoundedEquivalent(infinite, infinite, 2).Status);
    }

    private static IrFunction CountingLoop(uint count, IrExpression result)
    {
        IrVariableId i = new IrVariableId(0, IrType.U32);
        return new IrFunction("Count", IrType.U32, [], [new IrVariable("i", IrType.U32)],
            Block(Assign(i, U32(0)), While(Less(Read(i), U32(count)), Assign(i, Add(Read(i), U32(1)))), Return(result)));
    }
}