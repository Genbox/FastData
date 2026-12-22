using Genbox.FastData.Generators.EarlyExits.Exits;

namespace Genbox.FastData.Tests;

public class EarlyExitRangeTests
{
    [Fact]
    public void LengthInRangeEarlyExit_KeyspaceAndWorseThan()
    {
        LengthInRangeEarlyExit outer = new LengthInRangeEarlyExit(2, 8);
        LengthInRangeEarlyExit inner = new LengthInRangeEarlyExit(3, 5);

        Assert.False(outer.IsWorseThan(inner));
        Assert.True(inner.IsWorseThan(outer));
        Assert.Equal(5UL, outer.KeyspaceSize);
    }

    [Fact]
    public void LengthInRangeEarlyExit_PredicateIsExclusive()
    {
        LengthInRangeEarlyExit exit = new LengthInRangeEarlyExit(2, 5);
        Func<string, bool> func = EarlyExitTestEvaluator.Create<string>(exit);

        Assert.False(func("ab"));
        Assert.True(func("abc"));
        Assert.True(func("abcd"));
        Assert.False(func("abcde"));
    }

    [Fact]
    public void UnitAtInRangeEarlyExit_EmptyGapAlwaysRejectsNothing()
    {
        UnitAtInRangeEarlyExit exit = new UnitAtInRangeEarlyExit('a', 'b');
        Func<string, bool> func = EarlyExitTestEvaluator.Create<string>(exit);

        Assert.Equal(0UL, exit.KeyspaceSize);
        Assert.False(func("apple"));
        Assert.False(func("banana"));
    }

    [Fact]
    public void UnitAtInRangeEarlyExit_KeyspaceAndWorseThan()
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
    public void UnitAtInRangeEarlyExit_PredicateIsExclusive_FirstOffset()
    {
        UnitAtInRangeEarlyExit exit = new UnitAtInRangeEarlyExit('b', 'e');
        Func<string, bool> func = EarlyExitTestEvaluator.Create<string>(exit);

        Assert.False(func("bat"));
        Assert.True(func("cat"));
        Assert.True(func("dog"));
        Assert.False(func("emu"));
    }

    [Fact]
    public void UnitAtInRangeEarlyExit_PredicateIsExclusive_LastOffset()
    {
        UnitAtInRangeEarlyExit exit = new UnitAtInRangeEarlyExit('b', 'e', -1);
        Func<string, bool> func = EarlyExitTestEvaluator.Create<string>(exit);

        Assert.False(func("crab"));
        Assert.True(func("bloc"));
        Assert.True(func("old"));
        Assert.False(func("apple"));
    }

    [Fact]
    public void ValueInRangeEarlyExit_KeyspaceAndWorseThan()
    {
        ValueInRangeEarlyExit<int> outer = new ValueInRangeEarlyExit<int>(10, 20);
        ValueInRangeEarlyExit<int> inner = new ValueInRangeEarlyExit<int>(12, 15);

        Assert.False(outer.IsWorseThan(inner));
        Assert.True(inner.IsWorseThan(outer));
        Assert.Equal(9UL, outer.KeyspaceSize);
    }

    [Fact]
    public void ValueInRangeEarlyExit_PredicateIsExclusive()
    {
        ValueInRangeEarlyExit<int> exit = new ValueInRangeEarlyExit<int>(10, 20);
        Func<int, bool> func = EarlyExitTestEvaluator.Create<int>(exit);

        Assert.False(func(10));
        Assert.True(func(11));
        Assert.True(func(19));
        Assert.False(func(20));
    }
}