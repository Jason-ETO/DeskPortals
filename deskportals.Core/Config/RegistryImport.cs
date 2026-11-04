using System.Globalization;

namespace DeskPortals.Core.Config;

/// <summary>Values read from HKCU\SOFTWARE\DeskFrame. Values are as the registry returns them: string, string[] or int.</summary>
public sealed class RegistrySnapshot
{
    /// <summary>Values directly under the DeskFrame key (app settings and default frame style).</summary>
    public Dictionary<string, object> Root { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>One entry per subkey of Instances, keyed by subkey name.</summary>
    public Dictionary<string, Dictionary<string, object>> Instances { get; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>A file-frame shortcut folder that must move from the DeskFrame to the deskportals data folder.</summary>
public sealed record FolderMove(string From, string To);

public sealed record ImportResult(AppConfig Config, IReadOnlyList<FolderMove> FolderMoves);

/// <summary>Maps DeskFrame registry settings to an AppConfig. Pure: reads and writes nothing.</summary>
public static class RegistryImport
{
    /// <param name="oldShortcutRoot">%APPDATA%\DeskFrame</param>
    /// <param name="newShortcutRoot">%APPDATA%\deskportals\shortcuts</param>
    /// <param name="culture">Culture DeskFrame wrote numbers with (the current culture on the same PC).</param>
    public static ImportResult Import(RegistrySnapshot snapshot, string oldShortcutRoot, string newShortcutRoot, CultureInfo culture)
    {
        var config = new AppConfig();
        var moves = new List<FolderMove>();
        var root = new Values(snapshot.Root, culture);

        config.Settings.StartOnLogin = root.Bool("startOnLogin") ?? true;
        config.Settings.DoubleClickToHide = root.Bool("DoubleClickToHide") ?? false;
        config.Settings.BlurBackground = root.Bool("blurBackground");

        var d = config.Defaults;
        d.IdleOpacity = root.Double("IdleOpacity");
        d.AnimationSpeed = root.Double("AnimationSpeed");
        d.MaxGrayScaleStrength = root.Double("MaxGrayScaleStrength");
        d.GrayScaleEnabled = root.Bool("GrayScaleEnabled");
        d.GrayScaleEnabled_InactiveOnly = root.Bool("GrayScaleEnabled_InactiveOnly");
        d.TitleFontFamily = root.String("TitleFontFamily");
        d.ItemFontFamily = root.String("ItemFontFamily");
        d.ShowHiddenFiles = root.Bool("ShowHiddenFiles");
        d.ShowFileExtension = root.Bool("ShowFileExtension");
        d.ShowFileExtensionIcon = root.Bool("ShowFileExtensionIcon");
        d.ShowHiddenFilesIcon = root.Bool("ShowHiddenFilesIcon");
        d.ShowDisplayName = root.Bool("ShowDisplayName");
        d.BorderEnabled = root.Bool("BorderEnabled");
        d.ActiveBorderEnabled = root.Bool("ActiveBorderEnabled");
        d.ActiveBackgroundEnabled = root.Bool("ActiveBackgroundEnabled");
        d.ActiveTitleTextEnabled = root.Bool("ActiveTitleTextEnabled");
        d.TitleTextAlignment = root.String("TitleTextAlignment");
        d.FileFilterRegex = root.String("FileFilterRegex");
        d.FileFilterHideRegex = root.String("FileFilterHideRegex");
        d.TitleBarColor = root.String("TitleBarColor");
        d.TitleTextColor = root.String("TitleTextColor");
        d.ListViewBackgroundColor = root.String("ListViewBackgroundColor");
        d.ActiveBackgroundColor = root.String("ActiveBackgroundColor");
        d.ActiveTitleTextColor = root.String("ActiveTitleTextColor");
        d.ActiveBorderColor = root.String("ActiveBorderColor");
        d.ListViewFontColor = root.String("ListViewFontColor");
        d.ListViewFontShadowColor = root.String("ListViewFontShadowColor");
        d.Opacity = root.Int("Opacity");
        d.SortBy = root.Int("SortBy");
        d.FolderOrder = root.Int("FolderOrder");
        d.TitleFontSize = root.Double("TitleFontSize");
        d.IconSize = root.Int("IconSize");

        foreach (var (keyName, values) in snapshot.Instances)
        {
            var v = new Values(values, culture);
            string name = v.String("Name") ?? keyName;
            if (name == "empty") continue; // placeholder frame without a folder; DeskFrame never loads these

            var f = new FrameConfig { Name = name };
            f.Folder = v.String("Folder") ?? f.Folder;
            string? newFolder = Rebase(f.Folder, oldShortcutRoot, newShortcutRoot);
            if (newFolder != null)
            {
                moves.Add(new FolderMove(f.Folder, newFolder));
                f.Folder = newFolder;
            }
            f.TitleText = v.String("TitleText");
            f.PosX = v.Double("PosX") ?? f.PosX;
            f.PosY = v.Double("PosY") ?? f.PosY;
            f.Width = v.Double("Width") ?? f.Width;
            f.Height = v.Double("Height") ?? f.Height;
            f.IsLocked = v.Bool("IsLocked") ?? f.IsLocked;
            f.Minimized = v.Bool("Minimized") ?? f.Minimized;
            f.IconSize = Math.Clamp(v.Int("IconSize") ?? f.IconSize, 16, 256);
            f.IdleOpacity = v.Double("IdleOpacity") ?? f.IdleOpacity;
            f.AnimationSpeed = v.Double("AnimationSpeed") ?? f.AnimationSpeed;
            f.MaxGrayScaleStrength = v.Double("MaxGrayScaleStrength") ?? f.MaxGrayScaleStrength;
            f.GrayScaleEnabled = v.Bool("GrayScaleEnabled") ?? f.GrayScaleEnabled;
            f.GrayScaleEnabled_InactiveOnly = v.Bool("GrayScaleEnabled_InactiveOnly") ?? f.GrayScaleEnabled_InactiveOnly;
            f.TitleFontFamily = v.String("TitleFontFamily") ?? f.TitleFontFamily;
            f.ItemFontFamily = v.String("ItemFontFamily") ?? f.ItemFontFamily;
            f.TitleFontSize = v.Double("TitleFontSize") ?? f.TitleFontSize;
            f.ShowHiddenFiles = v.Bool("ShowHiddenFiles") ?? f.ShowHiddenFiles;
            f.LastAccessedToFirstRow = v.Bool("LastAccesedToFirstRow") ?? f.LastAccessedToFirstRow;
            f.EnableCustomItemsOrder = v.Bool("EnableCustomItemsOrder") ?? f.EnableCustomItemsOrder;
            f.ShowFileExtension = v.Bool("ShowFileExtension") ?? f.ShowFileExtension;
            f.ShowFileExtensionIcon = v.Bool("ShowFileExtensionIcon") ?? f.ShowFileExtensionIcon;
            f.ShowHiddenFilesIcon = v.Bool("ShowHiddenFilesIcon") ?? f.ShowHiddenFilesIcon;
            f.ShowDisplayName = v.Bool("ShowDisplayName") ?? f.ShowDisplayName;
            f.ShowInGrid = v.Bool("ShowInGrid") ?? f.ShowInGrid;
            f.AutoExpandOnCursor = v.Bool("AutoExpandonCursor") ?? f.AutoExpandOnCursor;
            f.ShowShortcutArrow = v.Bool("ShowShortcutArrow") ?? f.ShowShortcutArrow;
            f.FolderOpenInsideFrame = v.Bool("FolderOpenInsideFrame") ?? f.FolderOpenInsideFrame;
            f.HideTitleBarIconsWhenInactive = v.Bool("HideTitleBarIconsWhenInactive") ?? f.HideTitleBarIconsWhenInactive;
            f.SnapWidthToIconWidth = v.Bool("SnapWidthToIconWidth") ?? f.SnapWidthToIconWidth;
            f.SnapWidthToIconWidth_PlusScrollbarWidth = v.Bool("SnapWidthToIconWidth_PlusScrollbarWidth") ?? f.SnapWidthToIconWidth_PlusScrollbarWidth;
            f.CheckFolderSize = v.Bool("CheckFolderSize") ?? f.CheckFolderSize;
            f.TitleBarColor = v.String("TitleBarColor") ?? f.TitleBarColor;
            f.TitleTextColor = v.String("TitleTextColor") ?? f.TitleTextColor;
            f.ActiveTitleTextColor = v.String("ActiveTitleTextColor") ?? f.ActiveTitleTextColor;
            f.TitleTextAlignment = v.String("TitleTextAlignment") ?? f.TitleTextAlignment;
            f.BorderColor = v.String("BorderColor") ?? f.BorderColor;
            f.BorderEnabled = v.Bool("BorderEnabled") ?? f.BorderEnabled;
            f.ActiveBorderEnabled = v.Bool("ActiveBorderEnabled") ?? f.ActiveBorderEnabled;
            f.ActiveBackgroundEnabled = v.Bool("ActiveBackgroundEnabled") ?? f.ActiveBackgroundEnabled;
            f.ActiveTitleTextEnabled = v.Bool("ActiveTitleTextEnabled") ?? f.ActiveTitleTextEnabled;
            f.FileFilterRegex = v.String("FileFilterRegex") ?? f.FileFilterRegex;
            f.FileFilterHideRegex = v.String("FileFilterHideRegex") ?? f.FileFilterHideRegex;
            f.ListViewBackgroundColor = v.String("ListViewBackgroundColor") ?? f.ListViewBackgroundColor;
            f.ActiveBackgroundColor = v.String("ActiveBackgroundColor") ?? f.ActiveBackgroundColor;
            f.ActiveBorderColor = v.String("ActiveBorderColor") ?? f.ActiveBorderColor;
            f.ListViewFontColor = v.String("ListViewFontColor") ?? f.ListViewFontColor;
            f.ListViewFontShadowColor = v.String("ListViewFontShadowColor") ?? f.ListViewFontShadowColor;
            f.Opacity = v.Int("Opacity") ?? f.Opacity;
            f.SortBy = v.Int("SortBy") ?? f.SortBy;
            f.FolderOrder = v.Int("FolderOrder") ?? f.FolderOrder;
            f.ShowOnVirtualDesktops = v.IntArray("ShowOnVirtualDesktops");
            f.LastAccessedFiles = v.StringArray("LastAccessedFiles")
                .Select(p => Rebase(p, oldShortcutRoot, newShortcutRoot) ?? p)
                .ToList();
            f.CustomOrderFiles = v.StringArray("CustomOrderFiles")
                .Select(ParseCustomOrderEntry)
                .OfType<CustomOrderEntry>()
                .ToList();
            config.Frames.Add(f);
        }
        return new ImportResult(config, moves);
    }

    /// <summary>Returns the path moved from oldRoot to newRoot, or null when it is not under oldRoot.</summary>
    private static string? Rebase(string path, string oldRoot, string newRoot)
    {
        string prefix = oldRoot.TrimEnd('\\') + "\\";
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        return newRoot.TrimEnd('\\') + "\\" + path.Substring(prefix.Length);
    }

    // DeskFrame stored each entry as "fileId,index".
    private static CustomOrderEntry? ParseCustomOrderEntry(string s)
    {
        int comma = s.LastIndexOf(',');
        if (comma <= 0 || !int.TryParse(s.AsSpan(comma + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)) return null;
        return new CustomOrderEntry { FileId = s.Substring(0, comma), Index = index };
    }

    /// <summary>Typed reads with DeskFrame's parsing rules; a missing or unparsable value returns null.</summary>
    private sealed class Values
    {
        private readonly Dictionary<string, object> _values;
        private readonly CultureInfo _culture;

        public Values(Dictionary<string, object> values, CultureInfo culture)
        {
            _values = new Dictionary<string, object>(values, StringComparer.OrdinalIgnoreCase);
            _culture = culture;
        }

        public string? String(string name) => _values.TryGetValue(name, out var v) ? Convert.ToString(v, _culture) : null;

        public bool? Bool(string name) => bool.TryParse(String(name), out bool b) ? b : null;

        public int? Int(string name) => int.TryParse(String(name), NumberStyles.Integer, _culture, out int i) ? i : null;

        public double? Double(string name) =>
            double.TryParse(String(name), NumberStyles.Float | NumberStyles.AllowThousands, _culture, out double d) ? d : null;

        public string[] StringArray(string name) => _values.TryGetValue(name, out var v) && v is string[] a ? a : Array.Empty<string>();

        public int[]? IntArray(string name)
        {
            string? s = String(name);
            if (s == null) return null;
            var parts = s.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var result = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out result[i])) return null;
            }
            return result;
        }
    }
}
