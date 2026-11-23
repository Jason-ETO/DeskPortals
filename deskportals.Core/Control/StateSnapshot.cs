namespace DeskPortals.Core.Control;

/// <summary>Contents of state.json (in the data folder) and of the CLI "state" command.</summary>
public sealed class StateSnapshot
{
    public int SchemaVersion { get; set; } = 1;
    public DateTimeOffset UpdatedAt { get; set; }
    public AppInfo App { get; set; } = new();
    public List<FrameState> Frames { get; set; } = new();
    public List<MonitorState> Monitors { get; set; } = new();
    public List<ErrorEntry> Errors { get; set; } = new();
}

public sealed class AppInfo
{
    public string Version { get; set; } = "";
    public int ProcessId { get; set; }

    /// <summary>False in the last state written when the app exits.</summary>
    public bool Running { get; set; }

    public bool WriteCommandsEnabled { get; set; }
}

/// <summary>X, Y, Width and Height are in DIPs, in desktop coordinates.</summary>
public sealed class FrameState
{
    public Guid Id { get; set; }

    /// <summary>"folder" (a folder or file frame) or "html" (a web page); see Config.FrameKind.</summary>
    public string Kind { get; set; } = "folder";

    public string Name { get; set; } = "";
    public string Title { get; set; } = "";
    public string Folder { get; set; } = "";

    /// <summary>HTML frames: the file or URL the frame opens.</summary>
    public string? Source { get; set; }
    public bool FolderMissing { get; set; }

    /// <summary>Id of the monitor the frame is shown on.</summary>
    public string Monitor { get; set; } = "";

    /// <summary>Id of the monitor the frame belongs to; differs from Monitor while parked.</summary>
    public string AssignedMonitor { get; set; } = "";

    /// <summary>True while the assigned monitor is missing and the frame is shown on the primary monitor.</summary>
    public bool Parked { get; set; }

    /// <summary>Offset from the assigned monitor's work area, in that monitor's DIPs.</summary>
    public double OffsetX { get; set; }

    public double OffsetY { get; set; }

    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool Locked { get; set; }
    public bool Minimized { get; set; }

    /// <summary>The last time the frame showed a folder; null until the first load.</summary>
    public FolderLoad? LastLoad { get; set; }
}

/// <summary>How long a folder took to show, from the start of the load.</summary>
public sealed class FolderLoad
{
    public string Folder { get; set; } = "";
    public int Items { get; set; }

    /// <summary>Until every item was shown (cached icons or a generic one).</summary>
    public long ItemsMs { get; set; }

    /// <summary>Until every icon was shown; null while icons are still loading.</summary>
    public long? IconsMs { get; set; }
}

/// <summary>Bounds and work area are in physical pixels.</summary>
public sealed class MonitorState
{
    /// <summary>Stable id used by frames and by deskportals-cli --monitor.</summary>
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    /// <summary>GDI device name, e.g. \\.\DISPLAY1. Can change after a reboot or driver update.</summary>
    public string DeviceName { get; set; } = "";
    public bool Primary { get; set; }
    public RectState Bounds { get; set; } = new();
    public RectState WorkArea { get; set; } = new();
    public int Dpi { get; set; }
}

public sealed class RectState
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}

public sealed class ErrorEntry
{
    public DateTimeOffset Time { get; set; }
    public string Message { get; set; } = "";
}
