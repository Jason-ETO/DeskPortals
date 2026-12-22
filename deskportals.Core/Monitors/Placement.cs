using DeskPortals.Core.Control;

namespace DeskPortals.Core.Monitors;

/// <summary>
/// Converts between a frame's offset (from its monitor's work area, in that monitor's DIPs) and its
/// position on the desktop (physical pixels).
/// </summary>
public static class Placement
{
    /// <summary>
    /// Top-left in physical pixels for a frame of the given physical size. The result is clamped so the frame
    /// stays inside the work area; the stored offset itself is not changed.
    /// </summary>
    public static (int X, int Y) ToPhysical(double offsetX, double offsetY, int widthPx, int heightPx, MonitorInfo monitor)
    {
        var wa = monitor.WorkArea;
        double x = wa.X + offsetX * monitor.Scale;
        double y = wa.Y + offsetY * monitor.Scale;
        x = Math.Clamp(x, wa.X, Math.Max(wa.X, wa.X + wa.Width - widthPx));
        y = Math.Clamp(y, wa.Y, Math.Max(wa.Y, wa.Y + wa.Height - heightPx));
        return ((int)Math.Round(x), (int)Math.Round(y));
    }

    /// <summary>
    /// A frame's size in physical pixels: its size in DIPs times the window's DPI scale, shown at most as large as
    /// the work area. The stored size itself is not changed.
    /// </summary>
    public static (int Width, int Height) SizeToPhysical(double width, double height, double scale, int workAreaWidth, int workAreaHeight) =>
        ((int)Math.Round(Math.Min(width * scale, workAreaWidth)), (int)Math.Round(Math.Min(height * scale, workAreaHeight)));

    /// <summary>Offset of a physical top-left from the monitor's work area, in the monitor's DIPs.</summary>
    public static (double X, double Y) ToOffset(int physicalX, int physicalY, MonitorInfo monitor) =>
        ((physicalX - monitor.WorkArea.X) / monitor.Scale, (physicalY - monitor.WorkArea.Y) / monitor.Scale);

    /// <summary>
    /// A DIP value for a physical pixel value. When the stored DIP value already maps to that pixel (rounded), the
    /// stored value is returned unchanged: converting back would add rounding error (260 DIPs is 325 px at 125%,
    /// but 261 DIPs is 326 px, which is 260.8 DIPs back), and repeated scale changes would add up.
    /// </summary>
    public static double KeepOrConvert(double stored, int physical, double scale) =>
        Math.Round(stored * scale) == physical ? stored : physical / scale;

    /// <summary>
    /// Offset of a physical top-left from the monitor's work area. A stored offset on the same monitor that already
    /// maps to this position is kept as it is (see <see cref="KeepOrConvert"/>).
    /// </summary>
    public static (double X, double Y) ToOffset(int physicalX, int physicalY, MonitorInfo monitor, double storedX, double storedY) =>
        (KeepOrConvert(storedX, physicalX - monitor.WorkArea.X, monitor.Scale), KeepOrConvert(storedY, physicalY - monitor.WorkArea.Y, monitor.Scale));

    /// <summary>The monitor under the centre of a physical rectangle, or the nearest monitor when the centre is on none.</summary>
    public static MonitorInfo? MonitorAt(RectState frame, IReadOnlyList<MonitorInfo> monitors)
    {
        if (monitors.Count == 0) return null;
        double cx = frame.X + frame.Width / 2.0;
        double cy = frame.Y + frame.Height / 2.0;
        return monitors.MinBy(m => DistanceSquared(cx, cy, m.Bounds));
    }

    /// <summary>True when the centre of a physical rectangle is on one of the monitors.</summary>
    public static bool CentreOnAnyMonitor(RectState frame, IReadOnlyList<MonitorInfo> monitors)
    {
        double cx = frame.X + frame.Width / 2.0;
        double cy = frame.Y + frame.Height / 2.0;
        return monitors.Any(m => DistanceSquared(cx, cy, m.Bounds) == 0);
    }

    // Zero when the point is inside the rectangle.
    private static double DistanceSquared(double x, double y, RectState r)
    {
        double dx = Math.Max(Math.Max(r.X - x, 0), x - (r.X + r.Width));
        double dy = Math.Max(Math.Max(r.Y - y, 0), y - (r.Y + r.Height));
        return dx * dx + dy * dy;
    }
}
