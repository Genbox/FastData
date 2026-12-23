using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

public sealed class IrOptimizerExternalSmtTests
{
    [Fact]
    public void CheckEquivalent_ArgumentTrapsAndShortCircuitGuards_PreservesEffectPrefixes()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId mark = builder.ExternalFunction("Mark", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionId pair = builder.ExternalFunction("Pair", new IrFunctionSignature(IrType.U32, [IrType.U32, IrType.U32]));
        IrFunctionBuilder function = builder.Function("Arguments", IrType.U32);
        IrVariableId saved = function.Local("saved", IrType.U32);
        function.Define(Block(Return(U32(0))));
        IrProgram template = builder.Build();
        IrExpression failure = Divide(U32(1), U32(0));
        (IrBlock Before, IrBlock After)[] equivalent =
        [
            (Block(Return(Call(pair, failure, Call(mark, U32(1))))), Block(Return(failure))),
            (Block(Return(Call(pair, Call(mark, U32(1)), failure))), Block(Assign(saved, Call(mark, U32(1))), Return(failure))),
            (Block(Return(Index(new IrNullLiteral(IrType.ArrayOf(IrType.U32)), Convert(IrType.I32, Call(mark, U32(1)))))),
             Block(Assign(saved, Call(mark, U32(1))), Return(Index(new IrNullLiteral(IrType.ArrayOf(IrType.U32)), I32(0)))))
        ];

        foreach ((IrBlock a, IrBlock b) in equivalent)
        {
            IrProgram before = WithBody(template, function.Id, a);
            IrProgram after = WithBody(template, function.Id, b);
            IrSmtVerifier.AssertEquivalent(before.Resolve(function.Id), after.Resolve(function.Id), before, after);
            IrSmtVerifier.AssertMatchesInterpreter(before, function.Id, [], handler: (_, arguments) => U32(((IrU32Literal)arguments[0]).Value));
        }

        IrProgram oldOrder = WithBody(template, function.Id, Block(Return(Add(failure, Call(mark, U32(1))))));
        IrProgram newOrder = WithBody(template, function.Id, Block(Return(Add(Call(mark, U32(1)), failure))));
        Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(oldOrder.Resolve(function.Id), newOrder.Resolve(function.Id), oldOrder, newOrder).Status);

        IrFunctionBuilder guarded = builder.Function("Guarded", IrType.Bool);
        IrVariableId enabled = guarded.Parameter("enabled", IrType.Bool);
        IrExpression repeated = Call(mark, U32(0));
        guarded.Define(Block(Return(AndAlso(Read(enabled), Greater(Add(repeated, repeated), U32(0))))));
        IrProgram source = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(source);
        IrSmtVerifier.AssertEquivalent(source.Resolve(guarded.Id), optimized.Resolve(guarded.Id), source, optimized);

        foreach (bool condition in new[] { false, true })
        {
            uint calls = 0;
            IrSmtVerifier.AssertMatchesInterpreter(source, guarded.Id, [Bool(condition)], handler: (_, _) => U32(++calls));
        }

