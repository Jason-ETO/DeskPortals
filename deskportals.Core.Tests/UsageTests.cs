using DeskPortals.Core.Config;
using DeskPortals.Core.Usage;
using Xunit;

namespace DeskPortals.Core.Tests;

public class ClaudeUsageTests
{
    // 2026-11-17 10:00:00 UTC (a Tuesday).
    private const long Now = 1794909600;
    private static readonly DateTimeOffset NowTime = DateTimeOffset.FromUnixTimeSeconds(Now);
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    [Fact]
    public void Parse_FileWrittenByTheStatusLineScript()
    {
        var u = ClaudeUsage.Parse("""
            { "fiveHour": { "usedPercentage": 42.4, "resetsAt": 1795435200 },
              "sevenDay": { "usedPercentage": 18, "resetsAt": 1795860000 },
              "updatedAt": 1795427880 }
            """);
        Assert.Equal(42.4, u.FiveHour!.UsedPercentage);
        Assert.Equal(1795435200, u.FiveHour.ResetsAt);
        Assert.Equal(18, u.SevenDay!.UsedPercentage);
        Assert.Equal(1795427880, u.UpdatedAt);
    }

    [Fact]
    public void Parse_MissingWindowIsNull()
    {
        var u = ClaudeUsage.Parse("""{ "fiveHour": null, "sevenDay": { "usedPercentage": 5.0 }, "updatedAt": 1 }""");
        Assert.Null(u.FiveHour);
        Assert.Null(u.SevenDay!.ResetsAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("null")]
    public void Parse_Invalid_Throws(string json) => Assert.Throws<InvalidDataException>(() => ClaudeUsage.Parse(json));

    [Fact]
    public void Serialize_RoundTrips()
    {
        var u = new ClaudeUsage { FiveHour = new UsageWindow { UsedPercentage = 7, ResetsAt = 100 }, UpdatedAt = 50 };
        var back = ClaudeUsage.Parse(ClaudeUsage.Serialize(u));
        Assert.Equal(7, back.FiveHour!.UsedPercentage);
        Assert.Null(back.SevenDay);
        Assert.Equal(50, back.UpdatedAt);
    }

    [Theory]
    [InlineData(42.4, "42%", 0.424)]
    [InlineData(42.5, "43%", 0.425)]
    [InlineData(0, "0%", 0)]
    [InlineData(120, "120%", 1)]
    [InlineData(-3, "-3%", 0)]
    public void PercentAndFill(double used, string text, double fill)
    {
        var w = new UsageWindow { UsedPercentage = used };
        Assert.Equal(text, UsageText.Percent(w));
        Assert.Equal(fill, UsageText.Fill(w), 6);
    }

    [Fact]
    public void Expired_OnlyOnceTheResetTimeHasPassed()
    {
        Assert.False(UsageText.IsExpired(new UsageWindow { ResetsAt = Now + 1 }, NowTime));
        Assert.True(UsageText.IsExpired(new UsageWindow { ResetsAt = Now }, NowTime));
        Assert.False(UsageText.IsExpired(new UsageWindow { ResetsAt = null }, NowTime));
    }

    [Fact]
    public void Reset_Text()
    {
        Assert.Equal("resets 12:00", UsageText.Reset(new UsageWindow { ResetsAt = Now + 7200 }, NowTime, Utc));
        Assert.Equal("reset 09:00", UsageText.Reset(new UsageWindow { ResetsAt = Now - 3600 }, NowTime, Utc));
        Assert.Equal("", UsageText.Reset(new UsageWindow(), NowTime, Utc));
    }

    [Theory]
    [InlineData(0, "10:00")]
    [InlineData(13 * 3600 + 59 * 60, "23:59")]
    [InlineData(14 * 3600, "Wed 00:00")]
    [InlineData(-11 * 3600, "Mon 23:00")]
    [InlineData(6 * 86400, "Mon 10:00")]
    [InlineData(7 * 86400, "2026-11-24 10:00")]
    public void Time_SameDayWeekOrDate(long offset, string expected) => Assert.Equal(expected, UsageText.Time(Now + offset, NowTime, Utc));

    [Fact]
    public void Time_UsesTheGivenZone()
    {
        var plus11 = TimeZoneInfo.CreateCustomTimeZone("plus11", TimeSpan.FromHours(11), "plus11", "plus11");
        // 10:00 UTC is 21:00 the same day at +11; 14:00 UTC is 01:00 the next day.
        Assert.Equal("21:00", UsageText.Time(Now, NowTime, plus11));
        Assert.Equal("Wed 01:00", UsageText.Time(Now + 4 * 3600, NowTime, plus11));
        Assert.Equal("as of 21:00", UsageText.AsOf(Now, NowTime, plus11));
    }

    [Fact]
    public void FrameKind_DefaultsToFolder_ForOldConfigs()
    {
        var config = ConfigStore.Deserialize("""{ "schemaVersion": 1, "frames": [ { "name": "Docs" }, { "name": "Usage meter", "kind": "meter" } ] }""");
        Assert.Equal(FrameKind.Folder, config.Frames[0].Kind);
        Assert.Equal(FrameKind.Meter, config.Frames[1].Kind);
        Assert.Contains("\"kind\": \"meter\"", ConfigStore.Serialize(config));
    }
}
