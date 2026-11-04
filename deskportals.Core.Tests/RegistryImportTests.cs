using System.Globalization;
using DeskPortals.Core.Config;
using Xunit;

namespace DeskPortals.Core.Tests;

public class RegistryImportTests
{
    private const string OldRoot = @"C:\Users\jason\AppData\Roaming\DeskFrame";
    private const string NewRoot = @"C:\Users\jason\AppData\Roaming\deskportals\shortcuts";

    private static ImportResult Import(RegistrySnapshot snapshot, string culture = "en-US") =>
        RegistryImport.Import(snapshot, OldRoot, NewRoot, CultureInfo.GetCultureInfo(culture));

    private static RegistrySnapshot WithFrame(string key, Dictionary<string, object> values)
    {
        var s = new RegistrySnapshot();
        s.Instances[key] = values;
        return s;
    }

    [Fact]
    public void Frame_AllValueKindsAreMapped()
    {
        var snapshot = WithFrame("Docs", new()
        {
            ["Name"] = "Docs",
            ["Folder"] = @"D:\Docs",
            ["TitleText"] = "My docs",
            ["PosX"] = "120.5",
            ["PosY"] = "40",
            ["Width"] = "300",
            ["Height"] = "250",
            ["IsLocked"] = "True",
            ["Minimized"] = "False",
            ["IconSize"] = 48,
            ["Opacity"] = "80",
            ["SortBy"] = 3,
            ["TitleTextAlignment"] = "Left",
            ["TitleBarColor"] = "#FF112233",
            ["LastAccesedToFirstRow"] = "True",
            ["AutoExpandonCursor"] = "True",
            ["ShowOnVirtualDesktops"] = "1,3",
            ["LastAccessedFiles"] = new[] { @"D:\Docs\a.txt", @"D:\Docs\b.txt" },
            ["CustomOrderFiles"] = new[] { "111,0", "222,5" },
        });

        var f = Import(snapshot).Config.Frames.Single();

        Assert.Equal("Docs", f.Name);
        Assert.Equal(@"D:\Docs", f.Folder);
        Assert.Equal("My docs", f.TitleText);
        Assert.Equal(120.5, f.PosX);
        Assert.Equal(40, f.PosY);
        Assert.Equal(300, f.Width);
        Assert.Equal(250, f.Height);
        Assert.True(f.IsLocked);
        Assert.False(f.Minimized);
        Assert.Equal(48, f.IconSize);
        Assert.Equal(80, f.Opacity);
        Assert.Equal(3, f.SortBy);
        Assert.Equal("Left", f.TitleTextAlignment);
        Assert.Equal("#FF112233", f.TitleBarColor);
        Assert.True(f.LastAccessedToFirstRow);
        Assert.True(f.AutoExpandOnCursor);
        Assert.Equal(new[] { 1, 3 }, f.ShowOnVirtualDesktops);
        Assert.Equal(new[] { @"D:\Docs\a.txt", @"D:\Docs\b.txt" }, f.LastAccessedFiles);
        Assert.Equal(2, f.CustomOrderFiles.Count);
        Assert.Equal("222", f.CustomOrderFiles[1].FileId);
        Assert.Equal(5, f.CustomOrderFiles[1].Index);
    }

    [Fact]
    public void Frame_MissingValues_KeepDefaults()
    {
        var f = Import(WithFrame("Docs", new() { ["Name"] = "Docs", ["Folder"] = @"D:\Docs" })).Config.Frames.Single();
        var defaults = new FrameConfig();

        Assert.Equal(defaults.Width, f.Width);
        Assert.Equal(defaults.Opacity, f.Opacity);
        Assert.Equal(defaults.ShowDisplayName, f.ShowDisplayName);
        Assert.Equal(defaults.TitleBarColor, f.TitleBarColor);
        Assert.Null(f.TitleText);
        Assert.Null(f.ShowOnVirtualDesktops);
        Assert.Empty(f.LastAccessedFiles);
    }

    [Fact]
    public void Frame_UnparsableValues_KeepDefaults()
    {
        var f = Import(WithFrame("Docs", new() { ["Name"] = "Docs", ["Width"] = "wide", ["IsLocked"] = "yes", ["ShowOnVirtualDesktops"] = "1,x" }))
            .Config.Frames.Single();

        Assert.Equal(175, f.Width);
        Assert.False(f.IsLocked);
        Assert.Null(f.ShowOnVirtualDesktops);
    }

    [Fact]
    public void Frame_EmptyVirtualDesktops_IsEmptyArray()
    {
        var f = Import(WithFrame("Docs", new() { ["Name"] = "Docs", ["ShowOnVirtualDesktops"] = "" })).Config.Frames.Single();

        Assert.NotNull(f.ShowOnVirtualDesktops);
        Assert.Empty(f.ShowOnVirtualDesktops!);
    }

    [Fact]
    public void Frame_NumbersUseTheGivenCulture()
    {
        var f = Import(WithFrame("Docs", new() { ["Name"] = "Docs", ["PosX"] = "120,5", ["IdleOpacity"] = "0,4" }), "de-DE")
            .Config.Frames.Single();

        Assert.Equal(120.5, f.PosX);
        Assert.Equal(0.4, f.IdleOpacity);
    }

