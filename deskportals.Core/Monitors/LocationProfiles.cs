namespace DeskPortals.Core.Monitors;

/// <summary>A frame's monitor, offset (DIPs of that monitor) and size for one display setup.</summary>
public sealed class FrameProfile
{
    public MonitorRef? Monitor { get; set; }
    public double OffsetX { get; set; }
    public double OffsetY { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
}

/// <summary>
/// Frame positions per display setup. A setup is the set of connected monitors with each one's resolution and
/// scaling. Profiles can restore offsets and size without changing the assigned monitor.
/// </summary>
public static class LocationProfiles
{
    /// <summary>For example "LEN-4094-0@1128x634@96|LEN-67DD-0@1920x1080@96". Independent of monitor order.</summary>
    public static string SetupKey(IEnumerable<MonitorInfo> monitors) =>
        string.Join("|", monitors.Select(m => $"{m.Id}@{m.Bounds.Width}x{m.Bounds.Height}@{m.Dpi}").OrderBy(s => s, StringComparer.Ordinal));

    /// <summary>
    /// Saves the old setup on change. Restore geometry only when the assigned monitor is absent
    /// from at least one of the two known setups. Otherwise keep the current placement.
    /// </summary>
    public static FrameProfile? Switch(Dictionary<string, FrameProfile> profiles, string? oldSetup, string newSetup, FrameProfile current)
    {
        if (oldSetup == null || oldSetup == newSetup) return null;
        profiles[oldSetup] = current;
        if (current.Monitor == null || !profiles.TryGetValue(newSetup, out var profile)) return null;

        string prefix = current.Monitor.Id + "@";
        bool ContainsMonitor(string setup) =>
            setup.Split('|').Any(entry => entry.StartsWith(prefix, StringComparison.Ordinal));

        if (ContainsMonitor(oldSetup) && ContainsMonitor(newSetup)) return null;
        return new FrameProfile
        {
            Monitor = current.Monitor,
            OffsetX = profile.OffsetX,
            OffsetY = profile.OffsetY,
            Width = profile.Width,
            Height = profile.Height
        };
    }
}
