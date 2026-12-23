using System.Diagnostics;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

public sealed class IrCostTests
{
    private static IrVariableExpression X => Read(new IrVariableId(0, IrType.U32));

    [Fact]
    public void IrCost_Arithmetic_CountsEveryNode()
    {
        IrCost cost = new IrCost();
        IrExpression sum = Add(X, U32(1));

        Assert.Equal(3, cost.Size(sum));
        Assert.Equal(1, cost.Work(sum));
        Assert.Equal(0, cost.LogicalDepth(sum));
    }

    [Fact]
    public void IrCost_Conversion_CountsNodeWithoutWork()
    {
        IrCost cost = new IrCost();
        IrExpression conversion = new IrConversionExpression(IrType.U64, ConversionKind.Numeric, X);

        Assert.Equal(2, cost.Size(conversion));
        Assert.Equal(0, cost.Work(conversion));
    }

    [Fact]
    public void IrCost_Leaf_HasSizeOneAndNoWork()
    {
        IrCost cost = new IrCost();
        IrExpression x = X;

        Assert.Equal(1, cost.Size(x));
        Assert.Equal(0, cost.Work(x));
        Assert.Equal(0, cost.LogicalDepth(x));
    }

    [Fact]
    public void IrCost_NestedLogicalOperators_CountsOnlyLogicalDepth()
    {
        IrCost cost = new IrCost();
        IrExpression inner = AndAlso(Equal(X, U32(1)), Equal(X, U32(2)));
        IrExpression outer = OrElse(inner, Equal(X, U32(3)));

        Assert.Equal(1, cost.LogicalDepth(inner));
        Assert.Equal(2, cost.LogicalDepth(outer));
        Assert.Equal(7, cost.Size(inner));
        Assert.Equal(11, cost.Size(outer));
        Assert.Equal(5, cost.Work(outer));
    }

    [Fact]
    public void IrCost_LongLeftDeepChain_ComputesQuicklyWithoutRecursion()
    {
        const int terms = 10000;
        IrExpression chain = Equal(X, U32(0));

        for (uint i = 1; i < terms; i++)
            chain = AndAlso(chain, Equal(X, U32(i)));

        IrCost cost = new IrCost();
        Stopwatch watch = Stopwatch.StartNew();

        Assert.Equal(terms - 1, cost.LogicalDepth(chain));
        Assert.Equal((terms * 3) + (terms - 1), cost.Size(chain));
        Assert.Equal((terms * 2) - 1, cost.Work(chain));
        Assert.Equal((terms * 3) + (terms - 1), cost.Size(chain));

        Assert.True(watch.ElapsedMilliseconds < 2000, $"Took {watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void IrCost_SharedSubtree_CountsEveryOccurrence()
    {
        IrCost cost = new IrCost();
        IrExpression shared = Add(X, U32(1));
        IrExpression twice = Multiply(shared, shared);

        Assert.Equal(7, cost.Size(twice));
        Assert.Equal(3, cost.Work(twice));
    }
}