        IrProgram throwing = WithBody(template, function.Id, Block(Return(Call(pair, Call(mark, U32(13)), Call(mark, U32(2))))));
        IrSmtVerifier.AssertMatchesInterpreter(throwing, function.Id, [], handler: (_, _) => throw new FormatException("external trap"));
    }

    [Theory]
    [InlineData(IrFunctionEffects.None)]
    [InlineData(IrFunctionEffects.Pure)]
    [InlineData(IrFunctionEffects.Pure | IrFunctionEffects.Total)]
    [InlineData(IrFunctionEffects.Total)]
    public void Optimize_ExternalCallEffects_FollowsPurityAndTotalityContracts(IrFunctionEffects effects)
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId call = builder.ExternalFunction("Read", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionBuilder function = builder.Function("Reuse", IrType.U32);
        IrVariableId x = function.Parameter("x", IrType.U32);
        IrVariableId enabled = function.Parameter("enabled", IrType.Bool);
        IrVariableId first = function.Local("first", IrType.U32);
        IrVariableId dead = function.Local("dead", IrType.U32);
        function.Define(Block(Assign(first, Call(call, Read(x))), Assign(dead, Call(call, Read(x))),
            If(Read(enabled), Return(Add(Read(first), Call(call, Read(x))))), Return(Read(first))));

        IrProgram before = builder.Build();
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = _ => effects };

        IrProgram after = IrOptimizer.Optimize(before, options);
        IrSmtVerifier.AssertEquivalent(before.Resolve(function.Id), after.Resolve(function.Id), before, after, options);
        IrProgram twice = IrOptimizer.Optimize(after, options);
        IrSmtVerifier.AssertEquivalent(before.Resolve(function.Id), twice.Resolve(function.Id), before, twice, options);

        foreach (IrProgram program in new[] { before, after })
        {
            foreach (uint value in new[] { 0U, 3U, 17U })
            {
                foreach (bool condition in new[] { false, true })
                {
                    IrSmtVerifier.AssertMatchesInterpreter(program, function.Id, [U32(value), Bool(condition)], handler: Handler(effects), options: options,
                        assumeSourceReadStability: ReferenceEquals(program, before));
                }
            }
        }

        IrProgram discard = WithBody(before, function.Id, Block(Assign(dead, Call(call, Read(x))), Return(U32(0))));
        IrProgram removed = WithBody(before, function.Id, Block(Return(U32(0))));
        bool total = (effects & (IrFunctionEffects.Pure | IrFunctionEffects.Total)) == (IrFunctionEffects.Pure | IrFunctionEffects.Total);
        Assert.Equal(total ? Status.UNSATISFIABLE : Status.SATISFIABLE,
            IrSmtVerifier.CheckEquivalent(discard.Resolve(function.Id), removed.Resolve(function.Id), discard, removed, options).Status);
    }

    [Theory]
    [InlineData(IrFunctionEffects.None)]
    [InlineData(IrFunctionEffects.Pure)]
    [InlineData(IrFunctionEffects.Pure | IrFunctionEffects.Total)]
    public void Optimize_ExternalCallsInLoops_ProvesBoundedEquivalence(IrFunctionEffects effects)
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId call = builder.ExternalFunction("Read", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionBuilder function = builder.Function("Loop", IrType.U32);
        IrVariableId n = function.Parameter("n", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId sum = function.Local("sum", IrType.U32);
        function.Define(Block(Assign(i, U32(0)), Assign(sum, U32(0)), While(Less(Read(i), And(Read(n), U32(3))),
            Assign(sum, Add(Read(sum), Call(call, U32(0)))), Assign(i, Add(Read(i), U32(1)))), Return(Read(sum))));

        IrProgram before = builder.Build();
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = _ => effects };

        IrProgram after = IrOptimizer.Optimize(before, options);
        IrSmtVerifier.AssertBoundedEquivalent(before.Resolve(function.Id), after.Resolve(function.Id), 3, before, after, options);

        foreach (IrProgram program in new[] { before, after })
        {
            foreach (uint count in new[] { 0U, 1U, 3U })
            {
                IrSmtVerifier.AssertMatchesInterpreter(program, function.Id, [U32(count)], 3, Handler(effects), options,
                    ReferenceEquals(program, before));
            }
        }
    }

    [Theory]
    [InlineData(IrFunctionEffects.None)]
    [InlineData(IrFunctionEffects.Pure)]
    [InlineData(IrFunctionEffects.Pure | IrFunctionEffects.Total)]
    public void Encode_ExternalCall_DistinguishesNonterminationFromBoundExhaustion(IrFunctionEffects effects)
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId call = builder.ExternalFunction("Call", new IrFunctionSignature(IrType.U32, []));
        IrFunctionBuilder function = builder.Function("Run", IrType.U32);
        function.Define(Block(Return(Call(call))));
        IrProgram program = builder.Build();
        using Context context = new Context();
        IrSmtEncoder inputs = new IrSmtEncoder(context, program: program);
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = _ => effects };

        IrSmtExternalModel externals = new IrSmtExternalModel(context, inputs, program, options);
        IrSmtFunctionEncoder.Outcome outcome = new IrSmtFunctionEncoder(context, inputs, program, externalModel: externals).Encode(program.Resolve(function.Id));
        using Solver solver = context.MkSolver();
        using Params parameters = context.MkParams();
        parameters.Add("timeout", IrSmtSolver.TimeoutMilliseconds);
        solver.Parameters = parameters;
        solver.Assert(inputs.Assumptions.ToArray());
        solver.Assert(context.MkEq(outcome.Value.Trap, context.MkInt(4)), context.MkNot(outcome.BoundExceeded), context.MkNot(outcome.Returned));
        Assert.Equal(effects == (IrFunctionEffects.Pure | IrFunctionEffects.Total) ? Status.UNSATISFIABLE : Status.SATISFIABLE, solver.Check());
    }

    [Fact]
    public void AssertEquivalent_SourceExpressionReads_KeepsStabilityIndependentOfTarget()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId read = builder.ExternalFunction("Read", new IrFunctionSignature(IrType.U32, []));
        IrFunctionId effect = builder.ExternalFunction("Effect", new IrFunctionSignature(IrType.U32, []));
        IrFunctionBuilder function = builder.Function("Stable", IrType.U32);
        function.Define(Block(Return(Xor(Call(read), Xor(Call(effect), Call(read))))));
        IrProgram before = builder.Build();
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = id => id == read ? IrFunctionEffects.Pure | IrFunctionEffects.Total : IrFunctionEffects.None };

        IrProgram after = IrOptimizer.Optimize(before, options);
        IrSmtVerifier.AssertEquivalent(before.Resolve(function.Id), after.Resolve(function.Id), before, after, options);
        IrProgram expected = WithBody(before, function.Id, Block(Return(Call(effect))));
        IrSmtVerifier.AssertEquivalent(before.Resolve(function.Id), expected.Resolve(function.Id), before, expected, options);
        IrProgram unchanged = WithBody(before, function.Id, Block(Return(Xor(Call(read), Call(read)))));
        IrProgram zero = WithBody(before, function.Id, Block(Return(U32(0))));
        IrSmtVerifier.AssertEquivalent(unchanged.Resolve(function.Id), zero.Resolve(function.Id), unchanged, zero, options);
        uint effects = 0;
        IrSmtVerifier.AssertMatchesInterpreter(before, function.Id, [], handler: (declaration, _) =>
            declaration.Symbol == "Effect" ? U32(++effects) : U32(7), options: options);
    }

    [Theory]
    [InlineData(IrTextEncoding.Utf8)]
    [InlineData(IrTextEncoding.Utf16)]
    public void Optimize_TypedExternalResults_PreservesEncodedStringsRecordsAndFloatBits(IrTextEncoding encoding)
    {
        IrProgramBuilder builder = new IrProgramBuilder(encoding);
        IrRecordId record = builder.DeclareRecord("Result");
        builder.AddField(record, "text", IrType.String);
        builder.AddField(record, "bits", IrType.F64);
        IrType resultType = IrType.Record(record);
        IrFunctionId call = builder.ExternalFunction("Make", new IrFunctionSignature(resultType, [IrType.String]));
        IrFunctionBuilder function = builder.Function("Read", resultType);
        IrVariableId input = function.Parameter("text", IrType.String);
        IrVariableId first = function.Local("first", resultType);
        IrVariableId second = function.Local("second", resultType);
        function.Define(Block(Assign(first, Call(call, Read(input))), Assign(second, Call(call, Read(input))), Return(Read(second))));
        IrProgram before = builder.Build();
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = _ => IrFunctionEffects.Pure | IrFunctionEffects.Total };

        IrProgram after = IrOptimizer.Optimize(before, options);
        IrSmtVerifier.AssertEquivalent(before.Resolve(function.Id), after.Resolve(function.Id), before, after, options);

        foreach (IrProgram program in new[] { before, after })
        {
            foreach (IrLiteral text in new IrLiteral[] { new IrNullLiteral(IrType.String), new IrStringLiteral(""), new IrStringLiteral("😀\0") })
            {
                IrSmtVerifier.AssertMatchesInterpreter(program, function.Id, [text], handler: (_, arguments) =>
                        new IrRecordLiteral(record, [arguments[0], new IrF64Literal(0x7FF0123456789ABC)]), options: options,
                    assumeSourceReadStability: ReferenceEquals(program, before));
            }
        }
    }

    [Fact]
    public void CheckEquivalent_UnknownEffectsBetweenPureReads_AllowsChangedReads()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId read = builder.ExternalFunction("Read", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionId write = builder.ExternalFunction("Write", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionBuilder nested = builder.Function("Change", IrType.U32);
        nested.Define(Block(Return(Call(write, U32(1)))));
        IrFunctionBuilder function = builder.Function("Memory", IrType.U32);
        IrVariableId a = function.Local("a", IrType.U32);
        IrVariableId b = function.Local("b", IrType.U32);
        IrVariableId dead = function.Local("dead", IrType.U32);
        function.Define(Block(Assign(a, Call(read, U32(0))), Assign(dead, Call(nested.Id)), Assign(b, Call(read, U32(0))), Return(Xor(Read(a), Read(b)))));
        IrFunctionBuilder wrapper = builder.Function("Wrapper", IrType.U32);
        wrapper.Define(Block(Return(Call(function.Id))));
        IrProgram before = builder.Build();
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = id => id == read ? IrFunctionEffects.Pure | IrFunctionEffects.Total : IrFunctionEffects.None };

        IrProgram after = IrOptimizer.Optimize(before, options);
        IrSmtVerifier.AssertEquivalent(before.Resolve(function.Id), after.Resolve(function.Id), before, after, options);
        IrProgram incorrect = WithBody(before, function.Id, Block(Assign(a, Call(read, U32(0))), Assign(dead, Call(nested.Id)), Return(U32(0))));
        Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(before.Resolve(function.Id), incorrect.Resolve(function.Id), before, incorrect, options).Status);
        Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(before.Resolve(wrapper.Id), incorrect.Resolve(wrapper.Id), before, incorrect, options).Status);

        // Grouping reads and an intervening effect must not constrain away a changing
        // memory value just because the target evaluates them in one expression.
        IrProgram grouped = WithBody(before, function.Id, Block(Return(And(Xor(Call(read, U32(0)), Xor(Call(nested.Id), Call(read, U32(0)))), U32(0)))));
        Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(before.Resolve(function.Id), grouped.Resolve(function.Id), before, grouped, options).Status);
        Assert.Equal(IrSmtVerifier.BoundedStatus.Counterexample,
            IrSmtVerifier.CheckBoundedEquivalent(before.Resolve(function.Id), grouped.Resolve(function.Id), 0, before, grouped, options).Status);

        foreach (IrProgram program in new[] { before, after })
        {
            uint memory = 7;
            IrSmtVerifier.AssertMatchesInterpreter(program, function.Id, [], handler: (declaration, _) =>
            {
                if (declaration.Symbol == "Write")
                    memory++;

                return U32(memory);
            }, options: options, assumeSourceReadStability: ReferenceEquals(program, before));
        }

        uint state = 7;
        IrExternalHandler changingMemory = (declaration, _) =>
        {
            if (declaration.Symbol == "Write")
                state++;

            return U32(state);
        };

        IrLiteral originalValue = new IrInterpreter(before, changingMemory).Invoke(function.Id);
        state = 7;
        IrLiteral groupedValue = new IrInterpreter(grouped, changingMemory).Invoke(function.Id);
        Assert.Equal(U32(15), originalValue);
        Assert.Equal(U32(0), groupedValue);
    }

    [Fact]
    public void CheckEquivalent_MergedDeletedOrReorderedUnknownCalls_ReturnsCounterexample()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId a = builder.ExternalFunction("A", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionId b = builder.ExternalFunction("B", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionId pair = builder.ExternalFunction("Pair", new IrFunctionSignature(IrType.U32, [IrType.U32, IrType.U32]));
        IrFunctionBuilder function = builder.Function("Effects", IrType.U32);
        IrVariableId first = function.Local("first", IrType.U32);
        IrVariableId second = function.Local("second", IrType.U32);
        function.Define(Block(Return(U32(0))));
        IrProgram template = builder.Build();
        IrExpression shared = Call(a, U32(1));
        (IrBlock Before, IrBlock After)[] pairs =
        [
            (Block(Assign(first, shared), Return(U32(0))), Block(Return(U32(0)))),
            (Block(Return(Xor(shared, shared))), Block(Assign(first, shared), Return(Xor(Read(first), Read(first))))),
            (Block(Return(Add(Call(a, U32(1)), Call(b, U32(2))))), Block(Return(Add(Call(b, U32(2)), Call(a, U32(1)))))),
            (Block(Return(Call(pair, Call(a, U32(1)), Call(a, U32(2))))), Block(Return(Call(pair, Call(a, U32(2)), Call(a, U32(1)))))),
            (Block(Assign(first, Call(a, U32(1))), Return(U32(0))), Block(Assign(first, Call(a, U32(2))), Return(U32(0)))),
            (Block(Assign(first, shared), Assign(second, shared), Return(Xor(Read(first), Read(second)))),
             Block(Assign(first, shared), Assign(second, shared), Return(U32(0))))
        ];

        foreach ((IrBlock beforeBody, IrBlock afterBody) in pairs)
        {
            IrProgram before = WithBody(template, function.Id, beforeBody);
            IrProgram after = WithBody(template, function.Id, afterBody);
            IrSmtVerifier.Result result = IrSmtVerifier.CheckEquivalent(before.Resolve(function.Id), after.Resolve(function.Id), before, after);
            Assert.Equal(Status.SATISFIABLE, result.Status);
            Assert.Contains("before_effects", result.Diagnostic, StringComparison.Ordinal);
            Assert.Contains("after_effects", result.Diagnostic, StringComparison.Ordinal);
        }
    }

    private static IrExternalHandler Handler(IrFunctionEffects effects)
    {
        uint calls = 0;
        bool pure = (effects & IrFunctionEffects.Pure) != IrFunctionEffects.None;
        bool total = pure && (effects & IrFunctionEffects.Total) != IrFunctionEffects.None;
        return (_, arguments) =>
        {
            uint value = ((IrU32Literal)arguments[0]).Value;
            if (!total && value == 3)
                throw new IrExecutionException("external trap");

            calls++;
            return U32(unchecked(value + (pure ? 7U : calls)));
        };
    }

    private static IrProgram WithBody(IrProgram program, IrFunctionId id, IrBlock body)
    {
        IrFunction original = program.Resolve(id);
        IrCallable[] functions = program.Callables.ToArray();
        functions[id.Value] = new IrFunction(original.Name, original.ReturnType, original.Parameters, original.Locals, body);
        return new IrProgram(functions, program.Data, program.Records, program.TextEncoding);
    }
}