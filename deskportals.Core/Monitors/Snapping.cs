namespace DeskPortals.Core.Monitors;

/// <summary>A rectangle by its edges, in physical pixels (Right and Bottom are exclusive, like a Win32 RECT).</summary>
public readonly record struct Edges(int Left, int Top, int Right, int Bottom);

/// <summary>
/// Snapping while a frame is moved or resized by hand: an edge within the snap distance of a target edge moves
/// onto it. Targets are the edges of the work areas and of other frames, taken only from rectangles beside the
/// frame (their ranges on the other axis overlap or are within the snap distance). Each axis snaps to its nearest
/// target on its own.
/// </summary>
public static class Snapping
{
    /// <summary>
    /// The snap targets of a work area: its edges, and its half-width line (given as the right half, whose left edge
    /// lies on it), so a frame can start or end in the middle of the monitor.
    /// </summary>
    public static Edges[] WorkAreaTargets(Edges area) =>
        new[] { area, new Edges(area.Left + (area.Right - area.Left) / 2, area.Top, area.Right, area.Bottom) };

    /// <summary>
    /// Lines up frames placed by code (at startup, after a display change): each edge within the distance of a
    /// target, or of an edge of a frame aligned before it, moves onto it, so edges meet exactly after config edits or
    /// DPI rounding left them a few pixels apart. Frames are aligned in order; edges snap on their own, so a frame
    /// can grow or shrink by up to the distance.
    /// </summary>
    public static List<Edges> Align(IReadOnlyList<Edges> frames, IReadOnlyList<Edges> targets, int distance)
    {
        var lines = new List<Edges>(targets);
        var aligned = new List<Edges>();
        foreach (var frame in frames)
        {
            var a = Resize(frame, true, true, true, true, lines, distance);
            aligned.Add(a);
            lines.Add(a);
        }
        return aligned;
    }

    /// <summary>The frame keeps its size; it moves so its nearest edge on each axis lies on a target.</summary>
    public static Edges Move(Edges frame, IReadOnlyList<Edges> targets, int distance)
    {
        int dx = Nearest(new[] { frame.Left, frame.Right }, VerticalLines(frame, targets, distance), distance);
        int dy = Nearest(new[] { frame.Top, frame.Bottom }, HorizontalLines(frame, targets, distance), distance);
        return new Edges(frame.Left + dx, frame.Top + dy, frame.Right + dx, frame.Bottom + dy);
    }

    /// <summary>Only the dragged edges snap; the other edges stay put.</summary>
    public static Edges Resize(Edges frame, bool left, bool top, bool right, bool bottom, IReadOnlyList<Edges> targets, int distance)
    {
        var xs = VerticalLines(frame, targets, distance);
        var ys = HorizontalLines(frame, targets, distance);
        return new Edges(
            left ? frame.Left + Nearest(new[] { frame.Left }, xs, distance) : frame.Left,
            top ? frame.Top + Nearest(new[] { frame.Top }, ys, distance) : frame.Top,
            right ? frame.Right + Nearest(new[] { frame.Right }, xs, distance) : frame.Right,
            bottom ? frame.Bottom + Nearest(new[] { frame.Bottom }, ys, distance) : frame.Bottom);
    }

    private static List<int> VerticalLines(Edges frame, IReadOnlyList<Edges> targets, int distance) =>
        targets.Where(t => frame.Top <= t.Bottom + distance && frame.Bottom >= t.Top - distance)
               .SelectMany(t => new[] { t.Left, t.Right }).ToList();

    private static List<int> HorizontalLines(Edges frame, IReadOnlyList<Edges> targets, int distance) =>
        targets.Where(t => frame.Left <= t.Right + distance && frame.Right >= t.Left - distance)
               .SelectMany(t => new[] { t.Top, t.Bottom }).ToList();

    /// <summary>The smallest shift that puts one of the edges on a line, or 0 if none is within the distance.</summary>
    private static int Nearest(int[] edges, List<int> lines, int distance)
    {
        int best = 0;
        int bestAbs = distance + 1;
        foreach (int edge in edges)
            foreach (int line in lines)
            {
                int shift = line - edge;
                if (Math.Abs(shift) < bestAbs)
                {
                    best = shift;
                    bestAbs = Math.Abs(shift);
                }
            }
        return best;
    }
}
