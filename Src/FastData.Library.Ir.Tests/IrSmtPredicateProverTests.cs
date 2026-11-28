using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

// AST wrappers share the explicitly disposed test context.
#pragma warning disable IDISP001, IDISP004

public sealed class IrSmtPredicateProverTests
{
    [Fact]
    public void ProvesPredicatesOverArbitraryIntermediateBitVectorValues()
    {
        using Context context = new Context();
        IrSmtPredicateProver prover = new IrSmtPredicateProver(context);
        BitVecExpr x = context.MkBVConst("x", 64);
        BitVecExpr y = context.MkBVConst("y", 64);
        BitVecExpr complex = context.MkBVUDiv(context.MkBVMul(x, y), context.MkBVAdd(x, y));
        Assert.True(prover.Reduce(context.MkBVULE(context.MkBVAND(complex, context.MkBV(1, 64)), context.MkBV(9, 64))).IsTrue);
        Assert.True(prover.Reduce(context.MkEq(context.MkBVURem(x, x), context.MkBV(0, 64))).IsTrue);
        BoolExpr selfQuotient = prover.Reduce(context.MkEq(context.MkBVUDiv(x, x), context.MkBV(1, 64)));
        Assert.False(selfQuotient.IsTrue || selfQuotient.IsFalse);
        BitVecExpr word = context.MkBVConst("word", 32);
        BitVecExpr bounded = context.MkBVAdd(context.MkBVAND(word, context.MkBV(63, 32)), context.MkBVAND(word, context.MkBV(31, 32)));
        BitVecExpr product = context.MkBVMul(bounded, bounded);
        BitVecExpr exact = context.MkBVMul(context.MkSignExt(32, bounded), context.MkSignExt(32, bounded));
        Assert.True(prover.Reduce(context.MkEq(exact, context.MkSignExt(32, product))).IsTrue);
        BoolExpr independent = prover.Reduce(context.MkEq(x, y));
        Assert.False(independent.IsTrue || independent.IsFalse);
    }

    [Fact]
    public void ConstantPredicateResultsRetainOperandTrapsAndShortCircuitEffects()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId mark = builder.ExternalFunction("Mark", new IrFunctionSignature(IrType.Bool, []));
        IrFunctionBuilder function = builder.Function("Guard", IrType.Bool);
        IrVariableId value = function.Parameter("value", IrType.U64);
        IrVariableId divisor = function.Parameter("divisor", IrType.U64);
        IrExpression predicate = LessOrEqual(And(Divide(Read(value), Read(divisor)), U64(1)), U64(9));
        function.Define(Block(Return(OrElse(predicate, Call(mark)))));
        IrProgram program = builder.Build();
        IrLiteral[][] cases = [[U64(7), U64(0)], [U64(7), U64(2)], [U64(ulong.MaxValue), U64(1)]];
        int calls = 0;
        IrSmtVerifier.AssertMatchesInterpreterCases(program, function.Id, cases, 0, handler: (_, _) =>
        {
            calls++;
            return Bool(false);
        });
        Assert.Equal(0, calls);
    }
}