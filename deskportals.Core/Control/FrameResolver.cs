namespace DeskPortals.Core.Control;

public static class FrameResolver
{
    /// <summary>
    /// Finds the frame a CLI argument refers to: a frame GUID, or a frame name (case-insensitive).
    /// Returns the frame id, or an error message when nothing or more than one frame matches.
    /// </summary>
    public static (Guid? Id, string? Error) Resolve(IReadOnlyList<(Guid Id, string Name)> frames, string query)
    {
        if (Guid.TryParse(query, out Guid id))
        {
            return frames.Any(f => f.Id == id) ? (id, null) : (null, $"No frame has id {id}.");
        }
        var matches = frames.Where(f => string.Equals(f.Name, query, StringComparison.OrdinalIgnoreCase)).ToList();
        return matches.Count switch
        {
            0 => (null, $"No frame is named \"{query}\"."),
            1 => (matches[0].Id, null),
            _ => (null, $"{matches.Count} frames are named \"{query}\". Use an id: " + string.Join(", ", matches.Select(m => m.Id))),
        };
    }
}
