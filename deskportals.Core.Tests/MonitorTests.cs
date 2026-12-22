using DeskPortals.Core.Config;
using DeskPortals.Core.Control;
using DeskPortals.Core.Monitors;
using Xunit;

namespace DeskPortals.Core.Tests;

internal static class Mon
{
    public static RectState R(int x, int y, int w, int h) => new() { X = x, Y = y, Width = w, Height = h };

    public static MonitorInfo Make(string mfr, int product, int connector, RectState bounds, int dpi = 96, bool primary = false, RectState? workArea = null) => new()
    {
        Id = MonitorIds.Create(mfr, product, connector, null, ""),
        Manufacturer = mfr,
        ProductCode = product,
        Connector = connector,
        Bounds = bounds,
        WorkArea = workArea ?? bounds,
        Dpi = dpi,
        Primary = primary,
    };
}

public class MonitorIdsTests
{
    [Fact]
    public void DecodePnpId_SwapsBytes() => Assert.Equal("GSM", MonitorIds.DecodePnpId(0x6D1E));

    [Fact]
    public void Create_WithEdid() => Assert.Equal("GSM-5B09-2", MonitorIds.Create("GSM", 0x5B09, 2, @"\\?\DISPLAY#GSM5B09#x", @"\\.\DISPLAY1"));

    [Fact]
    public void Create_WithoutEdid_UsesPath() => Assert.Equal(@"path:\\?\DISPLAY#Default", MonitorIds.Create(null, null, null, @"\\?\DISPLAY#Default", @"\\.\DISPLAY3"));

}

public class MonitorMatcherTests
{
    private static readonly MonitorInfo Lg = Mon.Make("GSM", 0x5B09, 0, Mon.R(0, 0, 2560, 1440), primary: true);
    private static readonly MonitorInfo DellLeft = Mon.Make("DEL", 0xA0C4, 1, Mon.R(-1920, 0, 1920, 1080));
    private static readonly MonitorInfo DellRight = Mon.Make("DEL", 0xA0C4, 2, Mon.R(2560, 0, 1920, 1080));

    [Fact]
    public void SameId_Matches()
    {
        var stored = MonitorRef.From(DellRight);
        Assert.Same(DellRight, MonitorMatcher.Find(stored, new[] { Lg, DellLeft, DellRight }));
    }

    [Fact]
    public void IdenticalModels_AreToldApartByConnector()
    {
        Assert.Same(DellLeft, MonitorMatcher.Find(MonitorRef.From(DellLeft), new[] { Lg, DellRight, DellLeft }));
    }

    [Fact]
    public void SameModelOnOtherConnector_MatchesWhenUnique()
    {
        var stored = MonitorRef.From(Mon.Make("GSM", 0x5B09, 3, Mon.R(0, 0, 2560, 1440)));
        Assert.Same(Lg, MonitorMatcher.Find(stored, new[] { Lg, DellLeft }));
    }

    [Fact]
    public void SameModelOnOtherConnector_ElsewhereOnDesktop_IsMissing()
    {
        var stored = MonitorRef.From(Mon.Make("GSM", 0x5B09, 3, Mon.R(5000, 0, 2560, 1440)));
        Assert.Null(MonitorMatcher.Find(stored, new[] { Lg, DellLeft }));
    }

    [Fact]
    public void SameModelOnOtherConnector_TwoCandidates_UsesStoredPosition()
    {
        var stored = MonitorRef.From(Mon.Make("DEL", 0xA0C4, 9, Mon.R(2560, 0, 1920, 1080)));
        Assert.Same(DellRight, MonitorMatcher.Find(stored, new[] { Lg, DellLeft, DellRight }));
    }

    [Fact]
    public void ResolutionChange_StillMatchesById()
    {
        var stored = MonitorRef.From(Lg);
        var lgAt1080 = Mon.Make("GSM", 0x5B09, 0, Mon.R(0, 0, 1920, 1080), primary: true);
        Assert.Same(lgAt1080, MonitorMatcher.Find(stored, new[] { lgAt1080 }));
    }

    [Fact]
    public void UnpluggedMonitor_IsMissing()
    {
        Assert.Null(MonitorMatcher.Find(MonitorRef.From(DellRight), new[] { Lg, DellLeft }));
    }

    [Fact]
    public void NoEdid_MatchesOnlyById()
    {
        var virtualMonitor = new MonitorInfo { Id = @"path:\\?\X", Bounds = Mon.R(0, 0, 800, 600) };
        Assert.Same(virtualMonitor, MonitorMatcher.Find(MonitorRef.From(virtualMonitor), new[] { Lg, virtualMonitor }));
        Assert.Null(MonitorMatcher.Find(new MonitorRef { Id = @"path:\\?\Y" }, new[] { Lg, virtualMonitor }));
    }
}

