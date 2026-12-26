using DeskPortals.Core.Monitors;
using Xunit;

namespace DeskPortals.Core.Tests;

public class FrameDpiTests
{
    [Theory]
    [InlineData(450, 650, false, 96, 96, true)]
    [InlineData(376, 504, false, 96, 96, false)]
    [InlineData(343, 520, false, 96, 96, true)]
    [InlineData(360, 537, false, 96, 96, true)]
    [InlineData(360, 30, true, 96, 96, false)]
    [InlineData(450, 30, true, 96, 96, true)]
    [InlineData(360, 520, false, 120, 96, true)]
    [InlineData(360, 520, false, 96, 120, true)]
    public void ChecksPhysicalBoundsAndBothDpiSources(int width, int height, bool minimized,
        int windowDpi, int wpfDpi, bool mismatch)
    {
        var target = new MonitorInfo { WorkArea = Mon.R(0, 0, 1920, 1080) };
        Assert.Equal(mismatch, FrameDpi.Check(360, 520, minimized, target,
            Mon.R(0, 0, width, height), (uint)windowDpi, wpfDpi).Mismatch);
    }

    [Fact]
    public void ScalesBeforeClampingToWorkArea()
    {
        var target = new MonitorInfo { Dpi = 120, WorkArea = Mon.R(0, 0, 800, 600) };
        Assert.Equal((false, 450, 600), FrameDpi.Check(360, 520, false, target,
            Mon.R(0, 0, 450, 600), 120, 120));
    }
}
