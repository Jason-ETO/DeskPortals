using System.Globalization;
using System.Text;

namespace DeskPortals.Core.Control;

/// <summary>Plain-text rendering of a StateSnapshot for the CLI.</summary>
public static class StateFormatter
{
    public static string ToText(StateSnapshot s)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"DeskPortals {s.App.Version}, pid {s.App.ProcessId}, {(s.App.Running ? "running" : "not running")}, " +
                      $"write commands {(s.App.WriteCommandsEnabled ? "on" : "off")}, updated {s.UpdatedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}");

        sb.AppendLine();
        sb.AppendLine($"Frames ({s.Frames.Count}), position and size in DIPs:");
        var rows = new List<string[]> { new[] { "ID", "KIND", "NAME", "X", "Y", "WIDTH", "HEIGHT", "MONITOR", "FLAGS" } };
        foreach (var f in s.Frames)
        {
            var flags = new List<string>();
            if (f.Locked) flags.Add("locked");
            if (f.Minimized) flags.Add("minimized");
            if (f.FolderMissing) flags.Add("folder missing");
            if (f.Parked) flags.Add($"parked (belongs to {f.AssignedMonitor})");
            rows.Add(new[] { f.Id.ToString(), f.Kind, f.Name, N(f.X), N(f.Y), N(f.Width), N(f.Height), f.Monitor, string.Join(",", flags) });
        }
        AppendTable(sb, rows);

        sb.AppendLine();
        sb.AppendLine($"Monitors ({s.Monitors.Count}), in pixels:");
        rows = new List<string[]> { new[] { "#", "ID", "NAME", "DEVICE", "PRIMARY", "BOUNDS", "WORK AREA", "DPI" } };
        for (int i = 0; i < s.Monitors.Count; i++)
        {
            var m = s.Monitors[i];
            rows.Add(new[] { (i + 1).ToString(CultureInfo.InvariantCulture), m.Id, m.Name, m.DeviceName, m.Primary ? "yes" : "",
                R(m.Bounds), R(m.WorkArea), m.Dpi.ToString(CultureInfo.InvariantCulture) });
        }
        AppendTable(sb, rows);

        sb.AppendLine();
        if (s.Errors.Count == 0)
        {
            sb.AppendLine("Errors: none");
        }
        else
        {
            sb.AppendLine($"Errors ({s.Errors.Count}, oldest first):");
            foreach (var e in s.Errors)
            {
                sb.AppendLine($"  {e.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}  {e.Message}");
            }
        }
        return sb.ToString();
    }

    private static string N(double v) => Math.Round(v).ToString(CultureInfo.InvariantCulture);

    private static string R(RectState r) =>
        string.Create(CultureInfo.InvariantCulture, $"{r.X},{r.Y} {r.Width}x{r.Height}");

    private static void AppendTable(StringBuilder sb, List<string[]> rows)
    {
        int columns = rows[0].Length;
        var widths = Enumerable.Range(0, columns).Select(c => rows.Max(r => r[c].Length)).ToArray();
        foreach (var row in rows)
        {
            sb.Append("  ");
            sb.AppendLine(string.Join("  ", row.Select((cell, c) => c == columns - 1 ? cell : cell.PadRight(widths[c]))).TrimEnd());
        }
    }
}
