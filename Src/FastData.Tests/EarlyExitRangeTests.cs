using Genbox.FastData.Generators.EarlyExits.Exits;

namespace Genbox.FastData.Tests;

public class EarlyExitRangeTests
{
    [Fact]
    public void IsWorseThan_LengthInRange_PrefersLargerKeyspace()
    {
        LengthInRangeEarlyExit outer = new LengthInRangeEarlyExit(2, 8);
        LengthInRangeEarlyExit inner = new LengthInRangeEarlyExit(3, 5);

        Assert.False(outer.IsWorseThan(inner));
        Assert.True(inner.IsWorseThan(outer));
        Assert.Equal(5UL, outer.KeyspaceSize);
    }

    [Fact]
    public void Evaluate_LengthInRange_ExcludesBounds()
    {
        LengthInRangeEarlyExit exit = new LengthInRangeEarlyExit(2, 5);
        Func<string, bool> func = EarlyExitTestEvaluator.Create<string>(exit);

        Assert.False(func("ab"));
        Assert.True(func("abc"));
        Assert.True(func("abcd"));
        Assert.False(func("abcde"));
    }

    [Fact]
    public void Evaluate_UnitAtInRangeWithEmptyGap_RejectsNothing()
    {
        UnitAtInRangeEarlyExit exit = new UnitAtInRangeEarlyExit('a', 'b');
        Func<string, bool> func = EarlyExitTestEvaluator.Create<string>(exit);

        Assert.Equal(0UL, exit.KeyspaceSize);
        Assert.False(func("apple"));
        Assert.False(func("banana"));
    }

    [Fact]
    public void IsWorseThan_UnitAtInRange_PrefersLargerKeyspaceAtSameOffset()
    {
        UnitAtInRangeEarlyExit outer = new UnitAtInRangeEarlyExit('a', 'z');
        UnitAtInRangeEarlyExit inner = new UnitAtInRangeEarlyExit('m', 'p');
        UnitAtInRangeEarlyExit differentOffset = new UnitAtInRangeEarlyExit('m', 'p', -1);

        Assert.False(outer.IsWorseThan(inner));
        Assert.True(inner.IsWorseThan(outer));
        Assert.False(differentOffset.IsWorseThan(outer));
        Assert.Equal((ulong)('z' - 'a' - 1), outer.KeyspaceSize);
    }

    [Fact]
    public void Evaluate_UnitAtInRangeFromFirstUnit_ExcludesBounds()
    {
        UnitAtInRangeEarlyExit exit = new UnitAtInRangeEarlyExit('b', 'e');
        Func<string, bool> func = EarlyExitTestEvaluator.Create<string>(exit);

        Assert.False(func("bat"));
        Assert.True(func("cat"));
        Assert.True(func("dog"));
        Assert.False(func("emu"));
    }

    [Fact]
    public void Evaluate_UnitAtInRangeFromLastUnit_ExcludesBounds()
    {
        UnitAtInRangeEarlyExit exit = new UnitAtInRangeEarlyExit('b', 'e', -1);
        Func<string, bool> func = EarlyExitTestEvaluator.Create<string>(exit);

        Assert.False(func("crab"));
        Assert.True(func("bloc"));
        Assert.True(func("old"));
        Assert.False(func("apple"));
    }

    [Fact]
    public void IsWorseThan_ValueInRange_PrefersLargerKeyspace()
    {
        ValueInRangeEarlyExit<int> outer = new ValueInRangeEarlyExit<int>(10, 20);
        ValueInRangeEarlyExit<int> inner = new ValueInRangeEarlyExit<int>(12, 15);

        Assert.False(outer.IsWorseThan(inner));
        Assert.True(inner.IsWorseThan(outer));
        Assert.Equal(9UL, outer.KeyspaceSize);
    }

    [Fact]
    public void Evaluate_ValueInRange_ExcludesBounds()
    {
        ValueInRangeEarlyExit<int> exit = new ValueInRangeEarlyExit<int>(10, 20);
        Func<int, bool> func = EarlyExitTestEvaluator.Create<int>(exit);

        Assert.False(func(10));
        Assert.True(func(11));
        Assert.True(func(19));
        Assert.False(func(20));
    }
}