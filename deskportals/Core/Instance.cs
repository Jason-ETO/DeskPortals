using DeskPortals;
using DeskPortals.Core.Config;
using DeskPortals.Core.Monitors;
using System.ComponentModel;
using System.Diagnostics;
using static DeskPortals.DeskPortalsWindow;
using Forms = System.Windows;

public class Instance : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public Guid Id { get; set; } = Guid.NewGuid();

    // FrameKind.Folder or FrameKind.Meter (Claude usage meter: no folder, see DeskPortalsWindow.SetupMeter).
    public string Kind { get; set; } = FrameKind.Folder;
    public bool IsMeter => Kind == FrameKind.Meter;

    // Monitor the frame belongs to and its offset from that monitor's work area (DIPs of that monitor).
    // Set by MonitorService; plain properties, so the setter does not save. Parked is not stored.
    public MonitorRef? MonitorAssignment { get; set; }
    public double OffsetX { get; set; }
    public double OffsetY { get; set; }
    public bool Parked { get; set; }

    // Monitor, offset and size per display setup (LocationProfiles); switched by MonitorService.
    public Dictionary<string, FrameProfile> Profiles { get; set; } = new();
    public bool isWindowClosing = false;
    public bool IsFolderMissing = false;
    private double _posX;
    private double _posY;
    private double _width;
    private double _height;
    private double _idleOpacity = 1.0;
    private double _animationSpeed = 1.0;
    private double _maxGrayscaleStrength = 1.0;
    private bool _grayScaleEnabled = false;
    private bool _grayScaleEnabled_InactiveOnly = false;
    private string _name;
    private string _folder;
    private string _titleFontFamily = "Segoe UI";
    private string _itemFontFamily = "Segoe UI";
    private bool _lastAccesedToFirstRow = false;
    private bool _customItemsOrderEnabled = true;
    private bool _settingDefault;
    private bool _minimized;
    private bool _showHiddenFiles;
    private bool _showFileExtension;
    private bool _showFileExtensionIcon;
    private bool _showHiddenFilesIcon;
    private bool _showDisplayName = true;
    private bool _isLocked;
    private bool _checkFolderSize = false;
    private bool _showInGrid = true;
    private bool _showAsList;
    private bool _autoExpandonCursor = false;
    private bool _showShortcutArrow = true;
    private bool _folderOpenInsideFrame = true;
    private string _titleBarColor = "#0C000000";
    private string _titleTextColor = "#FFFFFF";
    private string _borderColor = "#FFFFFF";
    private bool _borderEnabled = false;
    private bool _activeBorderEnabled = false;
    private bool _activeBackgroundEnabled = false;
    private bool _activeTitleTextEnabled = false;
    private Forms.HorizontalAlignment _titleTextAlignment = Forms.HorizontalAlignment.Center;
    private string? _titleText;
    private string _fileFilterRegex = "";
    private string _fileFilterHideRegex = "";
    private string _listViewBackgroundColor = "#0C000000";
    private string _activeBackgroundColor = "#0C000000";
    private string _activeBorderColor = "#FFFFFF";
    private string _activeTitleTextColor = "#FFFFFF";
    private string _listViewFontColor = "#FFFFFF";
    private string _listViewFontShadowColor = "#000000";
    private List<string> _lastAccessedFiles = new List<string>();
    private List<Tuple<string, string>> _customOderFiles = new List<Tuple<string, string>>();
    private int _opacity = 26;
    private int _sortBy = 1;
    private int _folderOrder = 0;
    private int[] _showOnVirtualDesktops;
    private double _titleFontSize = 13;
    private int _iconSize = 32;
    private bool _isShortcutsOnly = false;
    private bool _snapWidthToIconWidth = false;
    private bool _snapWidthToIconWidth_PlusScrollbarWidth = false;
    private bool _hideTitleBarIconsWhenInactive = false;

    public bool HideTitleBarIconsWhenInactive
    {
        get => _hideTitleBarIconsWhenInactive;
        set
        {
            if (_hideTitleBarIconsWhenInactive != value)
            {
                _hideTitleBarIconsWhenInactive = value;
                OnPropertyChanged(nameof(HideTitleBarIconsWhenInactive), value.ToString());
            }
        }
    }
    public bool SnapWidthToIconWidth
    {
        get => _snapWidthToIconWidth;
        set
        {
            if (_snapWidthToIconWidth != value)
            {
                _snapWidthToIconWidth = value;
                OnPropertyChanged(nameof(SnapWidthToIconWidth), value.ToString());
            }
        }
    }
    public bool SnapWidthToIconWidth_PlusScrollbarWidth
    {
        get => _snapWidthToIconWidth_PlusScrollbarWidth;
        set
        {
            if (_snapWidthToIconWidth_PlusScrollbarWidth != value)
            {
                _snapWidthToIconWidth_PlusScrollbarWidth = value;
                OnPropertyChanged(nameof(SnapWidthToIconWidth_PlusScrollbarWidth), value.ToString());
            }
        }
    }
    public bool IsShortcutsOnly
    {
        get => _isShortcutsOnly;
        set
        {
            if (_isShortcutsOnly != value)
            {
                _isShortcutsOnly = value;
                OnPropertyChanged(nameof(IsShortcutsOnly), value.ToString());
            }
        }
    }
    public int IconSize
    {
        get => _iconSize;
        set
        {
            if (_iconSize != value)
            {
                _iconSize = Math.Clamp(value, 16, 256);
                OnPropertyChanged(nameof(IconSize), value.ToString());
            }
        }
    }
    public List<string> LastAccessedFiles
    {
        get => _lastAccessedFiles;
        set
        {
            if (_lastAccessedFiles != value)
            {
                _lastAccessedFiles = value ?? new List<string>();
                OnPropertyChanged(nameof(LastAccessedFiles), value.ToString());
            }
        }
    }
    public List<Tuple<string, string>> CustomOrderFiles
    {
        get => _customOderFiles;
        set
        {
            if (_customOderFiles != value)
            {
                _customOderFiles = value ?? new List<Tuple<string, string>>();
                OnPropertyChanged(nameof(CustomOrderFiles), value?.ToString());
            }
        }
    }
    public double PosX
    {
        get => _posX;
        set
        {
            if (_posX != value)
            {
                _posX = value;
                OnPropertyChanged(nameof(PosX), value.ToString());
            }
        }
    }

    public double PosY
    {
        get => _posY;
        set
        {
            if (_posY != value)
            {
                _posY = value;
                OnPropertyChanged(nameof(PosY), value.ToString());
            }
        }
    }

    public double Width
    {
        get => _width;
        set
        {
            if (_width != value)
            {
                _width = value;
                OnPropertyChanged(nameof(Width), value.ToString());
            }
        }
    }
    public double Height
    {
        get => _height;
        set
        {
            if (_height != value)
            {
                _height = value;
                OnPropertyChanged(nameof(Height), value.ToString());
            }
        }
    }
    public double IdleOpacity
    {
        get => _idleOpacity;
        set
        {
            if (_idleOpacity != value)
            {
                _idleOpacity = value;
                OnPropertyChanged(nameof(IdleOpacity), value.ToString());
            }
        }
    }
    public double AnimationSpeed
    {
        get => _animationSpeed;
        set
        {
            if (_animationSpeed != value)
            {
                _animationSpeed = value;
                OnPropertyChanged(nameof(AnimationSpeed), value.ToString());
            }
        }
    }
    public double MaxGrayScaleStrength
    {
        get => _maxGrayscaleStrength;
        set
        {
            if (_maxGrayscaleStrength != value)
            {
                _maxGrayscaleStrength = value;
                OnPropertyChanged(nameof(MaxGrayScaleStrength), value.ToString());
            }
        }
    }
    public bool GrayScaleEnabled
    {
        get => _grayScaleEnabled;
        set
        {
            if (_grayScaleEnabled != value)
            {
                _grayScaleEnabled = value;
                OnPropertyChanged(nameof(GrayScaleEnabled), value.ToString());
            }
        }
    }
    public bool GrayScaleEnabled_InactiveOnly
    {
        get => _grayScaleEnabled_InactiveOnly;
        set
        {
            if (_grayScaleEnabled_InactiveOnly != value)
            {
                _grayScaleEnabled_InactiveOnly = value;
                OnPropertyChanged(nameof(GrayScaleEnabled_InactiveOnly), value.ToString());
            }
        }
    }
    public string Name
    {
        get => _name;
        set
        {
            if (_name != value)
            {
                _name = value;
                OnPropertyChanged(nameof(Name), value);
            }
        }
    }
    public string Folder
    {
        get => _folder;
        set
        {
            if (_folder != value)
            {
                _folder = value;
                OnPropertyChanged(nameof(Folder), value);
            }
        }
    }
    public string TitleFontFamily
    {
        get => _titleFontFamily;
        set
        {
            if (_titleFontFamily != value)
            {
                _titleFontFamily = value;
                OnPropertyChanged(nameof(TitleFontFamily), value);
            }
        }
    }
    public string ItemFontFamily
    {
        get => _itemFontFamily;
        set
        {
            if (_itemFontFamily != value)
            {
                _itemFontFamily = value;
                OnPropertyChanged(nameof(ItemFontFamily), value);
            }
        }
    }
    public bool Minimized
    {
        get => _minimized;
        set
        {
            if (_minimized != value)
            {
                _minimized = value;
                OnPropertyChanged(nameof(Minimized), value.ToString());
            }
        }
    }
    public bool SettingDefault
    {
        get => _settingDefault;
        set
        {
            if (_settingDefault != value)
            {
                _settingDefault = value;
                OnPropertyChanged(nameof(SettingDefault), value.ToString());
            }
        }
    }

    public bool ShowHiddenFiles
    {
        get => true; // Always on: the hidden-files toggles were removed in the UI review (2026-11-16).
        set
        {
            if (_showHiddenFiles != value)
            {
                _showHiddenFiles = value;
                OnPropertyChanged(nameof(ShowHiddenFiles), value.ToString());
            }
        }
    }
    public bool LastAccesedToFirstRow
    {
        get => false; // Always off: the last accessed row was removed in the UI review (2026-11-16).
        set
        {
            if (_lastAccesedToFirstRow != value)
            {
                _lastAccesedToFirstRow = value;
                OnPropertyChanged(nameof(LastAccesedToFirstRow), value.ToString());
            }
        }
    }
    public bool EnableCustomItemsOrder
    {
        get => _customItemsOrderEnabled;
        set
        {
            if (_customItemsOrderEnabled != value)
            {
                _customItemsOrderEnabled = value;
                OnPropertyChanged(nameof(EnableCustomItemsOrder), value.ToString());
            }
        }
    }
    public bool ShowFileExtension
    {
        get => true; // Always on: the file-extension toggles were removed in the UI review (2026-11-16).
        set
        {
            if (_showFileExtension != value)
            {
                _showFileExtension = value;
                OnPropertyChanged(nameof(ShowFileExtension), value.ToString());
            }
        }
    }

    public bool ShowFileExtensionIcon
    {
        get => _showFileExtensionIcon;
        set
        {
            if (_showFileExtensionIcon != value)
            {
                _showFileExtensionIcon = value;
                OnPropertyChanged(nameof(ShowFileExtensionIcon), value.ToString());
            }
        }
    }

    public bool ShowHiddenFilesIcon
    {
        get => _showHiddenFilesIcon;
        set
        {
            if (_showHiddenFilesIcon != value)
            {
                _showHiddenFilesIcon = value;
                OnPropertyChanged(nameof(ShowHiddenFilesIcon), value.ToString());
            }
        }
    }

    public bool ShowDisplayName
    {
        get => _showDisplayName;
        set
        {
            if (_showDisplayName != value)
            {
                _showDisplayName = value;
                OnPropertyChanged(nameof(ShowDisplayName), value.ToString());
            }
        }
    }

    public bool IsLocked
    {
        get => _isLocked;
        set
        {
            if (_isLocked != value)
            {
                _isLocked = value;
                OnPropertyChanged(nameof(IsLocked), value.ToString());
            }
        }
    }
    public bool ShowInGrid
    {
        get => _showInGrid;
        set
        {
            if (_showInGrid != value)
            {
                _showInGrid = value;
                OnPropertyChanged(nameof(ShowInGrid), value.ToString());
            }
        }
    }
    /// <summary>Explorer's List view; applies while ShowInGrid (the icon views) is on.</summary>
    public bool ShowAsList
    {
        get => _showAsList;
        set
        {
            if (_showAsList != value)
            {
                _showAsList = value;
                OnPropertyChanged(nameof(ShowAsList), value.ToString());
            }
        }
    }
    public bool AutoExpandonCursor
    {
        get => _autoExpandonCursor;
        set
        {
            if (_autoExpandonCursor != value)
            {
                _autoExpandonCursor = value;
                OnPropertyChanged(nameof(AutoExpandonCursor), value.ToString());
            }
        }
    }
    public bool ShowShortcutArrow
    {
        get => _showShortcutArrow;
        set
        {
            if (_showShortcutArrow != value)
            {
                _showShortcutArrow = value;
                OnPropertyChanged(nameof(ShowShortcutArrow), value.ToString());
            }
        }
    }
    public bool FolderOpenInsideFrame
    {
        get => _folderOpenInsideFrame;
        set
        {
            if (_folderOpenInsideFrame != value)
            {
                _folderOpenInsideFrame = value;
                OnPropertyChanged(nameof(FolderOpenInsideFrame), value.ToString());
            }
        }
    }
    public bool CheckFolderSize
    {
        get => _checkFolderSize;
        set
        {
            if (_checkFolderSize != value)
            {
                _checkFolderSize = value;
                OnPropertyChanged(nameof(CheckFolderSize), value.ToString());
            }
        }
    }
    public string TitleBarColor
    {
        get => _titleBarColor;
        set
        {
            if (_titleBarColor != value)
            {
                _titleBarColor = value;
                OnPropertyChanged(nameof(TitleBarColor), value);
            }
        }
    }

    public string TitleTextColor
    {
        get => _titleTextColor;
        set
        {
            if (_titleTextColor != value)
            {
                _titleTextColor = value;
                OnPropertyChanged(nameof(TitleTextColor), value);
            }
        }
    }

    public string BorderColor
    {
        get => _borderColor;
        set
        {
            if (_borderColor != value)
            {
                _borderColor = value;
                OnPropertyChanged(nameof(BorderColor), value);
            }
        }
    }

    public string ActiveBackgroundColor
    {
        get => _activeBackgroundColor;
        set
        {
            if (_activeBackgroundColor != value)
            {
                _activeBackgroundColor = value;
                OnPropertyChanged(nameof(ActiveBackgroundColor), value);
            }
        }
    }
    public string ActiveBorderColor
    {
        get => _activeBorderColor;
        set
        {
            if (_activeBorderColor != value)
            {
                _activeBorderColor = value;
                OnPropertyChanged(nameof(ActiveBorderColor), value);
            }
        }
    }
    public bool BorderEnabled
    {
        get => _borderEnabled;
        set
        {
            if (_borderEnabled != value)
            {
                _borderEnabled = value;
                OnPropertyChanged(nameof(BorderEnabled), value.ToString());
            }
        }
    }
    public bool ActiveBorderEnabled
    {
        get => _activeBorderEnabled;
        set
        {
            if (_activeBorderEnabled != value)
            {
                _activeBorderEnabled = value;
                OnPropertyChanged(nameof(ActiveBorderEnabled), value.ToString());
            }
        }
    }
    public bool ActiveBackgroundEnabled
    {
        get => _activeBackgroundEnabled;
        set
        {
            if (_activeBackgroundEnabled != value)
            {
                _activeBackgroundEnabled = value;
                OnPropertyChanged(nameof(ActiveBackgroundEnabled), value.ToString());
            }
        }
    }

    public bool ActiveTitleTextEnabled
    {
        get => _activeTitleTextEnabled;
        set
        {
            if (_activeTitleTextEnabled != value)
            {
                _activeTitleTextEnabled = value;
                OnPropertyChanged(nameof(ActiveTitleTextEnabled), value.ToString());
            }
        }
    }
    public string ActiveTitleTextColor
    {
        get => _activeTitleTextColor;
        set
        {
            if (_activeTitleTextColor != value)
            {
                _activeTitleTextColor = value;
                OnPropertyChanged(nameof(ActiveTitleTextColor), value);
            }
        }
    }
    public string? TitleText
    {
        get => _titleText;
        set
        {
            if (_titleText != value)
            {
                _titleText = value;
                OnPropertyChanged(nameof(TitleText), value);
            }
        }
    }

    public Forms.HorizontalAlignment TitleTextAlignment
    {
        get => _titleTextAlignment;
        set
        {
            if (_titleTextAlignment != value)
            {
                _titleTextAlignment = value;
                OnPropertyChanged(nameof(TitleTextAlignment), value.ToString());
            }
        }
    }

    public string FileFilterRegex
    {
        get => _fileFilterRegex;
        set
        {
            if (_fileFilterRegex != value)
            {
                _fileFilterRegex = value;
                OnPropertyChanged(nameof(FileFilterRegex), value);
            }
        }
    }
    public string FileFilterHideRegex
    {
        get => _fileFilterHideRegex;
        set
        {
            if (_fileFilterHideRegex != value)
            {
                _fileFilterHideRegex = value;
                OnPropertyChanged(nameof(FileFilterHideRegex), value);
            }
        }
    }

    public string ListViewBackgroundColor
    {
        get => _listViewBackgroundColor;
        set
        {
            if (_listViewBackgroundColor != value)
            {
                _listViewBackgroundColor = value;
                OnPropertyChanged(nameof(ListViewBackgroundColor), value);
            }
        }
    }
    public string ListViewFontColor
    {
        get => _listViewFontColor;
        set
        {
            if (_listViewFontColor != value)
            {
                _listViewFontColor = value;
                OnPropertyChanged(nameof(ListViewFontColor), value);
            }
        }
    }
    public string ListViewFontShadowColor
    {
        get => _listViewFontShadowColor;
        set
        {
            if (_listViewFontShadowColor != value)
            {
                _listViewFontShadowColor = value;
                OnPropertyChanged(nameof(ListViewFontShadowColor), value);
            }
        }
    }
    public int Opacity
    {
        get => _opacity;
        set
        {
            if (_opacity != value)
            {
                _opacity = value;
                OnPropertyChanged(nameof(Opacity), value.ToString());
            }
        }
    }
    public int SortBy
    {
        get => _sortBy;
        set
        {
            if (_sortBy != value)
            {
                _sortBy = value;
                OnPropertyChanged(nameof(SortBy), value.ToString());
            }
        }
    }
    public int FolderOrder
    {
        get => _folderOrder;
        set
        {
            if (_folderOrder != value)
            {
                _folderOrder = value;
                OnPropertyChanged(nameof(FolderOrder), value.ToString());
            }
        }
    }
    public int[] ShowOnVirtualDesktops
    {
        get => _showOnVirtualDesktops;
        set
        {
            if (_showOnVirtualDesktops != value)
            {
                _showOnVirtualDesktops = value;
                OnPropertyChanged(nameof(ShowOnVirtualDesktops), value?.ToString() ?? "");
            }
        }
    }
    public double TitleFontSize
    {
        get => _titleFontSize;
        set
        {
            if (_titleFontSize != value)
            {
                _titleFontSize = value;
                OnPropertyChanged(nameof(TitleFontSize), value.ToString());
            }
        }
    }
    public Instance(Instance instance, bool settingDefault)
    {
        _settingDefault = settingDefault;
        _posX = instance._posX;
        _posY = instance._posY;
        _width = instance.Width;
        _height = instance._height;
        _name = instance._name;
        _minimized = instance._minimized;
        _folder = instance._folder;
        _showHiddenFiles = instance._showHiddenFiles;
        _showFileExtension = instance._showFileExtension;
        _isLocked = instance._isLocked;
        _titleBarColor = instance._titleBarColor;
        _titleTextColor = instance._titleTextColor;
        _borderColor = instance._borderColor;
        _activeBackgroundColor = instance._activeBackgroundColor;
        _activeBorderColor = instance._activeBorderColor;
        _activeTitleTextColor = instance._activeTitleTextColor;
        _borderEnabled = instance._borderEnabled;
        _activeBorderEnabled = instance._activeBorderEnabled;
        _activeBackgroundEnabled = instance._activeBackgroundEnabled;
        _activeTitleTextEnabled = instance._activeTitleTextEnabled;
        _titleTextAlignment = instance._titleTextAlignment;
        _fileFilterRegex = instance._fileFilterRegex;
        _fileFilterHideRegex = instance._fileFilterHideRegex;
        _listViewBackgroundColor = instance._listViewBackgroundColor;
        _listViewFontColor = instance._listViewFontColor;
        _listViewFontShadowColor = instance.ListViewFontShadowColor;
        _opacity = instance._opacity;
        _sortBy = instance._sortBy;
        _titleFontSize = instance._titleFontSize;
        _titleFontFamily = instance._titleFontFamily;
        _itemFontFamily = instance._itemFontFamily;
        _autoExpandonCursor = instance._autoExpandonCursor;
        _checkFolderSize = instance._checkFolderSize;
        _folderOpenInsideFrame = instance._folderOpenInsideFrame;
        _grayScaleEnabled = instance._grayScaleEnabled;
        _grayScaleEnabled_InactiveOnly = instance._grayScaleEnabled_InactiveOnly;
        _lastAccesedToFirstRow = instance._lastAccesedToFirstRow;
    }

    public Instance(string name, bool settingDefault) // default instance
    {
        _settingDefault = settingDefault;
        _width = 175;
        _height = 215;
        double scale = Graphics.FromHwnd(IntPtr.Zero).DpiX / 96f;
        _posX = ((Screen.PrimaryScreen!.Bounds.Width - _width * scale) / 2) / scale;
        _posY = ((Screen.PrimaryScreen!.Bounds.Height - _height * scale) / 2) / scale;
        _name = name;
        _minimized = false;
        _folder = "empty";
        _showHiddenFiles = false;
        _isLocked = false;
        if ((name == "empty" || _settingDefault) && MainWindow._controller != null)
        {
            ApplyDefaults(MainWindow._controller.Config.Defaults);
        }
    }

    private void ApplyDefaults(FrameDefaults d)
    {
        if (d.IdleOpacity != null) _idleOpacity = d.IdleOpacity.Value;
        if (d.AnimationSpeed != null) _animationSpeed = d.AnimationSpeed.Value;
        if (d.MaxGrayScaleStrength != null) _maxGrayscaleStrength = d.MaxGrayScaleStrength.Value;
        if (d.GrayScaleEnabled != null) _grayScaleEnabled = d.GrayScaleEnabled.Value;
        if (d.GrayScaleEnabled_InactiveOnly != null) _grayScaleEnabled_InactiveOnly = d.GrayScaleEnabled_InactiveOnly.Value;
        if (d.TitleFontFamily != null) _titleFontFamily = d.TitleFontFamily;
        if (d.ItemFontFamily != null) _itemFontFamily = d.ItemFontFamily;
        if (d.ShowHiddenFiles != null) _showHiddenFiles = d.ShowHiddenFiles.Value;
        if (d.ShowFileExtension != null) _showFileExtension = d.ShowFileExtension.Value;
        if (d.ShowFileExtensionIcon != null) _showFileExtensionIcon = d.ShowFileExtensionIcon.Value;
        if (d.ShowHiddenFilesIcon != null) _showHiddenFilesIcon = d.ShowHiddenFilesIcon.Value;
        if (d.ShowDisplayName != null) _showDisplayName = d.ShowDisplayName.Value;
        if (d.BorderEnabled != null) _borderEnabled = d.BorderEnabled.Value;
        if (d.ActiveBorderEnabled != null) _activeBorderEnabled = d.ActiveBorderEnabled.Value;
        if (d.ActiveBackgroundEnabled != null) _activeBackgroundEnabled = d.ActiveBackgroundEnabled.Value;
        if (d.ActiveTitleTextEnabled != null) _activeTitleTextEnabled = d.ActiveTitleTextEnabled.Value;
        if (Enum.TryParse(d.TitleTextAlignment, out Forms.HorizontalAlignment alignment)) _titleTextAlignment = alignment;
        if (d.FileFilterRegex != null) _fileFilterRegex = d.FileFilterRegex;
        if (d.FileFilterHideRegex != null) _fileFilterHideRegex = d.FileFilterHideRegex;
        if (d.TitleBarColor != null) _titleBarColor = d.TitleBarColor;
        if (d.TitleTextColor != null) _titleTextColor = d.TitleTextColor;
        if (d.ListViewBackgroundColor != null) _listViewBackgroundColor = d.ListViewBackgroundColor;
        if (d.ActiveBackgroundColor != null) _activeBackgroundColor = d.ActiveBackgroundColor;
        if (d.ActiveTitleTextColor != null) _activeTitleTextColor = d.ActiveTitleTextColor;
        if (d.ActiveBorderColor != null) _activeBorderColor = d.ActiveBorderColor;
        if (d.ListViewFontColor != null) _listViewFontColor = d.ListViewFontColor;
        if (d.ListViewFontShadowColor != null) _listViewFontShadowColor = d.ListViewFontShadowColor;
        if (d.Opacity != null) _opacity = d.Opacity.Value;
        if (d.SortBy != null) _sortBy = d.SortBy.Value;
        if (d.FolderOrder != null) _folderOrder = d.FolderOrder.Value;
        if (d.TitleFontSize != null) _titleFontSize = d.TitleFontSize.Value;
        if (d.IconSize != null) _iconSize = d.IconSize.Value;
    }

    // Stores one changed property of the default-style frame. FrameDefaults property names match Instance property names.
    private void SaveDefault(string propertyName)
    {
        var target = typeof(FrameDefaults).GetProperty(propertyName);
        if (target == null) return;
        object? value = typeof(Instance).GetProperty(propertyName)!.GetValue(this);
        target.SetValue(MainWindow._controller.Config.Defaults, value is Forms.HorizontalAlignment a ? a.ToString() : value);
    }

    public static Instance FromConfig(FrameConfig c)
    {
        var i = new Instance("", false);
        i.Id = c.Id;
        i.Kind = c.Kind;
        i.MonitorAssignment = c.Monitor;
        i.OffsetX = c.OffsetX;
        i.OffsetY = c.OffsetY;
        i.Profiles = c.Profiles ?? new();
        i._name = c.Name;
        i._folder = c.Folder;
        i._titleText = c.TitleText;
        i._posX = c.PosX;
        i._posY = c.PosY;
        i._width = c.Width;
        i._height = c.Height;
        i._isLocked = c.IsLocked;
        i._minimized = c.Minimized;
        i._iconSize = Math.Clamp(c.IconSize, 16, 256);
        i._idleOpacity = c.IdleOpacity;
        i._animationSpeed = c.AnimationSpeed;
        i._maxGrayscaleStrength = c.MaxGrayScaleStrength;
        i._grayScaleEnabled = c.GrayScaleEnabled;
        i._grayScaleEnabled_InactiveOnly = c.GrayScaleEnabled_InactiveOnly;
        i._titleFontFamily = c.TitleFontFamily;
        i._itemFontFamily = c.ItemFontFamily;
        i._titleFontSize = c.TitleFontSize;
        i._showHiddenFiles = c.ShowHiddenFiles;
        i._lastAccesedToFirstRow = c.LastAccessedToFirstRow;
        i._customItemsOrderEnabled = c.EnableCustomItemsOrder;
        i._showFileExtension = c.ShowFileExtension;
        i._showFileExtensionIcon = c.ShowFileExtensionIcon;
        i._showHiddenFilesIcon = c.ShowHiddenFilesIcon;
        i._showDisplayName = c.ShowDisplayName;
        i._showInGrid = c.ShowInGrid;
        i._showAsList = c.ShowAsList;
        i._autoExpandonCursor = c.AutoExpandOnCursor;
        i._showShortcutArrow = c.ShowShortcutArrow;
        i._folderOpenInsideFrame = c.FolderOpenInsideFrame;
        i._hideTitleBarIconsWhenInactive = c.HideTitleBarIconsWhenInactive;
        i._snapWidthToIconWidth = c.SnapWidthToIconWidth;
        i._snapWidthToIconWidth_PlusScrollbarWidth = c.SnapWidthToIconWidth_PlusScrollbarWidth;
        i._checkFolderSize = c.CheckFolderSize;
        i._titleBarColor = c.TitleBarColor;
        i._titleTextColor = c.TitleTextColor;
        i._activeTitleTextColor = c.ActiveTitleTextColor;
        if (Enum.TryParse(c.TitleTextAlignment, out Forms.HorizontalAlignment alignment)) i._titleTextAlignment = alignment;
        i._borderColor = c.BorderColor;
        i._borderEnabled = c.BorderEnabled;
        i._activeBorderEnabled = c.ActiveBorderEnabled;
        i._activeBackgroundEnabled = c.ActiveBackgroundEnabled;
        i._activeTitleTextEnabled = c.ActiveTitleTextEnabled;
        i._fileFilterRegex = c.FileFilterRegex;
        i._fileFilterHideRegex = c.FileFilterHideRegex;
        i._listViewBackgroundColor = c.ListViewBackgroundColor;
        i._activeBackgroundColor = c.ActiveBackgroundColor;
        i._activeBorderColor = c.ActiveBorderColor;
        i._listViewFontColor = c.ListViewFontColor;
        i._listViewFontShadowColor = c.ListViewFontShadowColor;
        i._opacity = c.Opacity;
        i._sortBy = c.SortBy;
        i._folderOrder = c.FolderOrder;
        i._showOnVirtualDesktops = c.ShowOnVirtualDesktops!;
        i._lastAccessedFiles = new List<string>(c.LastAccessedFiles);
        i._customOderFiles = c.CustomOrderFiles.Select(e => Tuple.Create(e.FileId, e.Index.ToString())).ToList();
        return i;
    }

    public FrameConfig ToConfig() => new FrameConfig
    {
        Id = Id,
        Kind = Kind,
        Monitor = MonitorAssignment,
        OffsetX = OffsetX,
        OffsetY = OffsetY,
        Profiles = Profiles,
        Name = _name,
        Folder = _folder,
        TitleText = _titleText,
        PosX = _posX,
        PosY = _posY,
        Width = _width,
        Height = _height,
        IsLocked = _isLocked,
        Minimized = _minimized,
        IconSize = _iconSize,
        IdleOpacity = _idleOpacity,
        AnimationSpeed = _animationSpeed,
        MaxGrayScaleStrength = _maxGrayscaleStrength,
        GrayScaleEnabled = _grayScaleEnabled,
        GrayScaleEnabled_InactiveOnly = _grayScaleEnabled_InactiveOnly,
        TitleFontFamily = _titleFontFamily,
        ItemFontFamily = _itemFontFamily,
        TitleFontSize = _titleFontSize,
        ShowHiddenFiles = _showHiddenFiles,
        LastAccessedToFirstRow = _lastAccesedToFirstRow,
        EnableCustomItemsOrder = _customItemsOrderEnabled,
        ShowFileExtension = _showFileExtension,
        ShowFileExtensionIcon = _showFileExtensionIcon,
        ShowHiddenFilesIcon = _showHiddenFilesIcon,
        ShowDisplayName = _showDisplayName,
        ShowInGrid = _showInGrid,
        ShowAsList = _showAsList,
        AutoExpandOnCursor = _autoExpandonCursor,
        ShowShortcutArrow = _showShortcutArrow,
        FolderOpenInsideFrame = _folderOpenInsideFrame,
        HideTitleBarIconsWhenInactive = _hideTitleBarIconsWhenInactive,
        SnapWidthToIconWidth = _snapWidthToIconWidth,
        SnapWidthToIconWidth_PlusScrollbarWidth = _snapWidthToIconWidth_PlusScrollbarWidth,
        CheckFolderSize = _checkFolderSize,
        TitleBarColor = _titleBarColor,
        TitleTextColor = _titleTextColor,
        ActiveTitleTextColor = _activeTitleTextColor,
        TitleTextAlignment = _titleTextAlignment.ToString(),
        BorderColor = _borderColor,
        BorderEnabled = _borderEnabled,
        ActiveBorderEnabled = _activeBorderEnabled,
        ActiveBackgroundEnabled = _activeBackgroundEnabled,
        ActiveTitleTextEnabled = _activeTitleTextEnabled,
        FileFilterRegex = _fileFilterRegex,
        FileFilterHideRegex = _fileFilterHideRegex,
        ListViewBackgroundColor = _listViewBackgroundColor,
        ActiveBackgroundColor = _activeBackgroundColor,
        ActiveBorderColor = _activeBorderColor,
        ListViewFontColor = _listViewFontColor,
        ListViewFontShadowColor = _listViewFontShadowColor,
        Opacity = _opacity,
        SortBy = _sortBy,
        FolderOrder = _folderOrder,
        ShowOnVirtualDesktops = _showOnVirtualDesktops,
        LastAccessedFiles = new List<string>(_lastAccessedFiles),
        CustomOrderFiles = _customOderFiles
            .Select(t => new CustomOrderEntry { FileId = t.Item1, Index = int.TryParse(t.Item2, out int index) ? index : 0 })
            .ToList(),
    };
    protected void OnPropertyChanged(string propertyName, string value)
    {
        if (isWindowClosing) return;
        string[] notGlobalProperties = {
            "PosX",
            "PosY",
            "Name",
            "Folder",
            "IsLocked",
            "TitleText",
            "ShowOnVirtualDesktops",
            "SettingDefault"
        };

        if (!_settingDefault)
        {
            MainWindow._controller.SaveConfig();
        }
        else if (!notGlobalProperties.Contains(propertyName))
        {
            SaveDefault(propertyName);
            MainWindow._controller.SaveConfig();
        }

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}