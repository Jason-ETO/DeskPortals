using DeskPortals.Core.Monitors;
using Xunit;

namespace DeskPortals.Core.Tests;

public class ArrangingTests
{
    private static readonly Edges Page = new(0, 0, 1920, 1040);
    private static readonly Edges A = new(100, 50, 400, 250), B = new(500, 300, 700, 400), C = new(900, 600, 1000, 900);

    [Fact]
    public void Align_UsesTheOuterEdgesOfTheSelection()
    {
        Assert.Equal(new[] { 100, 100, 100 }, Arranging.Apply(new[] { A, B, C }, Page, Arrangement.Left).Select(f => f.Left));
        Assert.Equal(new[] { 900, 900, 900 }, Arranging.Apply(new[] { A, B, C }, Page, Arrangement.Bottom).Select(f => f.Bottom));
    }

    [Fact]
    public void Align_OneFrameUsesThePage()
    {
        Assert.Equal(new Edges(810, 50, 1110, 250), Arranging.Apply(new[] { A }, Page, Arrangement.Centre)[0]);
        Assert.Equal(new Edges(100, 840, 400, 1040), Arranging.Apply(new[] { A }, Page, Arrangement.Bottom)[0]);
    }

    [Fact]
    public void Distribute_EqualGapsBetweenTheOutermost_KeepsTheOrderGiven()
    {
        var result = Arranging.Apply(new[] { C, A, B }, Page, Arrangement.DistributeHorizontally);
        Assert.Equal(C, result[0]);
        Assert.Equal(A, result[1]);
        Assert.Equal(550, result[2].Left); // gap (900 - 600) / 2 = 150 after A's right edge at 400
    }

    [Fact]
    public void Distribute_NeedsThree()
    {
        Assert.Equal(new[] { A, B }, Arranging.Apply(new[] { A, B }, Page, Arrangement.DistributeVertically));
    }

    [Fact]
    public void Match_TakesTheFirstFramesSize()
    {
        Assert.Equal(new[] { 300, 300 }, Arranging.Apply(new[] { A, B }, Page, Arrangement.MatchWidth).Select(f => f.Right - f.Left));
        Assert.Equal(new[] { 200, 200 }, Arranging.Apply(new[] { A, C }, Page, Arrangement.MatchHeight).Select(f => f.Bottom - f.Top));
    }
}
