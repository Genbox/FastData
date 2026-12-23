using Genbox.FastData.Generators.EarlyExits.Exits;

namespace Genbox.FastData.Tests;

public class ValueBitSetEarlyExitTests
{
    [Fact]
    public void Evaluate_MissingBits_RejectsOnlyMissingValuesInRange()
    {
        ValueBitSetEarlyExit<int> exit = new ValueBitSetEarlyExit<int>(10, 14, 0b1010);
        Func<int, bool> func = EarlyExitTestEvaluator.Create<int>(exit);

        Assert.False(func(9));
        Assert.False(func(10));
        Assert.True(func(11));
        Assert.False(func(12));
        Assert.True(func(13));
        Assert.False(func(14));
        Assert.False(func(15));
        Assert.Equal(2UL, exit.KeyspaceSize);
    }
}