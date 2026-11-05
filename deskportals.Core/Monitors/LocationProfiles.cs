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
/// scaling. When the setup changes, the frame's stored position and size are saved as the old setup's profile,
/// and the new setup's profile is restored. A setup seen for the first time keeps the frame's current values,
/// so the usual placement rules apply (home monitor at its offset, parked or clamped).
/// </summary>
public static class LocationProfiles
{
    /// <summary>For example "LEN-4094-0@1128x634@96|LEN-67DD-0@1920x1080@96". Independent of monitor order.</summary>
    public static string SetupKey(IEnumerable<MonitorInfo> monitors) =>
        string.Join("|", monitors.Select(m => $"{m.Id}@{m.Bounds.Width}x{m.Bounds.Height}@{m.Dpi}").OrderBy(s => s, StringComparer.Ordinal));

    /// <summary>
    /// Saves <paramref name="current"/> as the profile of <paramref name="oldSetup"/> (when known) and returns the
    /// saved profile of <paramref name="newSetup"/>, or null to keep the current values (same or new setup).
    /// </summary>
    public static FrameProfile? Switch(Dictionary<string, FrameProfile> profiles, string? oldSetup, string newSetup, FrameProfile current)
    {
        if (oldSetup == newSetup) return null;
        if (oldSetup != null) profiles[oldSetup] = current;
        return profiles.TryGetValue(newSetup, out var profile) ? profile : null;
    }
}
