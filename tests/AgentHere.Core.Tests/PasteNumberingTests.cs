using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class PasteNumberingTests
{
    [Fact]
    public void NextFree_StartsAtOneWhenNothingIsUsed()
    {
        Assert.Equal(1, PasteNumbering.NextFree([]));
    }

    [Fact]
    public void NextFree_FillsTheFirstGap()
    {
        Assert.Equal(2, PasteNumbering.NextFree([1, 3, 4]));
        Assert.Equal(1, PasteNumbering.NextFree([2, 3]));
    }

    [Fact]
    public void NextFree_ContinuesAfterAContiguousRange()
    {
        Assert.Equal(4, PasteNumbering.NextFree([3, 1, 2, 2]));
    }

    [Fact]
    public void NextFree_IgnoresNonPositiveNumbers()
    {
        Assert.Equal(1, PasteNumbering.NextFree([0, -1]));
    }
}
