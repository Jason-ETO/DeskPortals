using DeskPortals.Core.Monitors;
using Xunit;

namespace DeskPortals.Core.Tests;

public class SnappingTests
{
    private static readonly Edges WorkArea = new(0, 0, 1920, 1040);

    [Fact]
    public void Move_SnapsToWorkAreaEdges()
    {
        var snapped = Snapping.Move(new Edges(5, 734, 305, 1034), new[] { WorkArea }, 8);
        Assert.Equal(new Edges(0, 740, 300, 1040), snapped);
    }

    [Fact]
    public void Move_FarFromEveryEdge_StaysPut()
    {
        var frame = new Edges(100, 100, 400, 400);
        Assert.Equal(frame, Snapping.Move(frame, new[] { WorkArea, new Edges(500, 100, 800, 400) }, 8));
    }

    [Fact]
    public void Move_SnapsBesideAnotherFrameAndAlignsItsTop()
    {
        var other = new Edges(500, 100, 800, 400);
        var snapped = Snapping.Move(new Edges(195, 104, 495, 404), new[] { WorkArea, other }, 8);
        Assert.Equal(new Edges(200, 100, 500, 400), snapped);
    }

    [Fact]
    public void Move_SnapsBelowAnotherFrameAndAlignsItsLeft()
    {
        var other = new Edges(500, 100, 800, 400);
        var snapped = Snapping.Move(new Edges(497, 406, 797, 606), new[] { WorkArea, other }, 8);
        Assert.Equal(new Edges(500, 400, 800, 600), snapped);
    }

    [Fact]
    public void Move_IgnoresFramesNotBesideIt()
    {
        // The other frame's left edge lines up, but it is far below: no snap.
        var frame = new Edges(503, 100, 803, 300);
        Assert.Equal(frame, Snapping.Move(frame, new[] { new Edges(500, 700, 800, 900) }, 8));
    }

    [Fact]
    public void Move_TakesTheNearestTarget()
    {
        var snapped = Snapping.Move(new Edges(106, 100, 406, 400), new[] { new Edges(100, 0, 103, 1000), new Edges(0, 0, 108, 1000) }, 8);
        Assert.Equal(108, snapped.Left);
    }

    [Fact]
    public void Resize_SnapsOnlyTheDraggedEdge()
    {
        var other = new Edges(500, 100, 800, 400);
        var snapped = Snapping.Resize(new Edges(3, 100, 494, 400), left: false, top: false, right: true, bottom: false, new[] { WorkArea, other }, 8);
        Assert.Equal(new Edges(3, 100, 500, 400), snapped);
    }

    [Fact]
    public void Resize_BottomRightCorner_SnapsBothEdges()
    {
        var snapped = Snapping.Resize(new Edges(100, 100, 1915, 1035), left: false, top: false, right: true, bottom: true, new[] { WorkArea }, 8);
        Assert.Equal(new Edges(100, 100, 1920, 1040), snapped);
    }

    [Fact]
    public void Move_LeftEdgeSnapsToTheHalfWidthLine()
    {
        var snapped = Snapping.Move(new Edges(956, 0, 1316, 300), Snapping.WorkAreaTargets(WorkArea), 8);
        Assert.Equal(new Edges(960, 0, 1320, 300), snapped);
    }

    [Fact]
    public void Align_ClosesGapsOfAFewPixels()
    {
        // Jason's frames on 2026-12-15: two stacked frames a pixel apart and 4 px left of the half-width line,
        // and a full-height frame 4 px past the work area.
        var frames = new[] { new Edges(1320, 0, 1920, 1044), new Edges(956, 0, 1320, 300), new Edges(957, 300, 1320, 1040) };
        var aligned = Snapping.Align(frames, Snapping.WorkAreaTargets(WorkArea), 8);
        Assert.Equal(new[] { new Edges(1320, 0, 1920, 1040), new Edges(960, 0, 1320, 300), new Edges(960, 300, 1320, 1040) }, aligned);
    }

    [Fact]
    public void Align_UsesOnlyFramesAlreadyAligned()
    {
        // The second frame is 1 px from the first frame's old left edge but must follow it to the half-width line.
        var frames = new[] { new Edges(957, 300, 1320, 1040), new Edges(956, 0, 1320, 300) };
        var aligned = Snapping.Align(frames, Snapping.WorkAreaTargets(WorkArea), 8);
        Assert.Equal(960, aligned[0].Left);
        Assert.Equal(960, aligned[1].Left);
    }

    [Fact]
    public void Align_LeavesFramesFarFromEveryLine()
    {
        var frame = new Edges(100, 100, 400, 400);
        Assert.Equal(new[] { frame }, Snapping.Align(new[] { frame }, Snapping.WorkAreaTargets(WorkArea), 8));
    }
}
