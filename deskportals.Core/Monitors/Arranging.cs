namespace DeskPortals.Core.Monitors;

public enum Arrangement { Left, Centre, Right, Top, Middle, Bottom, DistributeHorizontally, DistributeVertically, MatchWidth, MatchHeight }

/// <summary>PowerPoint-style alignment of the selected frames, for Settings' layout window. Physical pixels.</summary>
public static class Arranging
{
    /// <summary>
    /// The new rectangles, in the order given. Align: two or more frames line up with each other (their outer edge
    /// or centre), one frame with the page (its work area). Distribute: equal gaps between the outermost frames of
    /// three or more. Match: the size of the first one.
    /// </summary>
    public static List<Edges> Apply(IReadOnlyList<Edges> frames, Edges page, Arrangement how)
    {
        var result = frames.ToList();
        if (result.Count == 0) return result;
        var box = result.Count == 1 ? page : new Edges(frames.Min(f => f.Left), frames.Min(f => f.Top), frames.Max(f => f.Right), frames.Max(f => f.Bottom));
        var first = frames[0];
        if (how is Arrangement.DistributeHorizontally or Arrangement.DistributeVertically)
        {
            if (result.Count < 3) return result;
            bool across = how == Arrangement.DistributeHorizontally;
            int Start(Edges f) => across ? f.Left : f.Top;
            int Size(Edges f) => across ? f.Right - f.Left : f.Bottom - f.Top;
            var order = Enumerable.Range(0, result.Count).OrderBy(i => Start(frames[i])).ToList();
            double gap = (double)((across ? box.Right - box.Left : box.Bottom - box.Top) - frames.Sum(Size)) / (result.Count - 1);
            double at = across ? box.Left : box.Top;
            foreach (int i in order)
            {
                result[i] = across ? MoveTo(frames[i], (int)Math.Round(at), frames[i].Top) : MoveTo(frames[i], frames[i].Left, (int)Math.Round(at));
                at += Size(frames[i]) + gap;
            }
            return result;
        }
        for (int i = 0; i < result.Count; i++)
        {
            var f = result[i];
            int width = f.Right - f.Left, height = f.Bottom - f.Top;
            result[i] = how switch
            {
                Arrangement.Left => MoveTo(f, box.Left, f.Top),
                Arrangement.Centre => MoveTo(f, box.Left + (box.Right - box.Left - width) / 2, f.Top),
                Arrangement.Right => MoveTo(f, box.Right - width, f.Top),
                Arrangement.Top => MoveTo(f, f.Left, box.Top),
                Arrangement.Middle => MoveTo(f, f.Left, box.Top + (box.Bottom - box.Top - height) / 2),
                Arrangement.Bottom => MoveTo(f, f.Left, box.Bottom - height),
                Arrangement.MatchWidth => f with { Right = f.Left + first.Right - first.Left },
                Arrangement.MatchHeight => f with { Bottom = f.Top + first.Bottom - first.Top },
                _ => f,
            };
        }
        return result;
    }

    private static Edges MoveTo(Edges f, int left, int top) => new(left, top, left + f.Right - f.Left, top + f.Bottom - f.Top);
}