    [Fact]
    public void Frame_IconSizeIsClamped()
    {
        var f = Import(WithFrame("Docs", new() { ["Name"] = "Docs", ["IconSize"] = 4 })).Config.Frames.Single();

        Assert.Equal(16, f.IconSize);
    }

    [Fact]
    public void Frame_NameFallsBackToKeyName()
    {
        Assert.Equal("Photos", Import(WithFrame("Photos", new() { ["Folder"] = @"D:\Photos" })).Config.Frames.Single().Name);
    }

    [Fact]
    public void EmptyPlaceholderFrames_AreSkipped()
    {
        var snapshot = WithFrame("empty", new() { ["Name"] = "empty", ["Folder"] = "empty" });
        snapshot.Instances["Docs"] = new() { ["Name"] = "Docs" };

        Assert.Equal("Docs", Import(snapshot).Config.Frames.Single().Name);
    }

    [Fact]
    public void EachFrameGetsAUniqueId()
    {
        var snapshot = WithFrame("A", new() { ["Name"] = "A" });
        snapshot.Instances["B"] = new() { ["Name"] = "B" };

        var ids = Import(snapshot).Config.Frames.Select(f => f.Id).ToList();

        Assert.DoesNotContain(Guid.Empty, ids);
        Assert.Equal(2, ids.Distinct().Count());
    }

    [Fact]
    public void ShortcutFolder_IsRebasedAndMoveIsReported()
    {
        string oldFolder = OldRoot + @"\0f8fad5b-d9cb-469f-a165-70867728950e";
        string newFolder = NewRoot + @"\0f8fad5b-d9cb-469f-a165-70867728950e";
        var snapshot = WithFrame("0f8fad5b-d9cb-469f-a165-70867728950e", new()
        {
            ["Name"] = "0f8fad5b-d9cb-469f-a165-70867728950e",
            ["Folder"] = oldFolder,
            ["LastAccessedFiles"] = new[] { oldFolder + @"\app.lnk", @"D:\other.txt" },
        });

        var result = Import(snapshot);
        var f = result.Config.Frames.Single();

        Assert.Equal(newFolder, f.Folder);
        Assert.Equal(new[] { newFolder + @"\app.lnk", @"D:\other.txt" }, f.LastAccessedFiles);
        Assert.Equal(new FolderMove(oldFolder, newFolder), result.FolderMoves.Single());
    }

    [Fact]
    public void ShortcutFolder_MatchIsCaseInsensitive_AndNeedsSeparator()
    {
        var snapshot = WithFrame("a", new() { ["Name"] = "a", ["Folder"] = OldRoot.ToLowerInvariant() + @"\abc" });
        snapshot.Instances["b"] = new() { ["Name"] = "b", ["Folder"] = OldRoot + @"Other\abc" };

        var result = Import(snapshot);

        Assert.Equal(NewRoot + @"\abc", result.Config.Frames.Single(f => f.Name == "a").Folder);
        Assert.Equal(OldRoot + @"Other\abc", result.Config.Frames.Single(f => f.Name == "b").Folder);
        Assert.Single(result.FolderMoves);
    }

    [Fact]
    public void Root_SettingsAndDefaultsAreMapped()
    {
        var snapshot = new RegistrySnapshot();
        snapshot.Root["startOnLogin"] = "False";
        snapshot.Root["DoubleClickToHide"] = "True";
        snapshot.Root["blurBackground"] = "True";
        snapshot.Root["AutoUpdate"] = "True";
        snapshot.Root["Opacity"] = "90";
        snapshot.Root["TitleFontFamily"] = "Consolas";
        snapshot.Root["ShowHiddenFiles"] = "True";
        snapshot.Root["TitleFontSize"] = "14.5";

        var config = Import(snapshot).Config;

        Assert.False(config.Settings.StartOnLogin);
        Assert.True(config.Settings.DoubleClickToHide);
        Assert.True(config.Settings.BlurBackground);
        Assert.Equal(90, config.Defaults.Opacity);
        Assert.Equal("Consolas", config.Defaults.TitleFontFamily);
        Assert.True(config.Defaults.ShowHiddenFiles);
        Assert.Equal(14.5, config.Defaults.TitleFontSize);
        Assert.Null(config.Defaults.IconSize);
        Assert.Empty(config.Frames);
    }

    [Fact]
    public void Root_Missing_StartOnLoginDefaultsToTrue()
    {
        var config = Import(new RegistrySnapshot()).Config;

        Assert.True(config.Settings.StartOnLogin);
        Assert.False(config.Settings.DoubleClickToHide);
        Assert.Null(config.Settings.BlurBackground);
    }

    [Fact]
    public void ImportedConfig_SurvivesSaveAndLoad()
    {
        var snapshot = WithFrame("Docs", new() { ["Name"] = "Docs", ["PosX"] = "10.25", ["CustomOrderFiles"] = new[] { "1,2" } });
        var config = Import(snapshot).Config;

        var loaded = ConfigStore.Deserialize(ConfigStore.Serialize(config));

        Assert.Equal(ConfigStore.Serialize(config), ConfigStore.Serialize(loaded));
    }
}
