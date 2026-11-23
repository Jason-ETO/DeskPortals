using DeskPortals.Core.Config;
using Xunit;

namespace DeskPortals.Core.Tests;

public class ConfigStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskportals-tests-" + Guid.NewGuid());
    private string ConfigPath => Path.Combine(_dir, "config.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public void Load_MissingFile_ReturnsNull()
    {
        Assert.Null(ConfigStore.Load(ConfigPath));
    }

    [Fact]
    public void SaveThenLoad_RoundTripsAllValues()
    {
        var config = new AppConfig();
        config.Settings.StartOnLogin = false;
        config.Settings.BlurBackground = true;
        config.Defaults.Opacity = 80;
        config.Defaults.TitleFontFamily = "Consolas";
        config.Frames.Add(new FrameConfig
        {
            Name = "Docs",
            Folder = @"C:\Users\jason\Docs",
            PosX = 12.5,
            PosY = 40,
            IsLocked = true,
        });
        config.Frames.Add(new FrameConfig
        {
            Kind = FrameKind.Html,
            Name = "example.com",
            Folder = "",
            Source = "https://example.com/",
            RememberLastPage = true,
            LastPage = "https://example.com/news",
        });

        ConfigStore.Save(ConfigPath, config);
        var loaded = ConfigStore.Load(ConfigPath)!;

        Assert.Equal(ConfigStore.Serialize(config), ConfigStore.Serialize(loaded));
        Assert.Equal(config.Frames[0].Id, loaded.Frames[0].Id);
        Assert.Equal(12.5, loaded.Frames[0].PosX);
        Assert.Equal(FrameKind.Folder, loaded.Frames[0].Kind);
        Assert.Equal(FrameKind.Html, loaded.Frames[1].Kind);
        Assert.Equal("https://example.com/news", loaded.Frames[1].LastPage);
    }

    [Fact]
    public void Load_DropsRemovedSettings()
    {
        // Keys of removed features (decision 2026-11-23) are ignored on load and gone after the next save.
        string json = "{\"schemaVersion\":1,\"frames\":[{\"name\":\"Docs\",\"showFileExtension\":true,\"customOrderFiles\":[{\"fileId\":\"1\",\"index\":0}],\"lastAccessedFiles\":[\"a\"]}]}";

        string saved = ConfigStore.Serialize(ConfigStore.Deserialize(json));

        Assert.Contains("\"Docs\"", saved);
        Assert.DoesNotContain("showFileExtension", saved);
        Assert.DoesNotContain("customOrderFiles", saved);
        Assert.DoesNotContain("lastAccessedFiles", saved);
    }

    [Fact]
    public void Load_DropsUpstreamAuditSettings()
    {
        // Keys of the features removed in the upstream audit (2026-11-23).
        string json = "{\"schemaVersion\":1,\"settings\":{\"doubleClickToHide\":true}," +
            "\"defaults\":{\"grayScaleEnabled\":true,\"fileFilterRegex\":\"x\"}," +
            "\"frames\":[{\"name\":\"Docs\",\"autoExpandOnCursor\":true,\"showOnVirtualDesktops\":[1],\"grayScaleEnabled\":true," +
            "\"grayScaleEnabled_InactiveOnly\":true,\"maxGrayScaleStrength\":0.5,\"snapWidthToIconWidth\":true," +
            "\"snapWidthToIconWidth_PlusScrollbarWidth\":true,\"hideTitleBarIconsWhenInactive\":true," +
            "\"fileFilterRegex\":\"x\",\"fileFilterHideRegex\":\"y\"}]}";

        string saved = ConfigStore.Serialize(ConfigStore.Deserialize(json));

        Assert.Contains("\"Docs\"", saved);
        foreach (string key in new[] { "doubleClickToHide", "autoExpand", "VirtualDesktops", "GrayScale", "snapWidth", "hideTitleBarIcons", "fileFilter" })
            Assert.DoesNotContain(key, saved, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Save_CreatesDirectory_AndLeavesNoTempFile()
    {
        ConfigStore.Save(ConfigPath, new AppConfig());

        Assert.True(File.Exists(ConfigPath));
        Assert.Equal(new[] { ConfigPath }, Directory.GetFiles(_dir));
    }

    [Fact]
    public void Serialize_UsesCamelCaseAndSchemaVersion()
    {
        string json = ConfigStore.Serialize(new AppConfig());

        Assert.Contains("\"schemaVersion\": 1", json);
        Assert.Contains("\"startOnLogin\": true", json);
        Assert.Contains("\"frames\": []", json);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("{\"schemaVersion\": 2}")]
    [InlineData("{\"schemaVersion\": 0}")]
    public void Deserialize_InvalidOrUnsupported_Throws(string json)
    {
        Assert.Throws<InvalidDataException>(() => ConfigStore.Deserialize(json));
    }

    [Fact]
    public void Deserialize_MissingValues_UseDefaults()
    {
        var config = ConfigStore.Deserialize("{\"schemaVersion\": 1, \"frames\": [{\"name\": \"A\"}]}");

        Assert.True(config.Settings.StartOnLogin);
        Assert.False(config.Settings.AllowWriteCommands);
        var frame = config.Frames.Single();
        Assert.Equal(26, frame.Opacity);
        Assert.Equal("Center", frame.TitleTextAlignment);
        Assert.Equal(175, frame.Width);
    }
}
