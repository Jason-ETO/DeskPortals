namespace DeskPortals.Core.Monitors;

public static class MonitorMatcher
{
    /// <summary>
    /// Finds the connected monitor a frame belongs to, or null when it is missing (the frame is then parked).
    /// 1. Same id (maker, product and connector); ties are broken by the stored position, then the stored resolution.
    /// 2. Same maker and product on another connector at the stored desktop position, for example after a cable
    /// moved to another port. The position check keeps a frame of an unplugged monitor from jumping to an
    /// identical monitor elsewhere: it is parked instead.
    /// </summary>
    public static MonitorInfo? Find(MonitorRef stored, IReadOnlyList<MonitorInfo> monitors)
    {
        var sameId = monitors.Where(m => m.Id == stored.Id).ToList();
        if (sameId.Count > 0) return TieBreak(sameId, stored) ?? sameId[0];

        if (stored.Manufacturer == null || stored.ProductCode == null) return null;
        var moved = monitors.Where(m => m.Manufacturer == stored.Manufacturer && m.ProductCode == stored.ProductCode
                                        && m.Bounds.X == stored.Bounds.X && m.Bounds.Y == stored.Bounds.Y).ToList();
        if (moved.Count == 1) return moved[0];
        return moved.Count > 1 ? TieBreak(moved, stored) : null;
    }

    private static MonitorInfo? TieBreak(List<MonitorInfo> candidates, MonitorRef stored)
    {
        if (candidates.Count == 1) return candidates[0];
        var samePosition = candidates.Where(m => m.Bounds.X == stored.Bounds.X && m.Bounds.Y == stored.Bounds.Y).ToList();
        if (samePosition.Count == 1) return samePosition[0];
        var sameSize = candidates.Where(m => m.Bounds.Width == stored.Bounds.Width && m.Bounds.Height == stored.Bounds.Height).ToList();
        return sameSize.Count == 1 ? sameSize[0] : null;
    }
}
