using DeskPortals.Core.Control;

namespace DeskPortals.Core.Monitors;

public static class FrameDpi
{
    public static (bool Mismatch, int Width, int Height) Check(
        double width, double height, bool minimized, MonitorInfo target,
        RectState actual, uint windowDpi, double wpfDpi)
    {
        var expected = Placement.SizeToPhysical(width, height, target.Scale,
            target.WorkArea.Width, target.WorkArea.Height);
        // Alignment can move each edge by up to 8 physical pixels.
        bool mismatch = Math.Abs(actual.Width - expected.Width) > 16
            || (!minimized && Math.Abs(actual.Height - expected.Height) > 16)
            || windowDpi != target.Dpi || Math.Round(wpfDpi) != target.Dpi;
        return (mismatch, expected.Width, expected.Height);
    }
}
