using DeskPortals.Core.Config;
using DeskPortals.Core.Monitors;
using Xunit;

namespace DeskPortals.Core.Tests;

public class LocationProfilesTests
{
    private static readonly MonitorInfo Laptop = Mon.Make("LEN", 0x4094, 0, Mon.R(0, 0, 1128, 634), primary: true);
    private static readonly MonitorInfo LaptopAlone = Mon.Make("LEN", 0x4094, 0, Mon.R(0, 0, 1920, 1080), primary: true);
    private static readonly MonitorInfo L24 = Mon.Make("LEN", 0x67DD, 0, Mon.R(-396, -1080, 1920, 1080));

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
        Assert.Null(LocationProfiles.Switch(profiles, "A", "A", At(Laptop, 1, 2)));
        Assert.Empty(profiles);
    }

    [Fact]
    public void Switch_FirstTimeSetup_SavesOldAndKeepsCurrent()
    {
        var profiles = new Dictionary<string, FrameProfile>();
        var current = At(L24, 700, 280);
        Assert.Null(LocationProfiles.Switch(profiles, "both", "laptop", current));
        Assert.Same(current, profiles["both"]);
    }

    [Fact]
    public void Switch_NoOldSetup_SavesNothing()
    {
        var profiles = new Dictionary<string, FrameProfile>();
        Assert.Null(LocationProfiles.Switch(profiles, null, "both", At(L24, 700, 280)));
        Assert.Empty(profiles);
    }

    [Fact]
    public void HandMoveInOneSetup_DoesNotChangeTheOther()
    {
        // Two screens: frame on L24. Unplug: no laptop profile yet, so it keeps its values (parked).
        var profiles = new Dictionary<string, FrameProfile>();
        Assert.Null(LocationProfiles.Switch(profiles, "both", "laptop", At(L24, 1096, 280)));
        // Moved and resized by hand on the laptop; replug restores the two-screen profile.
        var restored = LocationProfiles.Switch(profiles, "laptop", "both", At(LaptopAlone, 50, 60, 400, 300));
        Assert.Equal("LEN-67DD-0", restored!.Monitor!.Id);
        Assert.Equal((1096d, 280d, 300d, 250d), (restored.OffsetX, restored.OffsetY, restored.Width, restored.Height));
        // Unplug again: the laptop profile comes back.
        restored = LocationProfiles.Switch(profiles, "both", "laptop", At(L24, 1096, 280));
        Assert.Equal("LEN-4094-0", restored!.Monitor!.Id);
        Assert.Equal((50d, 60d, 400d, 300d), (restored.OffsetX, restored.OffsetY, restored.Width, restored.Height));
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