public class PlacementTests
{
    // 150 % scaling, taskbar at the bottom.
    private static readonly MonitorInfo Scaled = Mon.Make("GSM", 1, 0, Mon.R(2560, 0, 3840, 2160), dpi: 144, workArea: Mon.R(2560, 0, 3840, 2100));

    [Fact]
    public void ToPhysical_ScalesOffsetByMonitorDpi()
    {
        Assert.Equal((2560 + 150, 300), Placement.ToPhysical(100, 200, 300, 300, Scaled));
    }

    [Fact]
    public void SizeToPhysical_ScalesDipsAt125Percent()
    {
        // The AIDC frame on the laptop alone at 125%: 460 DIPs wide is 575 px, not 460 px.
        Assert.Equal((575, 500), Placement.SizeToPhysical(460, 400, 1.25, 1920, 1030));
    }

    [Fact]
    public void SizeToPhysical_ShowsAtMostTheWorkArea()
    {
        Assert.Equal((575, 1030), Placement.SizeToPhysical(460, 1044, 1.25, 1920, 1030));
    }

    [Fact]
    public void ToOffset_IsInverseOfToPhysical()
    {
        var (x, y) = Placement.ToPhysical(100, 200, 300, 300, Scaled);
        Assert.Equal((100.0, 200.0), Placement.ToOffset(x, y, Scaled));
    }

    [Theory]
    [InlineData(260)]
    [InlineData(261)]
    [InlineData(520)]
    [InlineData(333.3)]
    public void KeepOrConvert_SizeSurvivesScaleChangesUnchanged(double dips)
    {
        double stored = dips;
        for (int i = 0; i < 10; i++)
        {
            stored = Placement.KeepOrConvert(stored, (int)Math.Round(stored * 1.25), 1.25);
            stored = Placement.KeepOrConvert(stored, (int)Math.Round(stored * 1.0), 1.0);
        }
        Assert.Equal(dips, stored);
    }

    [Fact]
    public void OffsetAndSize_SurviveAnyNumberOfScaleChangesWhenNothingMovesByHand()
    {
        double offsetY = 520, height = 260;
        foreach (double scale in new[] { 1.25, 1.0, 1.25, 1.0, 1.25, 1.0 })
        {
            var monitor = Mon.Make("GSM", 1, 0, Mon.R(0, 0, 1920, 1080), dpi: (int)Math.Round(96 * scale));
            int heightPx = Placement.SizeToPhysical(100, height, scale, 1920, 1080).Height;
            var (x, y) = Placement.ToPhysical(0, offsetY, 100, heightPx, monitor);
            (_, offsetY) = Placement.ToOffset(x, y, monitor, 0, offsetY);
            height = Placement.KeepOrConvert(height, heightPx, scale);
        }
        Assert.Equal(520, offsetY);
        Assert.Equal(260, height);
    }

    [Fact]
    public void KeepOrConvert_UsesThePixelWhenItMovedByHand()
    {
        Assert.Equal(300 / 1.25, Placement.KeepOrConvert(260, 300, 1.25));
    }

    [Fact]
    public void ToOffset_KeepsAStoredOffsetThatAlreadyMapsToThePosition()
    {
        var monitor = Mon.Make("GSM", 1, 0, Mon.R(0, 0, 1920, 1080), dpi: 120);
        var (x, y) = Placement.ToPhysical(10.3, 0, 300, 300, monitor);
        Assert.Equal((10.3, 0.0), Placement.ToOffset(x, y, monitor, 10.3, 0));
        Assert.NotEqual(10.3, Placement.ToOffset(x, y, monitor).X);
    }

    [Fact]
    public void ToPhysical_ClampsIntoWorkArea()
    {
        // Offset is beyond the right and bottom edges (for example after a resolution drop).
        Assert.Equal((2560 + 3840 - 300, 2100 - 200), Placement.ToPhysical(5000, 5000, 300, 200, Scaled));
        Assert.Equal((2560, 0), Placement.ToPhysical(-50, -50, 300, 200, Scaled));
    }

    [Fact]
    public void ToPhysical_FrameLargerThanWorkArea_SticksToTopLeft()
    {
        var small = Mon.Make("X", 1, 0, Mon.R(0, 0, 800, 600));
        Assert.Equal((0, 0), Placement.ToPhysical(10, 10, 1000, 1000, small));
    }

    [Fact]
    public void MonitorAt_UsesCentre()
    {
        var left = Mon.Make("A", 1, 0, Mon.R(0, 0, 1920, 1080));
        var right = Mon.Make("B", 1, 0, Mon.R(1920, 0, 1920, 1080));
        // Top-left is on the left monitor, but most of the frame (its centre) is on the right one.
        Assert.Same(right, Placement.MonitorAt(Mon.R(1800, 100, 400, 300), new[] { left, right }));
    }

