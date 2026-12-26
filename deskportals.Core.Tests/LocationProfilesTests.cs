using DeskPortals.Core.Config;
using DeskPortals.Core.Monitors;
using Xunit;

namespace DeskPortals.Core.Tests;

public class LocationProfilesTests
{
    private static readonly MonitorInfo Laptop = Mon.Make("LEN", 0x4094, 0, Mon.R(0, 0, 1128, 634), primary: true);
    private static readonly MonitorInfo LaptopAlone = Mon.Make("LEN", 0x4094, 0, Mon.R(0, 0, 1920, 1080), primary: true);
    private static readonly MonitorInfo L24 = Mon.Make("LEN", 0x67DD, 0, Mon.R(-396, -1080, 1920, 1080));

    private static readonly string Both = LocationProfiles.SetupKey(new[] { Laptop, L24 });
    private static readonly string Single = LocationProfiles.SetupKey(new[] { LaptopAlone });

    private static FrameProfile At(MonitorInfo m, double x, double y, double w = 300, double h = 250) =>
        new() { Monitor = MonitorRef.From(m), OffsetX = x, OffsetY = y, Width = w, Height = h };

    [Fact]
    public void SetupKey_IgnoresOrder_IncludesResolutionAndScaling()
    {
        Assert.Equal(LocationProfiles.SetupKey(new[] { Laptop, L24 }), LocationProfiles.SetupKey(new[] { L24, Laptop }));
        Assert.NotEqual(LocationProfiles.SetupKey(new[] { Laptop }), LocationProfiles.SetupKey(new[] { LaptopAlone }));
        var scaled = Mon.Make("LEN", 0x4094, 0, Mon.R(0, 0, 1128, 634), dpi: 144, primary: true);
        Assert.NotEqual(LocationProfiles.SetupKey(new[] { Laptop }), LocationProfiles.SetupKey(new[] { scaled }));
    }

    [Fact]
    public void Switch_SameSetup_KeepsCurrent()
    {
        var profiles = new Dictionary<string, FrameProfile>();
        Assert.Null(LocationProfiles.Switch(profiles, Both, Both, At(Laptop, 1, 2)));
        Assert.Empty(profiles);
    }

    [Fact]
    public void Switch_FirstTimeSetup_SavesOldAndKeepsCurrent()
    {
        var profiles = new Dictionary<string, FrameProfile>();
        var current = At(L24, 700, 280);
        Assert.Null(LocationProfiles.Switch(profiles, Both, Single, current));
        Assert.Same(current, profiles[Both]);
    }

    [Fact]
    public void Switch_NoOldSetup_SavesNothing()
    {
        var profiles = new Dictionary<string, FrameProfile>();
        Assert.Null(LocationProfiles.Switch(profiles, null, Both, At(L24, 700, 280)));
        Assert.Empty(profiles);
    }

    [Fact]
    public void AddingScreen_IgnoresSavedDualScreenLayout()
    {
        var profiles = new Dictionary<string, FrameProfile> { [Both] = At(L24, 700, 280) };
        var current = At(LaptopAlone, 50, 60);
        Assert.Null(LocationProfiles.Switch(profiles, Single, Both, current));
        Assert.Same(current, profiles[Single]);
    }

    [Fact]
    public void UnplugAndReplug_RestoresGeometryWithoutChangingMonitor()
    {
        var saved = At(LaptopAlone, 50, 60, 400, 300);
        var profiles = new Dictionary<string, FrameProfile> { [Single] = saved };
        var current = At(L24, 1096, 280);
        var parked = LocationProfiles.Switch(profiles, Both, Single, current)!;
        Assert.Same(current.Monitor, parked.Monitor);
        Assert.Equal((50d, 60d, 400d, 300d), (parked.OffsetX, parked.OffsetY, parked.Width, parked.Height));
        Assert.Equal(LaptopAlone.Id, saved.Monitor!.Id);
        Assert.Same(saved, profiles[Single]);

        var restored = LocationProfiles.Switch(profiles, Single, Both, parked)!;
        Assert.Same(current.Monitor, restored.Monitor);
        Assert.NotSame(profiles[Both], restored);
        Assert.Equal((1096d, 280d, 300d, 250d), (restored.OffsetX, restored.OffsetY, restored.Width, restored.Height));
    }

    [Fact]
    public void ResolutionOrScalingChange_KeepsCurrent()
    {
        var scaled = Mon.Make("LEN", 0x4094, 0, Mon.R(0, 0, 1128, 634), dpi: 144, primary: true);
        var old = LocationProfiles.SetupKey(new[] { Laptop });
        foreach (var monitor in new[] { LaptopAlone, scaled })
        {
            var key = LocationProfiles.SetupKey(new[] { monitor });
            var profiles = new Dictionary<string, FrameProfile> { [key] = At(monitor, 50, 60) };
            Assert.Null(LocationProfiles.Switch(profiles, old, key, At(Laptop, 1, 2)));
        }
    }

    [Fact]
    public void Replug_AfterManualMove_KeepsNewMonitor()
    {
        var profiles = new Dictionary<string, FrameProfile>();
        Assert.Null(LocationProfiles.Switch(profiles, Both, Single, At(L24, 1096, 280)));
        var moved = At(LaptopAlone, 50, 60, 400, 300);
        Assert.Null(LocationProfiles.Switch(profiles, Single, Both, moved));
        Assert.Same(moved, profiles[Single]);
    }

    [Fact]
    public void Profiles_RoundTripThroughConfigJson()
    {
        var key = LocationProfiles.SetupKey(new[] { Laptop, L24 });
        var config = new AppConfig { Settings = { LastSetup = key } };
        config.Frames.Add(new FrameConfig { Profiles = { [key] = At(L24, 700, 280) } });
        var back = ConfigStore.Deserialize(ConfigStore.Serialize(config));
        Assert.Equal(key, back.Settings.LastSetup);
        var profile = back.Frames[0].Profiles[key];
        Assert.Equal(("LEN-67DD-0", 700d, 280d), (profile.Monitor!.Id, profile.OffsetX, profile.OffsetY));
    }
}
