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
    public void Align_ClosesGapsOfAFewPixels()
    {
        // Jason's frames on 2026-12-15: two stacked frames a pixel apart and a full-height frame 4 px past the work area.
        var frames = new[] { new Edges(1320, 0, 1920, 1044), new Edges(956, 0, 1320, 300), new Edges(957, 300, 1320, 1040) };
        var aligned = Snapping.Align(frames, new[] { WorkArea }, 8);
        Assert.Equal(new[] { new Edges(1320, 0, 1920, 1040), new Edges(956, 0, 1320, 300), new Edges(956, 300, 1320, 1040) }, aligned);
    }

    [Fact]
    public void Align_UsesOnlyFramesAlreadyAligned()
    {
        // The second frame follows the first frame as aligned, not the other way round.
        var frames = new[] { new Edges(957, 300, 1320, 1044), new Edges(956, 0, 1320, 300) };
        var aligned = Snapping.Align(frames, new[] { WorkArea }, 8);
        Assert.Equal(new Edges(957, 300, 1320, 1040), aligned[0]);
        Assert.Equal(957, aligned[1].Left);
    }

    [Fact]
    public void Align_LeavesFramesFarFromEveryLine()
    {
        var frame = new Edges(100, 100, 400, 400);
        Assert.Equal(new[] { frame }, Snapping.Align(new[] { frame }, new[] { WorkArea }, 8));
    }

    [Fact]
    public void Align_ClosesA1PxRoundingGapAt125_SoMonitorServiceMustNotStoreItsResult()
    {
        // At 125% two stacked frames (260.4 DIPs high, the second at 260.4) land 0..325 and 326..: a 1 px gap that
        // Align closes. Converted back to DIPs (1 px = 0.8 DIP) that would rewrite the stored values, and a return
        // to 100% keeps the change (T-082). MonitorService.AlignFrames therefore only shows the result.
        var frames = new[] { new Edges(0, 0, 400, 325), new Edges(0, 326, 400, 650) };
        var aligned = Snapping.Align(frames, new[] { WorkArea }, 8);
        Assert.Equal(new Edges(0, 325, 400, 650), aligned[1]);
    }
}