    [Fact]
    public void MonitorAt_CentreOffAllMonitors_UsesNearest()
    {
        var left = Mon.Make("A", 1, 0, Mon.R(0, 0, 1920, 1080));
        var right = Mon.Make("B", 1, 0, Mon.R(1920, 0, 1920, 1080));
        Assert.Same(right, Placement.MonitorAt(Mon.R(4000, 2000, 100, 100), new[] { left, right }));
        Assert.Null(Placement.MonitorAt(Mon.R(0, 0, 1, 1), Array.Empty<MonitorInfo>()));
    }

    [Fact]
    public void CentreOnAnyMonitor()
    {
        var primary = Mon.Make("A", 1, 0, Mon.R(0, 0, 1128, 634), primary: true);
        var above = Mon.Make("B", 1, 0, Mon.R(-396, -1080, 1920, 1080));
        var both = new[] { primary, above };
        Assert.True(Placement.CentreOnAnyMonitor(Mon.R(40, 40, 300, 250), both));
        Assert.True(Placement.CentreOnAnyMonitor(Mon.R(-346, -1020, 300, 250), both));
        // Top-left off screen, centre on the primary monitor.
        Assert.True(Placement.CentreOnAnyMonitor(Mon.R(-100, 500, 300, 250), both));
        Assert.False(Placement.CentreOnAnyMonitor(Mon.R(50000, 50000, 300, 250), both));
        // Left of the primary and below the monitor above it: on no monitor.
        Assert.False(Placement.CentreOnAnyMonitor(Mon.R(-700, 100, 300, 250), both));
        Assert.False(Placement.CentreOnAnyMonitor(Mon.R(0, 0, 300, 250), Array.Empty<MonitorInfo>()));
    }
}

public class MonitorResolverTests
{
    private static readonly MonitorInfo A = Mon.Make("GSM", 1, 0, Mon.R(0, 0, 1920, 1080), primary: true);
    private static readonly MonitorInfo B = Mon.Make("DEL", 2, 1, Mon.R(1920, 0, 1920, 1080));
    private static readonly MonitorInfo[] Both = { A, B };

    [Fact]
    public void Primary() => Assert.Same(A, MonitorResolver.Resolve(Both, "PRIMARY").Monitor);

    [Fact]
    public void Index_IsOneBased() => Assert.Same(B, MonitorResolver.Resolve(Both, "2").Monitor);

    [Fact]
    public void ById_CaseInsensitive() => Assert.Same(B, MonitorResolver.Resolve(Both, B.Id.ToLowerInvariant()).Monitor);

}

public class MonitorCliAndConfigTests
{
    [Fact]
    public void Move_WithMonitor()
    {
        var r = CliParser.Parse(new[] { "frame", "move", "Docs", "10", "20", "--monitor", "2" }).Request!;
        Assert.Equal("2", r.Monitor);
        Assert.Equal(10, r.X);
    }

    [Theory]
    [InlineData("frame", "lock", "Docs", "--monitor", "1")]
    [InlineData("state", "--monitor", "1")]
    [InlineData("frame", "move", "Docs", "1", "2", "--monitor")]
    public void Monitor_OnlyWithMoveAndNeedsValue(params string[] args) => Assert.NotNull(CliParser.Parse(args).Error);

    [Fact]
    public void Config_MonitorRefRoundTrips()
    {
        var config = new AppConfig();
        config.Frames.Add(new FrameConfig { Name = "Docs", Monitor = MonitorRef.From(Mon.Make("GSM", 0x5B09, 1, Mon.R(0, 0, 2560, 1440))), OffsetX = 12.5, OffsetY = 30 });

        var back = ConfigStore.Deserialize(ConfigStore.Serialize(config)).Frames.Single();

        Assert.Equal("GSM-5B09-1", back.Monitor!.Id);
        Assert.Equal(2560, back.Monitor.Bounds.Width);
        Assert.Equal(12.5, back.OffsetX);
    }

    [Fact]
    public void Config_OldFramesHaveNoMonitor()
    {
        var frame = ConfigStore.Deserialize("{\"schemaVersion\": 1, \"frames\": [{\"name\": \"A\", \"posX\": 5}]}").Frames.Single();
        Assert.Null(frame.Monitor);
    }

    [Fact]
    public void StateText_ShowsParkedAndMonitorIndex()
    {
        var state = new StateSnapshot
        {
            Frames = { new FrameState { Name = "Docs", Monitor = "GSM-0001-0", AssignedMonitor = "DEL-0002-1", Parked = true } },
            Monitors = { new MonitorState { Id = "GSM-0001-0", Name = "LG", Primary = true } },
        };

        string text = StateFormatter.ToText(state);

        Assert.Contains("parked (belongs to DEL-0002-1)", text);
        Assert.Contains("1  GSM-0001-0  LG", text);
    }
}
