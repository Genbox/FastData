using System.Collections.Generic;
using System.Linq;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

public sealed class IrExternalContractSmtTests
{
    [Theory]
    [InlineData(IrFunctionEffects.None)]
    [InlineData(IrFunctionEffects.Pure)]
    [InlineData(IrFunctionEffects.Pure | IrFunctionEffects.Total)]
    public void CallableSlotsSelectIndependentExternalImplementations(IrFunctionEffects effects)
    {
        IrExternalFunction declaration = new IrExternalFunction("Read", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionId first = new IrFunctionId(0, IrType.U32);
        IrFunctionId second = new IrFunctionId(1, IrType.U32);
        IrFunctionId root = new IrFunctionId(2, IrType.U32);
        IrFunction function = new IrFunction("Pair", IrType.U32, [], [], Block(Return(Xor(Call(first, U32(3)), Call(second, U32(3))))));
        IrProgram before = new IrProgram([declaration, declaration, function]);
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = _ => effects };
        IrExternalSlotHandler handler = (id, _, arguments) => AddSlot(id, arguments);
        static IrLiteral AddSlot(IrFunctionId id, IReadOnlyList<IrLiteral> arguments) => U32(((IrU32Literal)arguments[0]).Value + (uint)id.Value);

        IrProgram once = IrOptimizer.Optimize(before, options);
        IrProgram twice = IrOptimizer.Optimize(once, options);
        foreach (IrProgram program in new[] { before, once, twice })
        {
            Assert.Equal(U32(7), new IrInterpreter(program, null, handler).Invoke(root));
            IrSmtVerifier.AssertEquivalent(function, program.Resolve(root), before, program, options);
            IrSmtVerifier.AssertMatchesInterpreter(program, root, [], options: options,
                assumeSourceReadStability: ReferenceEquals(program, before), slotHandler: handler);
            IrSmtVerifier.AssertMatchesInterpreter(program, root, [], 0, options: options,
                assumeSourceReadStability: ReferenceEquals(program, before), slotHandler: handler);
        }

        IrFunction merged = new IrFunction("Merged", IrType.U32, [], [], Block(Return(Xor(Call(first, U32(3)), Call(first, U32(3))))));
        IrProgram incorrect = new IrProgram([declaration, declaration, merged]);
        Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(function, merged, before, incorrect, options).Status);
    }

    [Theory]
    [InlineData(IrFunctionEffects.Pure)]
    [InlineData(IrFunctionEffects.Pure | IrFunctionEffects.Total)]
    public void SourceExpressionStabilityIncludesReadsThroughDefinedHelpers(IrFunctionEffects readEffects)
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId read = builder.ExternalFunction("Read", new IrFunctionSignature(IrType.U32, []));
        IrFunctionId effect = builder.ExternalFunction("Effect", new IrFunctionSignature(IrType.U32, []));
        IrFunctionBuilder helper = builder.Function("Helper", IrType.U32);
        helper.Define(Block(Return(Call(read))));
        IrFunctionBuilder wrapper = builder.Function("Wrapper", IrType.U32);
        wrapper.Define(Block(Return(Call(helper.Id))));
        IrFunctionBuilder root = builder.Function("Root", IrType.U32);
        root.Define(Block(Return(Xor(Call(read), Xor(Call(effect), Call(wrapper.Id))))));
        IrProgram before = builder.Build();
        IrFunction original = before.Resolve(root.Id);
        IrVariableId saved = new IrVariableId(0, IrType.U32);
        // Retain the first read: purity alone does not permit removing its trap.
        IrFunction simplified = new IrFunction(original.Name, IrType.U32, [], [new IrVariable("saved", IrType.U32)],
            Block(Assign(saved, Call(read)), Return(Call(effect))));
        IrCallable[] callables = before.Callables.ToArray();
        callables[root.Id.Value] = simplified;
        IrProgram after = new IrProgram(callables);
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = id => id == read ? readEffects : IrFunctionEffects.None };

        IrSmtVerifier.AssertEquivalent(original, simplified, before, after, options);
        IrSmtVerifier.AssertBoundedEquivalent(original, simplified, 0, before, after, options);
        Assert.Equal(IrSmtVerifier.BoundedStatus.EquivalentWithinBound,
            IrSmtVerifier.CheckBoundedEquivalent(original, simplified, 0, before, after, options, useOptimizedEncoding: false).Status);
        IrSmtVerifier.AssertInductiveEquivalent(original, simplified, new IrSmtCompositionalVerifier.Plan([]), before, after, options);
        foreach (IrProgram program in new[] { before, after })
        {
            IrSmtVerifier.AssertMatchesInterpreter(program, root.Id, [], handler: (function, _) => U32(function.Symbol == "Read" ? 7U : 9U), options: options,
                assumeSourceReadStability: ReferenceEquals(program, before));
        }
    }

    [Fact]
    public void TargetReplayPreservesChangingReadsAfterSourceStatementsAreRegrouped()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId read = builder.ExternalFunction("Read", new IrFunctionSignature(IrType.U32, []));
        IrFunctionId effect = builder.ExternalFunction("Effect", new IrFunctionSignature(IrType.U32, []));
        IrFunctionBuilder root = builder.Function("Root", IrType.U32);
        IrVariableId first = root.Local("first", IrType.U32);
        IrVariableId written = root.Local("written", IrType.U32);
        IrVariableId last = root.Local("last", IrType.U32);
        root.Define(Block(Assign(first, Call(read)), Assign(written, Call(effect)), Assign(last, Call(read)), Return(Xor(Read(first), Xor(Read(written), Read(last))))));
        IrProgram before = builder.Build();
        IrFunction original = before.Resolve(root.Id);
        IrFunction grouped = new IrFunction(original.Name, IrType.U32, [], [], Block(Return(Xor(Call(read), Xor(Call(effect), Call(read))))));
        IrCallable[] callables = before.Callables.ToArray();
        callables[root.Id.Value] = grouped;
        IrProgram after = new IrProgram(callables);
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = id => id == read ? IrFunctionEffects.Pure | IrFunctionEffects.Total : IrFunctionEffects.None };

        IrSmtVerifier.AssertEquivalent(original, grouped, before, after, options);
        IrSmtVerifier.AssertBoundedEquivalent(original, grouped, 0, before, after, options);
        foreach (IrProgram program in new[] { before, after })
        {
            static IrExternalHandler Handler()
            {
                uint memory = 7;
                return (function, _) => function.Symbol == "Read" ? U32(memory) : U32(++memory);
            }

            Assert.Equal(U32(7), new IrInterpreter(program, Handler()).Invoke(root.Id));
            IrSmtVerifier.AssertMatchesInterpreterCases(program, root.Id, [[], []], options: options, handlerFactory: Handler,
                assumeSourceReadStability: ReferenceEquals(program, before));
            IrSmtVerifier.AssertMatchesInterpreterCases(program, root.Id, [[], []], 0, options: options, handlerFactory: Handler,
                assumeSourceReadStability: ReferenceEquals(program, before));
        }
    }
}