using DeskPortals;
using DeskPortals.Core.Control;
using DeskPortals.Core.Monitors;
using DeskPortals.Util;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

/// <summary>
/// Keeps each frame on its own monitor. A frame stores a monitor fingerprint and an offset from that monitor's
/// work area; while the monitor is missing the frame is shown on the primary monitor (parked) and returns when
/// the monitor comes back. Moving a frame by hand assigns it to the monitor under its centre.
/// </summary>
public class MonitorService
{
    private readonly InstanceController _controller;
    private readonly DispatcherTimer _verifyTimer = new(DispatcherPriority.ContextIdle)
        { Interval = TimeSpan.FromSeconds(1) };
    private long _nextReload;
    private readonly DispatcherTimer _placeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };

    public MonitorService(InstanceController controller)
    {
        _controller = controller;
        _placeTimer.Tick += (_, _) =>
        {
            _placeTimer.Stop();
            PlaceAll();
            if (!_placeTimer.IsEnabled) _verifyTimer.Start();
        };
        _verifyTimer.Tick += (_, _) =>
        {
            _verifyTimer.Stop();
            try { VerifyFrameDpi(); }
            catch (Exception ex) { _controller.Errors.Add($"Checking frame DPI failed: {ex.Message}"); }
        };
    }

    /// <summary>After a display, DPI or work-area change: lets Windows settle for a second, then places all frames.</summary>
    public void SchedulePlaceAll()
    {
        // ReapplyBounds also comes through here, at Background priority before ContextIdle.
        _verifyTimer.Stop();
        _placeTimer.Stop();
        _placeTimer.Start();
    }

    private void VerifyFrameDpi()
    {
        if (_controller.isInitializingInstances || Environment.TickCount64 < _nextReload) return;
        var monitors = GetMonitors();
        if (monitors.Count == 0) return;
        var primary = monitors.FirstOrDefault(m => m.Primary) ?? monitors[0];
        bool reload = false;
        foreach (var window in _controller._subWindows)
        {
            var frame = window.Instance;
            if (frame.MonitorAssignment == null || GetRect(window) is not RectState rect) continue;
            var target = MonitorMatcher.Find(frame.MonitorAssignment, monitors) ?? primary;
            uint dpi = Interop.GetDpiForWindow(new WindowInteropHelper(window).Handle);
            double wpf = System.Windows.Media.VisualTreeHelper.GetDpi(window).PixelsPerInchX;
            var check = FrameDpi.Check(frame.Width, frame.Height, frame.Minimized, target, rect, dpi, wpf);
            if (!check.Mismatch) continue;
            _controller.Errors.Add($"Reloading frames for {frame.Name}: actual {rect.Width}x{rect.Height} px, " +
                $"window/WPF DPI {dpi}/{wpf:F1}, expected {check.Width}x{check.Height} px at {target.Dpi} DPI.");
            reload = true;
        }
        if (!reload) return;
        _nextReload = Environment.TickCount64 + 30_000;
        _controller.CheckFrameWindowsLive(true);
    }

    /// <summary>Places every frame on its monitor, or parks it on the primary monitor. Frames without a monitor yet are assigned where they are.</summary>
    public void PlaceAll()
    {
        try
        {
            PlaceAllCore();
        }
        catch (Exception ex)
        {
            _controller.Errors.Add($"Placing frames on monitors failed: {ex.Message}");
        }
    }

    private void PlaceAllCore()
    {
        var monitors = GetMonitors();
        if (monitors.Count == 0) return;
        var primary = monitors.FirstOrDefault(m => m.Primary) ?? monitors[0];
        // Display setup changed (screens, resolution or scaling): save each frame's last position and size for the
        // old setup and restore its saved ones for the new setup. A new setup keeps the current values.
        string setup = LocationProfiles.SetupKey(monitors);
        string? lastSetup = _controller.Config.Settings.LastSetup;
        foreach (var window in _controller._subWindows.ToList())
        {
            var instance = window.Instance;
            var restore = LocationProfiles.Switch(instance.Profiles, lastSetup, setup, new FrameProfile
            {
                Monitor = instance.MonitorAssignment,
                OffsetX = instance.OffsetX,
                OffsetY = instance.OffsetY,
                Width = instance.Width,
                Height = instance.Height,
            });
            if (restore != null)
            {
                instance.MonitorAssignment = restore.Monitor;
                instance.OffsetX = restore.OffsetX;
                instance.OffsetY = restore.OffsetY;
                if (restore.Width > 0 && restore.Height > 0)
                {
                    window.ResizeTo(restore.Width, restore.Height, recordPosition: false);
                    // A frame docked to the bottom may move after a resize (partly deferred): place it again after that.
                    window.Dispatcher.BeginInvoke(() => PlaceAll(), DispatcherPriority.Background);
                }
            }
            if (instance.MonitorAssignment == null)
            {
                Assign(window, monitors);
                continue;
            }
            var target = MonitorMatcher.Find(instance.MonitorAssignment, monitors);
            instance.Parked = target == null;
            Place(window, target ?? primary);
        }
        AlignFrames(monitors);
        if (setup != lastSetup)
        {
            _controller.Config.Settings.LastSetup = setup;
            _controller.SaveConfig();
        }
        _controller.Control?.ScheduleState();
    }

    /// <summary>The frame was moved by hand (or by a CLI move in desktop coordinates): it now belongs to the monitor under its centre.</summary>
    public void AssignFromPosition(DeskPortalsWindow window)
    {
        try
        {
            Assign(window, GetMonitors());
        }
        catch (Exception ex)
        {
            _controller.Errors.Add($"Assigning a frame to a monitor failed: {ex.Message}");
        }
    }

    /// <summary>
    /// The layout window: gives the frame this rectangle (physical pixels) and, as after a move by hand, assigns it
    /// to the monitor it is now on. A minimized frame keeps its expanded height.
    /// </summary>
    public void SetRect(DeskPortalsWindow window, Edges rect)
    {
        // Size and position are DIPs: physical pixels divided by the window's DPI scale (see Place).
        double scale = Interop.GetDpiForWindow(new WindowInteropHelper(window).Handle) / 96.0;
        double height = window.Instance.Minimized ? window.Instance.Height : (rect.Bottom - rect.Top) / scale;
        window.ResizeTo((rect.Right - rect.Left) / scale, height, recordPosition: false);
        window.MoveTo(rect.Left / scale, rect.Top / scale);
        // A frame docked to the bottom moves once more, later, after a resize: put it back and record it then.
        window.Dispatcher.BeginInvoke(() =>
        {
            window.MoveTo(rect.Left / scale, rect.Top / scale);
            AssignFromPosition(window);
        }, DispatcherPriority.Background);
    }

    /// <summary>CLI move with --monitor: the frame belongs to that monitor at the given offset (DIPs of that monitor).</summary>
    public void AssignTo(DeskPortalsWindow window, MonitorInfo monitor, double offsetX, double offsetY)
    {
        var instance = window.Instance;
        instance.MonitorAssignment = MonitorRef.From(monitor);
        instance.OffsetX = offsetX;
        instance.OffsetY = offsetY;
        instance.Parked = false;
        Place(window, monitor);
        _controller.SaveConfig();
    }

    /// <summary>Physical rectangle of the frame window, or null before it has a handle.</summary>
    public static RectState? GetRect(DeskPortalsWindow window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || !Interop.GetWindowRect(hwnd, out Interop.RECT r)) return null;
        return new RectState { X = r.Left, Y = r.Top, Width = r.Right - r.Left, Height = r.Bottom - r.Top };
    }

    private void Assign(DeskPortalsWindow window, List<MonitorInfo> monitors)
    {
        var rect = GetRect(window);
        var monitor = rect == null ? null : Placement.MonitorAt(rect, monitors);
        if (rect == null || monitor == null) return;
        var instance = window.Instance;
        // Same monitor and the stored offset already gives this position: keep it (no rounding drift).
        var (offsetX, offsetY) = instance.MonitorAssignment?.Id == monitor.Id
            ? Placement.ToOffset(rect.X, rect.Y, monitor, instance.OffsetX, instance.OffsetY)
            : Placement.ToOffset(rect.X, rect.Y, monitor);
        instance.MonitorAssignment = MonitorRef.From(monitor);
        instance.OffsetX = offsetX;
        instance.OffsetY = offsetY;
        instance.Parked = false;
        _controller.SaveConfig();
        _controller.Control?.ScheduleState();
    }

    /// <summary>
    /// Lines up the frames after placing them: edges a few pixels from a work-area edge or another frame move onto it (Snapping.Align, same distance as snapping by hand). The stored offset and size are not changed, so
    /// a display change never rewrites the config. Parked, minimized and hidden frames stay put; the first two still count as lines.
    /// </summary>
    private void AlignFrames(List<MonitorInfo> monitors)
    {
        var targets = monitors.Select(m => ToEdges(m.WorkArea)).ToList();
        var movable = new List<(DeskPortalsWindow Window, Edges Rect)>();
        foreach (var window in _controller._subWindows)
        {
            if (!window.IsVisible || GetRect(window) is not RectState rect) continue;
            if (window.Instance.Parked || window.Instance.Minimized) targets.Add(ToEdges(rect));
            else movable.Add((window, ToEdges(rect)));
        }
        var aligned = Snapping.Align(movable.Select(m => m.Rect).ToList(), targets, SnapDistance);
        for (int i = 0; i < movable.Count; i++)
        {
            var (window, before) = movable[i];
            var after = aligned[i];
            if (after == before) continue;
            // Size and position are DIPs: physical pixels divided by the window's DPI scale (see Place).
            double scale = Interop.GetDpiForWindow(new WindowInteropHelper(window).Handle) / 96.0;
            // The aligned rectangle is only shown: the stored size and offset stay as they were. Writing it back
            // turned a 1 px rounding gap at 125% into a stored change (offset 0 to 1, height 260 to 259) that a
            // return to 100% kept.
            var instance = window.Instance;
            double storedWidth = instance.Width, storedHeight = instance.Height;
            window.ResizeTo((after.Right - after.Left) / scale, (after.Bottom - after.Top) / scale, recordPosition: false);
            window.MoveTo(after.Left / scale, after.Top / scale);
            instance.Width = storedWidth;
            instance.Height = storedHeight;
        }
    }

    /// <summary>Snap distance in physical pixels, as for moving or resizing a frame by hand.</summary>
    private const int SnapDistance = 8;

    private static Edges ToEdges(RectState r) => new Edges(r.X, r.Y, r.X + r.Width, r.Y + r.Height);

    // Moves the window to its offset on the monitor, clamped into the work area. The stored offset is not changed.
    private static void Place(DeskPortalsWindow window, MonitorInfo monitor)
    {
        var rect = GetRect(window);
        if (rect == null) return;
        var (x, y) = Placement.ToPhysical(window.Instance.OffsetX, window.Instance.OffsetY, rect.Width, rect.Height, monitor);
        if (x == rect.X && y == rect.Y) return;
        // PosX/PosY are physical pixels divided by the window's DPI scale (see DeskPortalsWindow.SetAsDesktopChild).
        double scale = Interop.GetDpiForWindow(new WindowInteropHelper(window).Handle) / 96.0;
        window.MoveTo(x / scale, y / scale);
    }

    /// <summary>Connected monitors: primary first, then left to right. state.json and the CLI --monitor index use this order.</summary>
    public static List<MonitorInfo> GetMonitors()
    {
        var targets = QueryTargets();
        var monitors = new List<MonitorInfo>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMonitor, IntPtr hdc, ref Interop.RECT rect, IntPtr data) =>
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (!GetMonitorInfo(hMonitor, ref info)) return true;
            targets.TryGetValue(info.szDevice, out Target? t);
            monitors.Add(new MonitorInfo
            {
                Id = MonitorIds.Create(t?.Manufacturer, t?.ProductCode, t?.Connector, t?.DevicePath, info.szDevice),
                Manufacturer = t?.Manufacturer,
                ProductCode = t?.ProductCode,
                Connector = t?.Connector,
                Name = t?.FriendlyName is { Length: > 0 } friendlyName ? friendlyName : info.szDevice,
                GdiName = info.szDevice,
                Primary = (info.dwFlags & MONITORINFOF_PRIMARY) != 0,
                Bounds = ToRect(info.rcMonitor),
                WorkArea = ToRect(info.rcWork),
                Dpi = Interop.GetDpiForMonitor(hMonitor, MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0 ? (int)dpiX : 96,
            });
            return true;
        }, IntPtr.Zero);
        return monitors.OrderByDescending(m => m.Primary).ThenBy(m => m.Bounds.X).ThenBy(m => m.Bounds.Y).ToList();
    }

    private static RectState ToRect(Interop.RECT r) => new RectState { X = r.Left, Y = r.Top, Width = r.Right - r.Left, Height = r.Bottom - r.Top };

    private sealed record Target(string? Manufacturer, int? ProductCode, int Connector, string FriendlyName, string DevicePath);

    // EDID ids per GDI device name (\\.\DISPLAY1), from the active display paths.
    private static Dictionary<string, Target> QueryTargets()
    {
        var result = new Dictionary<string, Target>(StringComparer.OrdinalIgnoreCase);
        if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out uint pathCount, out uint modeCount) != 0) return result;
        var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
        var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
        if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) != 0) return result;
        for (int i = 0; i < pathCount; i++)
        {
            var source = new DISPLAYCONFIG_SOURCE_DEVICE_NAME();
            source.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME;
            source.header.size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SOURCE_DEVICE_NAME>();
            source.header.adapterId = paths[i].sourceInfo.adapterId;
            source.header.id = paths[i].sourceInfo.id;
            if (DisplayConfigGetDeviceInfo(ref source) != 0) continue;

            var target = new DISPLAYCONFIG_TARGET_DEVICE_NAME();
            target.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME;
            target.header.size = (uint)Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>();
            target.header.adapterId = paths[i].targetInfo.adapterId;
            target.header.id = paths[i].targetInfo.id;
            if (DisplayConfigGetDeviceInfo(ref target) != 0) continue;

            bool edidIdsValid = (target.flags & 0x4) != 0;
            result[source.viewGdiDeviceName] = new Target(
                edidIdsValid ? MonitorIds.DecodePnpId(target.edidManufactureId) : null,
                edidIdsValid ? target.edidProductCodeId : null,
                (int)target.connectorInstance,
                target.monitorFriendlyDeviceName,
                target.monitorDevicePath);
        }
        return result;
    }

    private const uint QDC_ONLY_ACTIVE_PATHS = 0x2;
    private const uint DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME = 1;
    private const uint DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME = 2;
    private const uint MONITORINFOF_PRIMARY = 1;
    private const int MDT_EFFECTIVE_DPI = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID { public uint LowPart; public int HighPart; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_SOURCE_INFO { public LUID adapterId; public uint id; public uint modeInfoIdx; public uint statusFlags; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_RATIONAL { public uint Numerator; public uint Denominator; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_TARGET_INFO
    {
        public LUID adapterId;
        public uint id;
        public uint modeInfoIdx;
        public uint outputTechnology;
        public uint rotation;
        public uint scaling;
        public DISPLAYCONFIG_RATIONAL refreshRate;
        public uint scanLineOrdering;
        public int targetAvailable;
        public uint statusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_INFO { public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo; public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo; public uint flags; }

    // Only the header is read; Size keeps the native 64-byte layout of the union.
    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct DISPLAYCONFIG_MODE_INFO { public uint infoType; public uint id; public LUID adapterId; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_DEVICE_INFO_HEADER { public uint type; public uint size; public LUID adapterId; public uint id; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAYCONFIG_SOURCE_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string viewGdiDeviceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAYCONFIG_TARGET_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        public uint flags;
        public uint outputTechnology;
        public ushort edidManufactureId;
        public ushort edidProductCodeId;
        public uint connectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string monitorFriendlyDeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string monitorDevicePath;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public Interop.RECT rcMonitor;
        public Interop.RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref Interop.RECT rect, IntPtr data);

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPathArrayElements, out uint numModeInfoArrayElements);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint flags, ref uint numPathArrayElements, [Out] DISPLAYCONFIG_PATH_INFO[] pathArray,
        ref uint numModeInfoArrayElements, [Out] DISPLAYCONFIG_MODE_INFO[] modeInfoArray, IntPtr currentTopologyId);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_SOURCE_DEVICE_NAME requestPacket);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_TARGET_DEVICE_NAME requestPacket);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);
}
