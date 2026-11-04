using Genbox.FastData.Internal;

namespace Genbox.FastData.Tests;

using static Genbox.FastData.Library.Ir.Building.IrFactory;

public class EarlyExitMetadataTests
{
    [Fact]
    public void Instructions_CountOperationsInTheExitCondition()
    {
        EarlyExitOperationCounter.Context context = new EarlyExitOperationCounter.Context(typeof(int));
        Assert.Equal(1, EarlyExitOperationCounter.Count(Less(context.Key, I32(10))));
        Assert.Equal(3, EarlyExitOperationCounter.Count(OrElse(Less(context.Key, I32(10)), Greater(context.Key, I32(20)))));
    }
}