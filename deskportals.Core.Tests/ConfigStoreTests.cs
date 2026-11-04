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
        config.Settings.DoubleClickToHide = true;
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
            ShowOnVirtualDesktops = new[] { 1, 3 },
            LastAccessedFiles = { @"C:\Users\jason\Docs\a.txt" },
            CustomOrderFiles = { new CustomOrderEntry { FileId = "123", Index = 2 } },
        });

        ConfigStore.Save(ConfigPath, config);
        var loaded = ConfigStore.Load(ConfigPath)!;

        Assert.Equal(ConfigStore.Serialize(config), ConfigStore.Serialize(loaded));
        Assert.Equal(config.Frames[0].Id, loaded.Frames[0].Id);
        Assert.Equal(12.5, loaded.Frames[0].PosX);
    }

    [Fact]
    public void Save_CreatesDirectory_AndLeavesNoTempFile()
    {
        ConfigStore.Save(ConfigPath, new AppConfig());

        Assert.True(File.Exists(ConfigPath));
        Assert.Equal(new[] { ConfigPath }, Directory.GetFiles(_dir));
    }

    [Fact]
    public void Save_OverwritesExistingFile()
    {
        ConfigStore.Save(ConfigPath, new AppConfig());
        var config = new AppConfig();
        config.Frames.Add(new FrameConfig { Name = "Second" });

        ConfigStore.Save(ConfigPath, config);

        Assert.Equal("Second", ConfigStore.Load(ConfigPath)!.Frames.Single().Name);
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
