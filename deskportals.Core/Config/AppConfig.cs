using DeskPortals.Core.Monitors;

namespace DeskPortals.Core.Config;

/// <summary>Root of %APPDATA%\deskportals\config.json.</summary>
public sealed class AppConfig
{
    public int SchemaVersion { get; set; } = ConfigStore.CurrentSchemaVersion;
    public AppSettings Settings { get; set; } = new();

    /// <summary>Default frame style set in Settings. Null values fall back to the built-in defaults.</summary>
    public FrameDefaults Defaults { get; set; } = new();

    public List<FrameConfig> Frames { get; set; } = new();
}

public sealed class AppSettings
{
    public bool StartOnLogin { get; set; } = true;
    public bool DoubleClickToHide { get; set; }

    /// <summary>Allows deskportals-cli commands that change frames. Reading state is always allowed.</summary>
    public bool AllowWriteCommands { get; set; }

    /// <summary>Legacy DeskFrame value; there is no UI for it, but it is still applied when set.</summary>
    public bool? BlurBackground { get; set; }

    /// <summary>Display setup when frames were last placed (LocationProfiles.SetupKey); null until the first placement.</summary>
    public string? LastSetup { get; set; }

    /// <summary>Look of the dialogs and menus: "System" (follow Windows), "Light" or "Dark".</summary>
    public string Theme { get; set; } = "System";
}

/// <summary>Default style for new frames. Each property name matches the frame property it sets.</summary>
public sealed class FrameDefaults
{
    public double? IdleOpacity { get; set; }
    public double? AnimationSpeed { get; set; }
    public double? MaxGrayScaleStrength { get; set; }
    public bool? GrayScaleEnabled { get; set; }
    public bool? GrayScaleEnabled_InactiveOnly { get; set; }
    public string? TitleFontFamily { get; set; }
    public string? ItemFontFamily { get; set; }
    public bool? ShowHiddenFiles { get; set; }
    public bool? ShowFileExtension { get; set; }
    public bool? ShowFileExtensionIcon { get; set; }
    public bool? ShowHiddenFilesIcon { get; set; }
    public bool? ShowDisplayName { get; set; }
    public bool? BorderEnabled { get; set; }
    public bool? ActiveBorderEnabled { get; set; }
    public bool? ActiveBackgroundEnabled { get; set; }
    public bool? ActiveTitleTextEnabled { get; set; }
    public string? TitleTextAlignment { get; set; }
    public string? FileFilterRegex { get; set; }
    public string? FileFilterHideRegex { get; set; }
    public string? TitleBarColor { get; set; }
    public string? TitleTextColor { get; set; }
    public string? ListViewBackgroundColor { get; set; }
    public string? ActiveBackgroundColor { get; set; }
    public string? ActiveTitleTextColor { get; set; }
    public string? ActiveBorderColor { get; set; }
    public string? ListViewFontColor { get; set; }
    public string? ListViewFontShadowColor { get; set; }
    public int? Opacity { get; set; }
    public int? SortBy { get; set; }
    public int? FolderOrder { get; set; }
    public double? TitleFontSize { get; set; }
    public int? IconSize { get; set; }
}

/// <summary>One frame. Initial values match the field initializers in the app's Instance class.</summary>
public sealed class FrameConfig
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>FrameKind.Folder (a folder or file frame) or FrameKind.Meter (Claude usage meter, no folder).</summary>
    public string Kind { get; set; } = FrameKind.Folder;

    public string Name { get; set; } = "";
    public string Folder { get; set; } = "empty";
    public string? TitleText { get; set; }
    public double PosX { get; set; }
    public double PosY { get; set; }

    /// <summary>Monitor the frame belongs to; null until assigned (frames from before monitor support).</summary>
    public MonitorRef? Monitor { get; set; }

    /// <summary>Offset from the monitor's work area, in the monitor's DIPs.</summary>
    public double OffsetX { get; set; }

    public double OffsetY { get; set; }
    public double Width { get; set; } = 175;
    public double Height { get; set; } = 215;

    /// <summary>Monitor, offset and size per display setup, keyed by LocationProfiles.SetupKey.</summary>
    public Dictionary<string, FrameProfile> Profiles { get; set; } = new();

    public bool IsLocked { get; set; }
    public bool Minimized { get; set; }
    public int IconSize { get; set; } = 32;
    public double IdleOpacity { get; set; } = 1.0;
    public double AnimationSpeed { get; set; } = 1.0;
    public double MaxGrayScaleStrength { get; set; } = 1.0;
    public bool GrayScaleEnabled { get; set; }
    public bool GrayScaleEnabled_InactiveOnly { get; set; }
    public string TitleFontFamily { get; set; } = "Segoe UI";
    public string ItemFontFamily { get; set; } = "Segoe UI";
    public double TitleFontSize { get; set; } = 13;
    public bool ShowHiddenFiles { get; set; }
    public bool LastAccessedToFirstRow { get; set; }
    public bool EnableCustomItemsOrder { get; set; } = true;
    public bool ShowFileExtension { get; set; }
    public bool ShowFileExtensionIcon { get; set; }
    public bool ShowHiddenFilesIcon { get; set; }
    public bool ShowDisplayName { get; set; } = true;
    public bool ShowInGrid { get; set; } = true;
    /// <summary>With ShowInGrid (icons): Explorer's List view instead of icons.</summary>
    public bool ShowAsList { get; set; }
    public bool AutoExpandOnCursor { get; set; }
    public bool ShowShortcutArrow { get; set; } = true;
    public bool FolderOpenInsideFrame { get; set; } = true;
    public bool HideTitleBarIconsWhenInactive { get; set; }
    public bool SnapWidthToIconWidth { get; set; }
    public bool SnapWidthToIconWidth_PlusScrollbarWidth { get; set; }
    public bool CheckFolderSize { get; set; }
    public string TitleBarColor { get; set; } = "#0C000000";
    public string TitleTextColor { get; set; } = "#FFFFFF";
    public string ActiveTitleTextColor { get; set; } = "#FFFFFF";
    public string TitleTextAlignment { get; set; } = "Center";
    public string BorderColor { get; set; } = "#FFFFFF";
    public bool BorderEnabled { get; set; }
    public bool ActiveBorderEnabled { get; set; }
    public bool ActiveBackgroundEnabled { get; set; }
    public bool ActiveTitleTextEnabled { get; set; }
    public string FileFilterRegex { get; set; } = "";
    public string FileFilterHideRegex { get; set; } = "";
    public string ListViewBackgroundColor { get; set; } = "#0C000000";
    public string ActiveBackgroundColor { get; set; } = "#0C000000";
    public string ActiveBorderColor { get; set; } = "#FFFFFF";
    public string ListViewFontColor { get; set; } = "#FFFFFF";
    public string ListViewFontShadowColor { get; set; } = "#000000";
    public int Opacity { get; set; } = 26;
    public int SortBy { get; set; } = 1;
    public int FolderOrder { get; set; }
    public int[]? ShowOnVirtualDesktops { get; set; }
    public List<string> LastAccessedFiles { get; set; } = new();
    public List<CustomOrderEntry> CustomOrderFiles { get; set; } = new();
}

/// <summary>Values of FrameConfig.Kind, also shown as the frame kind in state.json and the CLI.</summary>
public static class FrameKind
{
    public const string Folder = "folder";
    public const string Meter = "meter";
}

/// <summary>Position of one item in a frame's custom order.</summary>
public sealed class CustomOrderEntry
{
    public string FileId { get; set; } = "";
    public int Index { get; set; }
}
