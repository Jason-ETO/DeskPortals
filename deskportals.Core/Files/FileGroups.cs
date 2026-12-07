namespace DeskPortals.Core.Files;

/// <summary>Values of FrameConfig.GroupBy.</summary>
public enum GroupKey
{
    None = 0,
    Name = 1,
    DateModified = 2,
    DateCreated = 3,
    Type = 4,
    Size = 5,
}

/// <summary>A group heading; Rank orders the groups when ascending, groups of equal rank go by name.</summary>
public readonly record struct FileGroup(int Rank, string Name);

/// <summary>The groups of Explorer's "Group by".</summary>
public static class FileGroups
{
    public static FileGroup ByName(string name)
    {
        char c = name.Length > 0 ? char.ToUpperInvariant(name[0]) : ' ';
        if (c is >= '0' and <= '9') return new(0, "0 - 9");
        if (c is >= 'A' and <= 'H') return new(1, "A - H");
        if (c is >= 'I' and <= 'P') return new(2, "I - P");
        if (c is >= 'Q' and <= 'Z') return new(3, "Q - Z");
        return new(4, "Other");
    }

    /// <summary>Ascending is oldest first. Dates after today count as today.</summary>
    public static FileGroup ByDate(DateTime date, DateTime now, DayOfWeek firstDayOfWeek)
    {
        DateTime day = date.Date, today = now.Date;
        DateTime week = today.AddDays(-(((int)today.DayOfWeek - (int)firstDayOfWeek + 7) % 7));
        var month = new DateTime(today.Year, today.Month, 1);
        if (day >= today) return new(7, "Today");
        if (day == today.AddDays(-1)) return new(6, "Yesterday");
        if (day >= week) return new(5, "Earlier this week");
        if (day >= week.AddDays(-7)) return new(4, "Last week");
        if (day >= month) return new(3, "Earlier this month");
        if (day >= month.AddMonths(-1)) return new(2, "Last month");
        if (day.Year == today.Year) return new(1, "Earlier this year");
        return new(0, "A long time ago");
    }

    /// <summary>Null is a folder whose size is not known.</summary>
    public static FileGroup BySize(long? bytes)
    {
        const long KB = 1024, MB = 1024 * KB, GB = 1024 * MB;
        return bytes switch
        {
            null => new(0, "Unspecified"),
            0 => new(1, "Empty (0 KB)"),
            <= 16 * KB => new(2, "Tiny (0 - 16 KB)"),
            <= MB => new(3, "Small (16 KB - 1 MB)"),
            <= 128 * MB => new(4, "Medium (1 - 128 MB)"),
            <= GB => new(5, "Large (128 MB - 1 GB)"),
            <= 4 * GB => new(6, "Huge (1 - 4 GB)"),
            _ => new(7, "Gigantic (over 4 GB)"),
        };
    }
}
