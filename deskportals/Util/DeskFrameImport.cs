using DeskPortals.Core.Config;
using Microsoft.Win32;
using System.Diagnostics;
using System.Globalization;
using System.IO;

/// <summary>One-time import of DeskFrame's registry settings into config.json.</summary>
public static class DeskFrameImport
{
    private const string KeyPath = @"SOFTWARE\DeskFrame";
    private const string RunKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>
    /// Imports HKCU\SOFTWARE\DeskFrame into configPath and moves file-frame shortcut folders into shortcutsFolder.
    /// The registry key and DeskFrame's autostart entry are deleted only after config.json is written and read back.
    /// Does nothing when the key does not exist.
    /// </summary>
    public static void Run(string configPath, string shortcutsFolder)
    {
        RegistrySnapshot? snapshot = ReadSnapshot();
        if (snapshot == null) return;

        string oldShortcutRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskFrame");
        var result = RegistryImport.Import(snapshot, oldShortcutRoot, shortcutsFolder, CultureInfo.CurrentCulture);

        foreach (var move in result.FolderMoves)
        {
            try
            {
                if (Directory.Exists(move.From) && !Directory.Exists(move.To))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(move.To)!);
                    DataLocation.MoveDirectory(move.From, move.To);   // %APPDATA% and the exe folder can be on different drives
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Moving {move.From} failed: {ex.Message}");
            }
        }

        ConfigStore.Save(configPath, result.Config);
        AppConfig? readBack = ConfigStore.Load(configPath);
        if (readBack == null || ConfigStore.Serialize(readBack) != ConfigStore.Serialize(result.Config))
        {
            throw new InvalidDataException("config.json does not match the imported settings.");
        }

        Registry.CurrentUser.DeleteSubKeyTree(KeyPath, throwOnMissingSubKey: false);
        using (RegistryKey? run = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true))
        {
            run?.DeleteValue("DeskFrame", throwOnMissingValue: false);
        }
    }

    private static RegistrySnapshot? ReadSnapshot()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(KeyPath);
        if (key == null) return null;

        var snapshot = new RegistrySnapshot();
        CopyValues(key, snapshot.Root);
        using RegistryKey? instances = key.OpenSubKey("Instances");
        if (instances != null)
        {
            foreach (string name in instances.GetSubKeyNames())
            {
                using RegistryKey? instance = instances.OpenSubKey(name);
                if (instance == null) continue;
                var values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                CopyValues(instance, values);
                snapshot.Instances[name] = values;
            }
        }
        return snapshot;
    }

    private static void CopyValues(RegistryKey key, Dictionary<string, object> target)
    {
        foreach (string name in key.GetValueNames())
        {
            object? value = key.GetValue(name);
            if (value != null) target[name] = value;
        }
    }
}
