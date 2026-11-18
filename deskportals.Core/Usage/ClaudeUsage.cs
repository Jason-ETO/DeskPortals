using System.Globalization;
using System.Text.Json;

namespace DeskPortals.Core.Usage;

/// <summary>
/// Contents of %APPDATA%\deskportals\claude-usage.json, written by tools\claude-statusline.ps1 from the
/// Claude Code status line input (rate_limits.five_hour and rate_limits.seven_day). Times are Unix seconds.
/// </summary>
public sealed class ClaudeUsage
{
    public const string FileName = "claude-usage.json";

    /// <summary>5-hour limit; null when Claude Code did not report it.</summary>
    public UsageWindow? FiveHour { get; set; }

    /// <summary>Weekly (7-day) limit; null when Claude Code did not report it.</summary>
    public UsageWindow? SevenDay { get; set; }

    /// <summary>When the status line script wrote the file.</summary>
    public long UpdatedAt { get; set; }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static string Serialize(ClaudeUsage usage) => JsonSerializer.Serialize(usage, Options);

    /// <exception cref="InvalidDataException">The JSON is invalid or empty.</exception>
    public static ClaudeUsage Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<ClaudeUsage>(json, Options) ?? throw new InvalidDataException($"{FileName} is empty.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{FileName} is not valid JSON: {ex.Message}", ex);
        }
    }
}

public sealed class UsageWindow
{
    /// <summary>Percent of the limit used, 0-100.</summary>
    public double UsedPercentage { get; set; }

    /// <summary>When the window resets; null if unknown.</summary>
    public long? ResetsAt { get; set; }
}

/// <summary>Texts and states shown by the meter frame. Times are shown in the given time zone, 24-hour clock, English.</summary>
public static class UsageText
{
    private static readonly CultureInfo En = CultureInfo.InvariantCulture;

    /// <summary>Used percent rounded to a whole number, e.g. "42%".</summary>
    public static string Percent(UsageWindow w) => Math.Round(w.UsedPercentage, MidpointRounding.AwayFromZero).ToString(En) + "%";

    /// <summary>Filled part of the bar, 0-1.</summary>
    public static double Fill(UsageWindow w) => Math.Clamp(w.UsedPercentage / 100, 0, 1);

    /// <summary>True when the window's reset time has passed: the shown value is from an old window.</summary>
    public static bool IsExpired(UsageWindow w, DateTimeOffset now) =>
        w.ResetsAt != null && now.ToUnixTimeSeconds() >= w.ResetsAt.Value;

    /// <summary>"resets 14:30", "reset 14:30" once passed, or "" when the reset time is unknown.</summary>
    public static string Reset(UsageWindow w, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (w.ResetsAt == null) return "";
        return (IsExpired(w, now) ? "reset " : "resets ") + Time(w.ResetsAt.Value, now, zone);
    }

    /// <summary>"as of 14:02": when the status line script last wrote the file.</summary>
    public static string AsOf(long updatedAt, DateTimeOffset now, TimeZoneInfo zone) => "as of " + Time(updatedAt, now, zone);

    /// <summary>"14:30" on the same day as now, "Tue 14:30" within 6 days either way, else "2026-11-25 14:30".</summary>
    public static string Time(long unixSeconds, DateTimeOffset now, TimeZoneInfo zone)
    {
        var t = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(unixSeconds), zone);
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;
        double days = Math.Abs((t.Date - today).TotalDays);
        if (days == 0) return t.ToString("HH:mm", En);
        if (days <= 6) return t.ToString("ddd HH:mm", En);
        return t.ToString("yyyy-MM-dd HH:mm", En);
    }
}
