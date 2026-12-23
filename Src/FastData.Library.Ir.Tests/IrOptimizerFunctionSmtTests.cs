using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

public sealed class IrOptimizerFunctionSmtTests
{
    [Fact]
    public void Optimize_BranchesWithReturnsAndTraps_KeepsPathsSeparate()
    {
        IrVariableId condition = new IrVariableId(0, IrType.Bool);
        IrVariableId early = new IrVariableId(1, IrType.Bool);
        IrVariableId x = new IrVariableId(2, IrType.U32);
        IrVariableId y = new IrVariableId(3, IrType.U32);
        IrVariableId count = new IrVariableId(4, IrType.I32);
        IrVariableId value = new IrVariableId(5, IrType.U32);
        IrFunction function = new IrFunction("Branches", IrType.U32,
            [new IrVariable("condition", IrType.Bool), new IrVariable("early", IrType.Bool), new IrVariable("x", IrType.U32), new IrVariable("y", IrType.U32), new IrVariable("count", IrType.I32)],
            [new IrVariable("value", IrType.U32)],
            Block(Assign(value, U32(7)),
                IfElse(Read(condition),
                    Block(Assign(value, Divide(Read(x), Read(y))), If(Read(early), Return(Add(Read(value), U32(1)))), Assign(value, ShiftLeft(Read(value), Read(count)))),
                    Block(If(Read(early), Return(Read(x))), Assign(value, U32(9)))),
                Assign(value, Add(Read(value), Read(x))), Return(Read(value))));

        IrSmtVerifier.AssertEquivalent(function, IrOptimizer.Optimize(function));
        IrProgram program = new IrProgram([function]);

        foreach (bool choose in new[] { false, true })
        {
            foreach (bool exit in new[] { false, true })
            {
                foreach (uint divisor in new[] { 0U, 2U })
                {
                    foreach (int shift in new[] { 0, 32 })
                        AssertMatchesInterpreter(program, new IrFunctionId(0, IrType.U32), [Bool(choose), Bool(exit), U32(10), U32(divisor), I32(shift)]);
                }
            }
        }
    }

    [Fact]
    public void CheckEquivalent_ConstantBytePredicate_RequiresConversionTrapAndCallOrder()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId mark = builder.ExternalFunction("Mark", new IrFunctionSignature(IrType.U32, []));
        IrFunctionBuilder function = builder.Function("Mask", IrType.Bool);
        IrVariableId unit = function.Parameter("unit", IrType.U8);
        IrVariableId observed = function.Local("observed", IrType.U32);
        IrVariableId converted = function.Local("converted", IrType.U8);
        IrExpression value = Convert(IrType.U8, Convert(IrType.Char(IrCharacterKind.Ascii), Read(unit)));
        IrLiteral one = new IrU8Literal(1);
        IrExpression predicate = Greater(Xor(value, And(Or(value, one), value)), one);
        IrStatement effect = Assign(observed, Call(mark));
        IrStatement conversion = Assign(converted, value);
        function.Define(Block(effect, Return(predicate)));
        IrProgram before = builder.Build();
        IrFunction declaration = before.Resolve(function.Id);

        IrProgram WithBody(IrBlock body) => new IrProgram([
            before.Callables[0],
            new IrFunction(declaration.Name, declaration.ReturnType, declaration.Parameters, declaration.Locals, body)
        ]);

        IrProgram simplified = WithBody(Block(effect, conversion, Return(Bool(false))));
        IrProgram removedTrap = WithBody(Block(effect, Return(Bool(false))));
        IrProgram reordered = WithBody(Block(conversion, effect, Return(Bool(false))));

