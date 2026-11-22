namespace DeskPortals.Core.Config;

/// <summary>
/// Where deskportals keeps its data (config.json, state.json, shortcuts, icon cache): the folder of deskportals.exe,
/// or %APPDATA%\deskportals when that folder is read-only. Data from %APPDATA%\deskportals moves next to the exe once.
/// </summary>
public static class DataLocation
{
    private const string ConfigFile = "config.json";

    public static string Choose(string exeFolder, string appDataFolder, Func<string, bool> isWritable)
        => isWritable(exeFolder) ? exeFolder : appDataFolder;

    public static bool SameFolder(string a, string b)
        => string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Points frame folders under oldRoot (file-frame shortcut folders) at the same path under newRoot.</summary>
    public static void RewriteFolders(AppConfig config, string oldRoot, string newRoot)
    {
        string oldPrefix = oldRoot.TrimEnd('\\', '/');
        string newPrefix = newRoot.TrimEnd('\\', '/');
        foreach (var frame in config.Frames)
        {
            string folder = frame.Folder;
            if (folder.Length > oldPrefix.Length
                && folder.StartsWith(oldPrefix, StringComparison.OrdinalIgnoreCase)
                && (folder[oldPrefix.Length] == '\\' || folder[oldPrefix.Length] == '/'))
            {
                frame.Folder = newPrefix + folder.Substring(oldPrefix.Length);
            }
        }
    }

    /// <summary>
    /// Moves the data in oldFolder to newFolder when newFolder has no config.json and oldFolder has one.
    /// Everything is copied first; config.json is written last, with file-frame folders rewritten, and read back;
    /// only then is oldFolder deleted. Returns false when there was nothing to move.
    /// </summary>
    /// <exception cref="IOException">Copying or writing failed; newFolder has no config.json, so the move is retried next start.</exception>
    /// <returns>True when the data was moved. <paramref name="cleanupError"/> is set when oldFolder could not be deleted.</returns>
    public static bool Migrate(string oldFolder, string newFolder, out string? cleanupError)
    {
        cleanupError = null;
        if (SameFolder(oldFolder, newFolder)) return false;
        string oldFull = Path.GetFullPath(oldFolder).TrimEnd('\\', '/');
        string newFull = Path.GetFullPath(newFolder);
        if (newFull.StartsWith(oldFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;   // exe inside the old folder
        string oldConfig = Path.Combine(oldFolder, ConfigFile);
        string newConfig = Path.Combine(newFolder, ConfigFile);
        if (File.Exists(newConfig) || !File.Exists(oldConfig)) return false;

        Directory.CreateDirectory(newFolder);
        foreach (string dir in Directory.GetDirectories(oldFolder))
        {
            CopyDirectory(dir, Path.Combine(newFolder, Path.GetFileName(dir)));
        }
        foreach (string file in Directory.GetFiles(oldFolder))
        {
            if (string.Equals(Path.GetFileName(file), ConfigFile, StringComparison.OrdinalIgnoreCase)) continue;
            File.Copy(file, Path.Combine(newFolder, Path.GetFileName(file)), overwrite: true);
        }

        AppConfig config;
        try
        {
            config = ConfigStore.Load(oldConfig)!;
        }
        catch (InvalidDataException)
        {
            // Not readable: move it as it is; loading it next to the exe reports the problem as usual.
            File.Copy(oldConfig, newConfig);
            DeleteOld(oldFolder, ref cleanupError);
            return true;
        }
        RewriteFolders(config, oldFolder, newFolder);
        ConfigStore.Save(newConfig, config);
        AppConfig? readBack = ConfigStore.Load(newConfig);
        if (readBack == null || ConfigStore.Serialize(readBack) != ConfigStore.Serialize(config))
        {
            File.Delete(newConfig);
            throw new IOException($"{newConfig} does not match the settings in {oldConfig}.");
        }
        DeleteOld(oldFolder, ref cleanupError);
        return true;
    }

    private static void DeleteOld(string oldFolder, ref string? cleanupError)
    {
        try
        {
            Directory.Delete(oldFolder, recursive: true);
        }
        catch (Exception ex)
        {
            cleanupError = $"The old data folder {oldFolder} could not be deleted: {ex.Message}";
        }
    }

    /// <summary>Moves a folder, also to another drive (Directory.Move only works within one drive).</summary>
    public static void MoveDirectory(string from, string to)
    {
        if (string.Equals(Path.GetPathRoot(Path.GetFullPath(from)), Path.GetPathRoot(Path.GetFullPath(to)), StringComparison.OrdinalIgnoreCase))
        {
            Directory.Move(from, to);
            return;
        }
        CopyDirectory(from, to);
        Directory.Delete(from, recursive: true);
    }

    private static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
        }
        foreach (string dir in Directory.GetDirectories(from))
        {
            CopyDirectory(dir, Path.Combine(to, Path.GetFileName(dir)));
        }
    }
}
