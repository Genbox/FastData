using Genbox.FastData.Generator.Building;
using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Harness.Execution;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Xunit;
using static Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generator.Harness.Testing;

/// <summary>Emitters render expressions recursively, so a deep expression must fail with a catchable exception instead of overflowing the stack.</summary>
internal static class EmitterDepthGuard
{
    // Deep enough to need several megabytes of stack when rendered recursively, yet shallow enough for the large preparation stack below.
    private const int Depth = 20_000;

    // Preparation (including the optimizer) runs on a large stack, so the expression reaches the emitter. Emission runs on a fixed small stack.
    private const int PrepareStackSize = 256 * 1024 * 1024;
    private const int EmitStackSize = 1024 * 1024;

    private static FastDataProgram BuildDeepProgram(IrTextEncoding encoding)
    {
        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrType.U32, encoding);
        IrExpression key = Read(builder.KeyParameterId);

        // Built iteratively: ((key + key) * key + key) * key ... (left-deep). Not reducible to a shallow form.
        IrExpression value = key;

        for (int i = 0; i < Depth / 2; i++)
            value = Add(Multiply(value, key), key);

        return builder.Build(Block(new IrIfStatement(Equal(value, U32(0)), Block(Return(I32(0))), Block(Return(I32(-1))))));
    }

    internal static void AssertCompletesOrGuards(CodeGenerator generator)
    {
        FastDataProgram program = BuildDeepProgram(FeatureProgramCase.Encoding(generator));
        SourceEmitter? emitter = null;
        Exception? error = null;

        Run(() => emitter = generator.CreateEmitter(program), PrepareStackSize, ref error);
        Assert.Null(error);

        Run(() => emitter!.Emit(), EmitStackSize, ref error);

        if (error != null)
            Assert.IsType<InsufficientExecutionStackException>(error);
    }

    private static void Run(Action action, int stackSize, ref Exception? error)
    {
        Exception? caught = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                caught = exception;
            }
        }, stackSize);

        thread.Start();
        thread.Join();
        error = caught;
    }
}