        IrSmtVerifier.AssertEquivalent(before.Resolve(function.Id), simplified.Resolve(function.Id), before, simplified);
        Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(before.Resolve(function.Id), removedTrap.Resolve(function.Id), before, removedTrap).Status);
        Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(before.Resolve(function.Id), reordered.Resolve(function.Id), before, reordered).Status);

        foreach (IrProgram program in new[] { before, simplified, removedTrap, reordered })
        {
            uint observation = 77;
            IrLiteral[][] cases = new byte[] { 0, 127, 128, 255 }.Select(input => new IrLiteral[] { new IrU8Literal(input) }).ToArray();
            IrSmtVerifier.AssertMatchesInterpreterCases(program, function.Id, cases, handler: (_, _) => U32(observation++));
        }
    }

    [Fact]
    public void CheckEquivalent_StaleCopiesLostReturnsAndChangedTraps_ReturnsCounterexample()
    {
        IrVariable[] parameters = [new IrVariable("condition", IrType.Bool), new IrVariable("x", IrType.U32), new IrVariable("divisor", IrType.U32), new IrVariable("count", IrType.I32)];
        IrVariable[] locals = [new IrVariable("a", IrType.U32)];
        IrVariableId condition = new IrVariableId(0, IrType.Bool);
        IrVariableId x = new IrVariableId(1, IrType.U32);
        IrVariableId divisor = new IrVariableId(2, IrType.U32);
        IrVariableId count = new IrVariableId(3, IrType.I32);
        IrVariableId a = new IrVariableId(4, IrType.U32);
        IrExpression division = Divide(Read(x), Read(divisor));
        IrExpression shift = ShiftLeft(Read(x), Read(count));
        (IrBlock Before, IrBlock After)[] pairs =
        [
            (Block(Assign(a, Read(x)), Assign(x, U32(7)), Return(Read(a))), Block(Assign(x, U32(7)), Return(Read(x)))),
            (Block(Assign(a, shift), Return(Read(x))), Block(Return(Read(x)))),
            (Block(Assign(a, division), Assign(a, shift), Return(Read(a))), Block(Assign(a, shift), Assign(a, division), Return(Read(a)))),
            (Block(If(Read(condition), Return(U32(1))), Return(U32(2))), Block(Return(U32(2)))),
            (Block(If(Read(condition), Assign(a, division)), Return(Read(x))), Block(Assign(a, division), Return(Read(x))))
        ];

        foreach ((IrBlock before, IrBlock after) in pairs)
        {
            IrSmtVerifier.Result result = IrSmtVerifier.CheckEquivalent(new IrFunction("Before", IrType.U32, parameters, locals, before),
                new IrFunction("After", IrType.U32, parameters, locals, after));

            Assert.Equal(Status.SATISFIABLE, result.Status);
        }
    }

    [Theory]
    [MemberData(nameof(IrOptimizerSmtTests.IntegerTypes), MemberType = typeof(IrOptimizerSmtTests))]
    public void Optimize_DataflowPasses_PreservesAllIntegerInputs(IrTypeKind kind)
    {
        IrType type = IrType.Scalar(kind);
        IrVariable[] parameters = [new IrVariable("x", type), new IrVariable("y", type), new IrVariable("condition", IrType.Bool)];
        IrVariable[] locals = [new IrVariable("a", type), new IrVariable("b", type), new IrVariable("dead", type)];
        IrVariableId x = new IrVariableId(0, type);
        IrVariableId y = new IrVariableId(1, type);
        IrVariableId condition = new IrVariableId(2, IrType.Bool);
        IrVariableId a = new IrVariableId(3, type);
        IrVariableId b = new IrVariableId(4, type);
        IrVariableId dead = new IrVariableId(5, type);
        IrLiteral zero = IntegerBits(type, 0);
        IrLiteral one = IntegerBits(type, 1);
        IrExpression common = Xor(Add(And(Read(x), IntegerBits(type, 7)), And(Read(y), IntegerBits(type, 7))), IntegerBits(type, 3));
        IrBlock[] bodies =
        [
            Block(Assign(a, Read(x)), Assign(b, Add(Read(a), one)), Assign(x, Read(y)), Assign(a, zero), Return(Add(Read(b), Read(x)))),
            Block(Return(Add(common, common))),
            Block(Assign(a, common), IfElse(Read(condition), Block(Assign(b, common)), Block(Assign(b, Read(x)))), Return(Add(Read(a), Read(b)))),
            Block(Assign(a, Read(x)), IfElse(Read(condition), Block(Assign(x, Read(y))), Block(Assign(a, Read(y)))), Return(Add(Read(a), Read(x)))),
            Block(Assign(dead, Add(Read(x), one)), Assign(dead, zero), If(Read(condition), Return(Read(y))), Return(Read(x)))
        ];

        foreach (IrBlock body in bodies)
        {
            IrFunction before = new IrFunction("Dataflow", type, parameters, locals, body);
            IrFunction once = IrOptimizer.Optimize(before);
            IrFunction twice = IrOptimizer.Optimize(once);
            IrSmtVerifier.AssertEquivalent(before, once);
            IrSmtVerifier.AssertEquivalent(before, twice);
        }
    }

    [Fact]
    public void Optimize_DefinedCalls_KeepsSeparateFramesAndArgumentFailures()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder leaf = builder.Function("Leaf", IrType.U32);
        IrVariableId input = leaf.Parameter("input", IrType.U32);
        IrVariableId work = leaf.Local("work", IrType.U32);
        leaf.Define(Block(Assign(work, Add(Read(input), U32(1))), If(Less(Read(input), U32(5)), Return(Read(work))), Return(Xor(Read(work), U32(3)))));
        IrFunctionBuilder middle = builder.Function("Middle", IrType.U32);
        IrVariableId nested = middle.Parameter("nested", IrType.U32);
        middle.Define(Block(Return(Call(leaf.Id, Add(Call(leaf.Id, Read(nested)), U32(1))))));
        IrFunctionBuilder root = builder.Function("Root", IrType.U32);
        IrVariableId x = root.Parameter("x", IrType.U32);
        IrVariableId y = root.Parameter("y", IrType.U32);
        IrVariableId count = root.Parameter("count", IrType.I32);
        IrVariableId result = root.Local("result", IrType.U32);
        root.Define(Block(Assign(result, Call(middle.Id, Divide(Read(x), Read(y)))), Return(Add(Read(result), Call(leaf.Id, ShiftLeft(Read(x), Read(count)))))));
        IrProgram before = builder.Build();
        IrProgram after = IrOptimizer.Optimize(before);
        IrSmtVerifier.AssertEquivalent(before.Resolve(root.Id), after.Resolve(root.Id), before, after);

        foreach (uint inputValue in new[] { 0U, 5U, uint.MaxValue })
        {
            foreach (uint divisor in new[] { 0U, 2U })
            {
                foreach (int shift in new[] { 1, 32 })
                    AssertMatchesInterpreter(before, root.Id, [U32(inputValue), U32(divisor), I32(shift)]);
            }
        }
    }

    [Fact]
    public void Optimize_BooleanAndCharacterParameters_KeepsDomains()
    {
        IrType character = IrType.Char(IrCharacterKind.Ascii);
        IrVariableId condition = new IrVariableId(0, IrType.Bool);
        IrVariableId c = new IrVariableId(1, character);
        IrVariableId unit = new IrVariableId(2, IrType.U8);
        IrVariableId result = new IrVariableId(3, character);
        IrFunction function = new IrFunction("Character", IrType.Bool,
            [new IrVariable("condition", IrType.Bool), new IrVariable("character", character), new IrVariable("unit", IrType.U8)], [new IrVariable("result", character)],
            Block(IfElse(Read(condition), Block(Assign(result, Read(c))), Block(Assign(result, Convert(character, Read(unit))))), Return(Equal(Read(result), Read(c)))));

        IrSmtVerifier.AssertEquivalent(function, IrOptimizer.Optimize(function));
        IrProgram program = new IrProgram([function]);

        foreach (bool choose in new[] { false, true })
        {
            foreach (byte input in new byte[] { 65, 127, 128 })
                AssertMatchesInterpreter(program, new IrFunctionId(0, IrType.Bool), [Bool(choose), new IrCharLiteral(IrCharacterKind.Ascii, 65), new IrU8Literal(input)]);
        }
    }

    private static void AssertMatchesInterpreter(IrProgram program, IrFunctionId id, IrLiteral[] arguments) => IrSmtVerifier.AssertMatchesInterpreter(program, id, arguments);
}