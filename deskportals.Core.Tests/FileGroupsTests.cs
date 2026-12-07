using DeskPortals.Core.Files;
using Xunit;

namespace DeskPortals.Core.Tests;

public class FileGroupsTests
{
    [Theory]
    [InlineData("1.txt", "0 - 9")]
    [InlineData("apple", "A - H")]
    [InlineData("Notes", "I - P")]
    [InlineData("zip", "Q - Z")]
    [InlineData("_x", "Other")]
    public void Names(string name, string group) => Assert.Equal(group, FileGroups.ByName(name).Name);

    // 2026-12-17 is a Thursday.
    [Theory]
    [InlineData("2026-12-18", "Today")]
    [InlineData("2026-12-17", "Today")]
    [InlineData("2026-12-16", "Yesterday")]
    [InlineData("2026-12-14", "Earlier this week")]
    [InlineData("2026-12-07", "Last week")]
    [InlineData("2026-12-02", "Earlier this month")]
    [InlineData("2026-11-02", "Last month")]
    [InlineData("2026-03-01", "Earlier this year")]
    [InlineData("2025-12-31", "A long time ago")]
    public void Dates(string date, string group) =>
        Assert.Equal(group, FileGroups.ByDate(DateTime.Parse(date), new DateTime(2026, 12, 17, 12, 0, 0), DayOfWeek.Monday).Name);

    [Theory]
    [InlineData(null, "Unspecified")]
    [InlineData(0L, "Empty (0 KB)")]
    [InlineData(16384L, "Tiny (0 - 16 KB)")]
    [InlineData(16385L, "Small (16 KB - 1 MB)")]
    [InlineData(5_000_000_000L, "Gigantic (over 4 GB)")]
    public void Sizes(long? bytes, string group) => Assert.Equal(group, FileGroups.BySize(bytes).Name);
}
