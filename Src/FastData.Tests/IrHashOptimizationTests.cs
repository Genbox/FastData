using System.Buffers.Binary;
using Genbox.FastData.Generator.Building;
using Genbox.FastData.Generator.Lowering;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Internal.Enums;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;
using Genbox.FastData.Library.Ir.Visiting;
using Segment = Genbox.FastData.Internal.Misc.ArraySegment;

namespace Genbox.FastData.Tests;

using static IrFactory;

public class IrHashOptimizationTests
{
    [Fact]
    public void GeneratedHashMaterializesRepeatedReadsBeforeCompilation()
    {
        HashProgram program = IrHashBuilder.Build(new Segment(0, 8, Alignment.Left),
            static (hash, read) => Multiply(Add(hash, read), Add(hash, read)), static hash => hash);

        CallCounter counter = new CallCounter();
        counter.Visit(program.Function);
        Assert.Equal(1, counter.Count);
        byte[] input = [1, 2, 3, 4, 5, 6, 7, 8];
        ulong value = BinaryPrimitives.ReadUInt64LittleEndian(input);
        Assert.Equal(unchecked(value * value), program.Compile()(input, input.Length));
        Assert.NotEmpty(program.Function.Locals);
    }

    [Fact]
    public void OptimizedLoopConditionsCompileWithBreakAndContinue()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Count", IrType.U64);
        IrVariableId limit = function.Parameter("limit", IrType.U64);
        IrVariableId index = function.Local("index", IrType.U64);
        IrVariableId count = function.Local("count", IrType.U64);
        IrExpression next = And(Add(Read(index), U64(1)), U64(0xFFFF));
        function.Define(Block(Assign(index, U64(0)), Assign(count, U64(0)),
            While(LessOrEqual(Multiply(next, next), Read(limit)),
                Assign(index, next), If(Equal(Read(index), U64(2)), new IrContinueStatement()),
                If(AndAlso(NotEqual(And(Read(index), U64(0xF)), U64(0)), Less(Read(index), U64(10))), Assign(count, Add(Read(count), U64(1))))), Return(Read(count))));

        IrFunction optimized = IrOptimizer.Optimize(builder.Build()).Resolve(function.Id);
        HashProgram program = new HashProgram(optimized, [], 0, 0);
        Assert.Equal(3UL, program.CompileNumeric()(16));

        // Every hash IR consumer must accept the loop and short-circuit shapes the optimizer introduces.
        string printed = HashPrinter.Print(program);
        Assert.Contains("break", printed, StringComparison.Ordinal);
        Assert.Contains("continue", printed, StringComparison.Ordinal);
        Assert.Contains("AndAlso", printed, StringComparison.Ordinal);
        FastDataProgramBuilder lookup = new FastDataProgramBuilder(IrType.U64);
        new HashProgramImporter(lookup).Import(program, false);
    }

    private sealed class CallCounter : IrWalker
    {
        internal int Count { get; private set; }

        public override void VisitCall(IrFunctionCallExpression value)
        {
            Count++;
            base.VisitCall(value);
        }
    }
}