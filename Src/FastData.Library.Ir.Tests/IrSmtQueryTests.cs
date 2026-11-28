using System.Linq;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

// Native terms share the explicitly disposed context in each test.
#pragma warning disable IDISP001, IDISP003, IDISP004

public sealed class IrSmtQueryTests
{
    [Fact]
    public void CompletionValuesRetainDistinctClassesLiteralIdentityAndSign()
    {
        using Context context = new Context();
        IntExpr[] completions = Enumerable.Range(0, 40).Select(index => context.MkIntConst("completion" + index)).ToArray();
        BoolExpr[] contracts = completions.Select(value => context.MkAnd(context.MkGe(value, context.MkInt(0)),
            context.MkAnd(Enumerable.Range(0, 5).Select(code => context.MkNot(context.MkEq(value, context.MkInt(code)))).ToArray()))).ToArray();
        BoolExpr distinct = context.MkDistinct(completions);
        BoolExpr[] assertions = [.. contracts, distinct];
        CheckBoth(context, assertions, Status.SATISFIABLE);
        CheckBoth(context, [.. assertions, context.MkEq(completions[0], completions[1])], Status.UNSATISFIABLE);

        IntExpr negative = context.MkIntConst("negative");
        BoolExpr[] literals = [context.MkEq(completions[0], context.MkInt("340282366920938463463374607431768211473")),
            context.MkEq(completions[1], context.MkInt("340282366920938463463374607431768211474")),
            context.MkNot(context.MkEq(completions[0], completions[1])), context.MkGe(completions[0], context.MkInt(0)),
            context.MkEq(negative, context.MkInt("-340282366920938463463374607431768211473")), context.MkLt(negative, context.MkInt(0))];
        CheckBoth(context, literals, Status.SATISFIABLE);
        CheckBoth(context, [.. literals, context.MkEq(completions[0], completions[1])], Status.UNSATISFIABLE);
    }

    [Fact]
    public void HistoriesRetainCallOrderArgumentsMultiplicityAndFunctionCongruence()
    {
        using Context context = new Context();
        using Constructor first = context.MkConstructor("first", "isFirst", ["firstArgument"], [context.MkBitVecSort(32)], [0]);
        using Constructor second = context.MkConstructor("second", "isSecond", ["secondArgument"], [context.MkBitVecSort(32)], [0]);
        DatatypeSort events = context.MkDatatypeSort("externalEvent", [first, second]);
        using Constructor initial = context.MkConstructor("initial", "isInitial", [], [], []);
        using Constructor effect = context.MkConstructor("effect", "isEffect", ["previous", "event"], [null!, events], [0, 0]);
        DatatypeSort history = context.MkDatatypeSort("externalHistory", [initial, effect]);
        BitVecExpr x = context.MkBVConst("x", 32);
        BitVecExpr y = context.MkBVConst("y", 32);
        Expr empty = history.Constructors[0].Apply();
        Expr Append(Expr prefix, int call, Expr argument) => history.Constructors[1].Apply(prefix, events.Constructors[call].Apply(argument));
        FuncDecl result = context.MkFuncDecl("result", [history, context.MkBitVecSort(32)], context.MkBitVecSort(32));
        Expr a = Append(empty, 0, x);
        Expr b = Append(empty, 0, y);
        BoolExpr active = context.MkBoolConst("active");
        Expr before = context.MkConst("before", history);
        Expr after = context.MkConst("after", history);
        BoolExpr[] sameCall = [context.MkEq(x, y), context.MkEq(before, context.MkITE(active, a, empty)),
            context.MkEq(after, context.MkITE(active, b, empty))];
        CheckBoth(context, [.. sameCall, context.MkNot(context.MkEq(result.Apply(before, x), result.Apply(after, y)))], Status.UNSATISFIABLE);
        FuncDecl completion = context.MkFuncDecl("completion", [history, context.MkBitVecSort(32)], context.IntSort);
        CheckBoth(context, [.. sameCall, context.MkEq(completion.Apply(before, x), context.MkInt(5)),
            context.MkEq(completion.Apply(after, y), context.MkInt(6))], Status.UNSATISFIABLE);
        Expr ab = Append(a, 1, y);
        Expr ba = Append(Append(empty, 1, y), 0, x);
        CheckBoth(context, [context.MkNot(context.MkEq(ab, ba)), context.MkNot(context.MkEq(result.Apply(ab, x), result.Apply(ba, x)))], Status.SATISFIABLE);
        CheckBoth(context, [context.MkNot(context.MkEq(result.Apply(a, x), result.Apply(Append(a, 0, x), x)))], Status.SATISFIABLE);
    }

