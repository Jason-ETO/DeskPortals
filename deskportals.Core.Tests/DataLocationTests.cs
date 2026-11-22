using DeskPortals.Core.Config;
using Xunit;

namespace DeskPortals.Core.Tests;

public class DataLocationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "deskportals-tests-" + Guid.NewGuid());
    private string OldFolder => Path.Combine(_root, "appdata", "deskportals");
    private string NewFolder => Path.Combine(_root, "app");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Fact]
    public void Choose_WritableExeFolder_UsesIt()
    {
        Assert.Equal(@"D:\Apps\deskportals", DataLocation.Choose(@"D:\Apps\deskportals", @"C:\AppData\deskportals", _ => true));
    }

    [Fact]
    public void Choose_ReadOnlyExeFolder_FallsBackToAppData()
    {
        Assert.Equal(@"C:\AppData\deskportals", DataLocation.Choose(@"C:\Program Files\deskportals", @"C:\AppData\deskportals", _ => false));
    }

    [Fact]
    public void RewriteFolders_ChangesOnlyFoldersUnderTheOldRoot()
    {
        var config = new AppConfig();
        config.Frames.Add(new FrameConfig { Folder = @"C:\Users\jason\AppData\Roaming\deskportals\shortcuts\abc" });
        config.Frames.Add(new FrameConfig { Folder = @"D:\Desktop\Notes" });
        config.Frames.Add(new FrameConfig { Folder = @"C:\Users\jason\AppData\Roaming\deskportals-other\x" });

        DataLocation.RewriteFolders(config, @"C:\Users\jason\AppData\Roaming\deskportals", @"D:\Desktop\deskportals-win-x64\");

        Assert.Equal(@"D:\Desktop\deskportals-win-x64\shortcuts\abc", config.Frames[0].Folder);
        Assert.Equal(@"D:\Desktop\Notes", config.Frames[1].Folder);
        Assert.Equal(@"C:\Users\jason\AppData\Roaming\deskportals-other\x", config.Frames[2].Folder);
    }

    [Fact]
    public void Migrate_MovesEverythingAndRewritesFileFrames()
    {
        string shortcut = Path.Combine(OldFolder, "shortcuts", "abc");
        Directory.CreateDirectory(shortcut);
        File.WriteAllText(Path.Combine(shortcut, "app.lnk"), "x");
        File.WriteAllText(Path.Combine(OldFolder, "state.json"), "{}");
        var config = new AppConfig();
        config.Frames.Add(new FrameConfig { Name = "Files", Folder = shortcut });
        config.Frames.Add(new FrameConfig { Name = "Docs", Folder = Path.Combine(_root, "docs") });
        ConfigStore.Save(Path.Combine(OldFolder, "config.json"), config);

        Assert.True(DataLocation.Migrate(OldFolder, NewFolder, out string? cleanupError));

        Assert.Null(cleanupError);
        Assert.False(Directory.Exists(OldFolder));
        Assert.True(File.Exists(Path.Combine(NewFolder, "shortcuts", "abc", "app.lnk")));
        Assert.True(File.Exists(Path.Combine(NewFolder, "state.json")));
        var moved = ConfigStore.Load(Path.Combine(NewFolder, "config.json"))!;
        Assert.Equal(Path.Combine(NewFolder, "shortcuts", "abc"), moved.Frames[0].Folder);
        Assert.Equal(Path.Combine(_root, "docs"), moved.Frames[1].Folder);
    }

    [Fact]
    public void Migrate_NewFolderAlreadyHasConfig_DoesNothing()
    {
        ConfigStore.Save(Path.Combine(OldFolder, "config.json"), new AppConfig());
        ConfigStore.Save(Path.Combine(NewFolder, "config.json"), new AppConfig());

        Assert.False(DataLocation.Migrate(OldFolder, NewFolder, out _));
        Assert.True(File.Exists(Path.Combine(OldFolder, "config.json")));
    }

    [Fact]
    public void Migrate_NoOldConfig_DoesNothing()
    {
        Assert.False(DataLocation.Migrate(OldFolder, NewFolder, out _));
        Assert.False(Directory.Exists(NewFolder));
    }

    [Fact]
    public void Migrate_SameFolder_DoesNothing()
    {
        ConfigStore.Save(Path.Combine(OldFolder, "config.json"), new AppConfig());
        Assert.False(DataLocation.Migrate(OldFolder, OldFolder + Path.DirectorySeparatorChar, out _));
    }

    [Fact]
    public void Migrate_InvalidConfig_IsMovedAsItIs()
    {
        Directory.CreateDirectory(OldFolder);
        File.WriteAllText(Path.Combine(OldFolder, "config.json"), "not json");

        Assert.True(DataLocation.Migrate(OldFolder, NewFolder, out _));
        Assert.Equal("not json", File.ReadAllText(Path.Combine(NewFolder, "config.json")));
        Assert.False(Directory.Exists(OldFolder));
    }

    [Fact]
    public void MoveDirectory_MovesContents()
    {
        string from = Path.Combine(_root, "from");
        Directory.CreateDirectory(Path.Combine(from, "sub"));
        File.WriteAllText(Path.Combine(from, "sub", "a.lnk"), "x");
        string to = Path.Combine(_root, "to");

        DataLocation.MoveDirectory(from, to);

        Assert.False(Directory.Exists(from));
        Assert.True(File.Exists(Path.Combine(to, "sub", "a.lnk")));
    }
}
