using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

public sealed class IrOptimizerLoopMotionSmtTests
{
    [Theory]
    [MemberData(nameof(IrOptimizerSmtTests.IntegerTypes), MemberType = typeof(IrOptimizerSmtTests))]
    public void Optimize_InvariantCodeMotion_PreservesBoundedIntegerLoops(IrTypeKind kind)
    {
        IrType type = IrType.Scalar(kind);
        IrVariableId x = new IrVariableId(0, type);
        IrVariableId y = new IrVariableId(1, type);
        IrVariableId n = new IrVariableId(2, IrType.U32);
        IrVariableId i = new IrVariableId(3, IrType.U32);
        IrVariableId acc = new IrVariableId(4, type);
        IrExpression invariant = Xor(Multiply(And(Read(x), IntegerBits(type, 3)), IntegerBits(type, 3)), And(Read(y), IntegerBits(type, 7)));
        IrFunction before = new IrFunction("Invariant", type,
            [new IrVariable("x", type), new IrVariable("y", type), new IrVariable("n", IrType.U32)],
            [new IrVariable("i", IrType.U32), new IrVariable("acc", type)],
            Block(Assign(i, U32(0)), Assign(acc, IntegerBits(type, 0)),
                While(Less(Read(i), And(Read(n), U32(3))), Assign(acc, Add(Read(acc), invariant)), Assign(i, Add(Read(i), U32(1)))), Return(Read(acc))));

        IrFunction after = IrOptimizer.Optimize(before);
        Assert.True(after.Locals.Count > before.Locals.Count);
        IrSmtVerifier.AssertBoundedEquivalent(before, after, 3);
        IrSmtVerifier.AssertBoundedEquivalent(before, IrOptimizer.Optimize(after), 3);
    }

    [Fact]
    public void Optimize_LoopCarriedProducts_PreservesTrapsAndEffects()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId mark = builder.ExternalFunction("Mark", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionBuilder function = builder.Function("Products", IrType.I8);
        IrVariableId seed = function.Parameter("seed", IrType.I8);
        IrVariableId value = function.Local("value", IrType.I8);
        IrVariableId iteration = function.Local("iteration", IrType.U32);
        IrVariableId observed = function.Local("observed", IrType.U32);
        function.Define(Block(Assign(value, Read(seed)), Assign(iteration, U32(0)),
            new IrLoopStatement(Less(Read(iteration), U32(3)), Block(
                Assign(iteration, Add(Read(iteration), U32(1))),
                If(Equal(Read(iteration), U32(1)), new IrContinueStatement()),
                Assign(value, Multiply(Read(value), Read(value))),
                Assign(observed, Call(mark, Convert(IrType.U32, Read(value)))),
                If(Equal(Read(value), new IrI8Literal(1)), new IrBreakStatement()))),
            Return(Read(value))));

        IrProgram before = builder.Build();
        IrProgram once = IrOptimizer.Optimize(before);
        IrProgram twice = IrOptimizer.Optimize(once);
        IrSmtVerifier.AssertBoundedEquivalent(before.Resolve(function.Id), once.Resolve(function.Id), 3, before, once);
        IrSmtVerifier.AssertBoundedEquivalent(before.Resolve(function.Id), twice.Resolve(function.Id), 3, before, twice);

        IrLiteral[][] cases = new sbyte[] { sbyte.MinValue, -4, -1, 0, 1, 2, 3, 4, sbyte.MaxValue }
                              .Select(input => new IrLiteral[] { new IrI8Literal(input) }).ToArray();

        foreach (IrProgram program in new[] { before, once, twice })
        {
            IrSmtVerifier.AssertMatchesInterpreterCases(program, function.Id, cases, 3,
                (_, arguments) => (IrU32Literal)arguments[0]);
        }
    }

    [Fact]
    public void Optimize_NestedLoopControlFlow_KeepsBreakContinueAndReturnScopes()
    {
        IrVariableId x = new IrVariableId(0, IrType.U32);
        IrVariableId n = new IrVariableId(1, IrType.U32);
        IrVariableId m = new IrVariableId(2, IrType.U32);
        IrVariableId skip = new IrVariableId(3, IrType.Bool);
        IrVariableId stop = new IrVariableId(4, IrType.Bool);
        IrVariableId early = new IrVariableId(5, IrType.Bool);
        IrVariableId i = new IrVariableId(6, IrType.U32);
        IrVariableId j = new IrVariableId(7, IrType.U32);
        IrVariableId acc = new IrVariableId(8, IrType.U32);
        IrExpression invariant = Xor(Multiply(Read(x), U32(3)), U32(7));
        IrFunction before = new IrFunction("Nested", IrType.U32,
            [
                new IrVariable("x", IrType.U32), new IrVariable("n", IrType.U32), new IrVariable("m", IrType.U32),
                new IrVariable("skip", IrType.Bool), new IrVariable("stop", IrType.Bool), new IrVariable("early", IrType.Bool)
            ],
            [new IrVariable("i", IrType.U32), new IrVariable("j", IrType.U32), new IrVariable("acc", IrType.U32)],
            Block(Assign(i, U32(0)), Assign(acc, U32(0)),
                While(Less(Read(i), And(Read(n), U32(3))),
                    Assign(i, Add(Read(i), U32(1))),
                    If(AndAlso(Read(skip), Equal(Read(i), U32(1))), new IrContinueStatement()),
                    Assign(j, U32(0)),
                    While(Less(Read(j), And(Read(m), U32(3))),
                        Assign(j, Add(Read(j), U32(1))),
                        If(AndAlso(Read(skip), Equal(Read(j), U32(1))), new IrContinueStatement()),
                        If(AndAlso(Read(stop), Equal(Read(j), U32(2))), new IrBreakStatement()),
                        If(AndAlso(Read(early), Equal(Read(i), U32(2))), Return(Add(Read(acc), Read(x)))),
                        Assign(acc, Add(Read(acc), invariant))),
                    If(AndAlso(Read(stop), Equal(Read(i), U32(2))), new IrBreakStatement()),
                    Assign(acc, Add(Read(acc), Read(i)))), Return(Read(acc))));

        IrFunction after = IrOptimizer.Optimize(before);
        IrSmtVerifier.AssertBoundedEquivalent(before, after, 3);
        IrProgram program = new IrProgram([before]);

        bool[] flags = [false, true];
        IrLiteral[][] cases = (from iterations in new[] { 0U, 3U }
                               from inner in new[] { 0U, 3U }
                               from skipping in flags
                               from stopping in flags
                               from returning in flags
                               select new IrLiteral[] { U32(5), U32(iterations), U32(inner), Bool(skipping), Bool(stopping), Bool(returning) }).ToArray();

        IrSmtVerifier.AssertMatchesInterpreterCases(program, new IrFunctionId(0, IrType.U32), cases, 3);
    }
}