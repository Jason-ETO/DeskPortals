namespace DeskPortals.Core.Monitors;

public static class MonitorResolver
{
    /// <summary>
    /// Finds the monitor a CLI --monitor argument refers to: "primary", a 1-based index in the order of
    /// state.json's monitor list, or a monitor id (case-insensitive).
    /// </summary>
    public static (MonitorInfo? Monitor, string? Error) Resolve(IReadOnlyList<MonitorInfo> monitors, string query)
    {
        if (string.Equals(query, "primary", StringComparison.OrdinalIgnoreCase))
        {
            var primary = monitors.FirstOrDefault(m => m.Primary);
            return primary != null ? (primary, null) : (null, "No primary monitor found.");
        }
        if (int.TryParse(query, out int index))
        {
            return index >= 1 && index <= monitors.Count
                ? (monitors[index - 1], null)
                : (null, $"Monitor index {index} is out of range 1-{monitors.Count}.");
        }
        var byId = monitors.FirstOrDefault(m => string.Equals(m.Id, query, StringComparison.OrdinalIgnoreCase));
        return byId != null
            ? (byId, null)
            : (null, $"No monitor matches \"{query}\". Use primary, 1-{monitors.Count} or an id: " + string.Join(", ", monitors.Select(m => m.Id)));
    }
}