    [Fact]
    public void SymbolicOperandEqualityCouplesLoopCarriedProducts()
    {
        using Context context = new Context();
        BitVecExpr x = context.MkBVConst("x", 32);
        BitVecExpr y = context.MkBVConst("y", 32);
        BitVecExpr a = x;
        BitVecExpr b = y;
        for (int iteration = 0; iteration < 6; iteration++)
        {
            a = context.MkBVMul(a, a);
            b = context.MkBVMul(b, b);
        }
        BoolExpr sameOperands = context.MkEq(context.MkBVXOR(x, context.MkBV(1, 32)), context.MkBVXOR(y, context.MkBV(1, 32)));
        BoolExpr differentResults = context.MkNot(context.MkEq(a, b));
        Assert.True(IrSmtQueryAbstraction.TryProve(context, [sameOperands, differentResults], 10000, refinement: IrSmtRefinement.Coarse));
        Assert.False(IrSmtQueryAbstraction.TryProve(context, [differentResults], 10000, refinement: IrSmtRefinement.Coarse));
    }

    [Fact]
    public void SharedArithmeticProofsRetainDivisionByZeroSemantics()
    {
        using Context context = new Context();
        BitVecExpr x = context.MkBVConst("x", 32);
        BitVecExpr temporary = context.MkBVConst("temporary", 32);
        BitVecExpr square = context.MkBVMul(x, x);
        Assert.True(IrSmtQueryAbstraction.TryProve(context,
            [context.MkEq(temporary, square), context.MkNot(context.MkEq(context.MkBVAdd(temporary, x), context.MkBVAdd(square, x)))], 10000));
        BitVecNum zero = context.MkBV(0, 32);
        BoolExpr quotientIsNonzero = context.MkNot(context.MkEq(context.MkBVUDiv(zero, x), zero));
        Assert.True(IrSmtQueryAbstraction.TryProve(context, [context.MkNot(context.MkEq(x, zero)), quotientIsNonzero], 10000));
        Assert.False(IrSmtQueryAbstraction.TryProve(context, [quotientIsNonzero], 10000));
        BoolExpr selfQuotientIsNotOne = context.MkNot(context.MkEq(context.MkBVUDiv(x, x), context.MkBV(1, 32)));
        Assert.True(IrSmtQueryAbstraction.TryProve(context, [context.MkNot(context.MkEq(x, zero)), selfQuotientIsNotOne], 10000));
        Assert.False(IrSmtQueryAbstraction.TryProve(context, [selfQuotientIsNotOne], 10000));
        BoolExpr wrongZeroDivisor = context.MkNot(context.MkEq(context.MkBVUDiv(x, x), context.MkBV(uint.MaxValue, 32)));
        Assert.True(IrSmtQueryAbstraction.TryProve(context, [context.MkEq(x, zero), wrongZeroDivisor], 10000));
    }

    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(64)]
    public void UnsignedRemainderBitSlicesPreserveTheEntireDividendDomain(int width)
    {
        using Context context = new Context();
        BitVecExpr dividend = context.MkBVConst("dividend", (uint)width);
        foreach ((uint divisor, uint low) in new[] { (3U, 2U), (5U, 3U), (13U, 4U) })
        {
            BitVecExpr remainder = context.MkBVURem(dividend, context.MkBV(divisor, (uint)width));
            BitVecExpr upper = context.MkExtract((uint)width - 1, low, remainder);
            BoolExpr impossible = context.MkNot(context.MkEq(upper, context.MkBV(0, upper.SortSize)));
            CheckBoth(context, [impossible], Status.UNSATISFIABLE);
            Assert.True(IrSmtQueryAbstraction.TryProvePreprocessed(context, [impossible], 10000));

            BitVecExpr lower = context.MkExtract((uint)width - 1, low - 1, remainder);
            BoolExpr nonzero = context.MkNot(context.MkEq(lower, context.MkBV(0, lower.SortSize)));
            CheckBoth(context, [nonzero], Status.SATISFIABLE);
            Assert.False(IrSmtQueryAbstraction.TryProvePreprocessed(context, [nonzero], 10000));
        }
    }

    private static void CheckBoth(Context context, BoolExpr[] assertions, Status expected)
    {
        using Solver original = IrSmtSolver.Create(context);
        using Solver finite = IrSmtSolver.Create(context, tactic: "qfbv");
        original.Assert(assertions);
        finite.Assert(new IrSmtFiniteQuery(context).Encode(assertions));
        Assert.Equal(expected, original.Check());
        Assert.Equal(expected, finite.Check());
    }
}