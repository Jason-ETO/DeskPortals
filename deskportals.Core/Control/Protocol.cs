using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskPortals.Core.Control;

public static class Commands
{
    public const string State = "state";
    public const string Move = "frame.move";
    public const string Resize = "frame.resize";
    public const string Lock = "frame.lock";
    public const string Unlock = "frame.unlock";
    public const string Minimize = "frame.minimize";
    public const string Restore = "frame.restore";
    public const string Reload = "reload";
    public const string Quit = "quit";

    private static readonly HashSet<string> All = new() { State, Move, Resize, Lock, Unlock, Minimize, Restore, Reload, Quit };

    public static bool IsKnown(string command) => All.Contains(command);

    /// <summary>Commands that change frames; they need the write-commands setting.</summary>
    public static bool IsWrite(string command) => command != State && command != Quit;
}

/// <summary>One request per pipe connection, sent as a single JSON line.</summary>
public sealed class ControlRequest
{
    public string Command { get; set; } = "";

    /// <summary>Frame GUID or name.</summary>
    public string? Frame { get; set; }

    public double? X { get; set; }
    public double? Y { get; set; }

    /// <summary>For frame.move: "primary", a 1-based index or a monitor id. X and Y are then an offset from its work area in its DIPs.</summary>
    public string? Monitor { get; set; }
    public double? Width { get; set; }
    public double? Height { get; set; }
}

/// <summary>The reply to a ControlRequest, sent as a single JSON line.</summary>
public sealed class ControlResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public StateSnapshot? State { get; set; }

    public static ControlResponse Success(StateSnapshot? state = null) => new() { Ok = true, State = state };

    public static ControlResponse Failure(string error) => new() { Ok = false, Error = error };
}

/// <summary>Single-line JSON for the pipe. Source-generated so the NativeAOT CLI can use it.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ControlRequest))]
[JsonSerializable(typeof(ControlResponse))]
public partial class CompactJson : JsonSerializerContext
{
}

/// <summary>Indented JSON for state.json and "state --json".</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(StateSnapshot))]
public partial class IndentedJson : JsonSerializerContext
{
}

public static class StateStore
{
    public static string Serialize(StateSnapshot state) => JsonSerializer.Serialize(state, IndentedJson.Default.StateSnapshot);

    public static StateSnapshot? Deserialize(string json) => JsonSerializer.Deserialize(json, IndentedJson.Default.StateSnapshot);

    public static void Save(string path, StateSnapshot state) => AtomicFile.WriteAllText(path, Serialize(state));
}
