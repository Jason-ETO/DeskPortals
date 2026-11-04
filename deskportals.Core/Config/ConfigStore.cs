using System.Text.Json;

namespace DeskPortals.Core.Config;

/// <summary>Reads and writes config.json. Writes are atomic: a temp file is written, flushed, then moved over the target.</summary>
public static class ConfigStore
{
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static string Serialize(AppConfig config) => JsonSerializer.Serialize(config, Options);

    /// <exception cref="InvalidDataException">The JSON is invalid or has an unsupported schema version.</exception>
    public static AppConfig Deserialize(string json)
    {
        AppConfig? config;
        try
        {
            config = JsonSerializer.Deserialize<AppConfig>(json, Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"config.json is not valid JSON: {ex.Message}", ex);
        }
        if (config == null)
        {
            throw new InvalidDataException("config.json is empty.");
        }
        if (config.SchemaVersion < 1 || config.SchemaVersion > CurrentSchemaVersion)
        {
            throw new InvalidDataException($"config.json has unsupported schema version {config.SchemaVersion}.");
        }
        return config;
    }

    /// <summary>Returns null when the file does not exist.</summary>
    /// <exception cref="InvalidDataException">The file is invalid or has an unsupported schema version.</exception>
    public static AppConfig? Load(string path)
    {
        if (!File.Exists(path)) return null;
        return Deserialize(File.ReadAllText(path));
    }

    public static void Save(string path, AppConfig config)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string tempPath = path + ".tmp";
        using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var writer = new StreamWriter(stream))
        {
            writer.Write(Serialize(config));
            writer.Flush();
            stream.Flush(flushToDisk: true);
        }
        File.Move(tempPath, path, overwrite: true);
    }
}
