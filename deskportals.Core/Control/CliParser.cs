using System.Globalization;

namespace DeskPortals.Core.Control;

public sealed class ParsedCommand
{
    public ControlRequest? Request { get; init; }
    public bool Json { get; init; }
    public bool Help { get; init; }
    public string? Error { get; init; }
}

/// <summary>Turns deskportals-cli arguments into a ControlRequest.</summary>
public static class CliParser
{
    public const string Usage = """
        Usage: deskportals-cli <command> [--json]

          state                                 Frames, monitors and recent errors
          frame move <frame> <x> <y>            Move a frame (desktop DIPs)
            [--monitor <m>]                     ... or relative to monitor m's work area
                                                (m: primary, index from "state", or id)
          frame resize <frame> <width> <height> Resize a frame (DIPs)
          frame lock|unlock <frame>             Lock or unlock a frame
          frame minimize|restore <frame>        Minimize or restore a frame
          reload                                Reload all frames
          quit                                  Close DeskPortals (removes its tray icon)

        <frame> is a frame id or a frame name. Commands other than "state"
        and "quit" need "Allow control commands" in deskportals Settings.
        --json prints JSON instead of text.
        """;

    public static ParsedCommand Parse(string[] args)
    {
        bool json = args.Contains("--json");
        var a = args.Where(x => x != "--json").ToList();
        string? monitor = null;
        int m = a.IndexOf("--monitor");
        if (m >= 0)
        {
            if (m + 1 >= a.Count) return Fail("--monitor needs a value.");
            monitor = a[m + 1];
            a.RemoveRange(m, 2);
        }
        return Parse(a.ToArray(), json, monitor);
    }

    private static ParsedCommand Parse(string[] a, bool json, string? monitor)
    {
        if (monitor != null && !(a.Length >= 2 && a[0] == "frame" && a[1] == "move"))
        {
            return Fail("--monitor is only valid with frame move.");
        }
        if (a.Length == 0 || a[0] is "help" or "--help" or "-h" or "/?")
        {
            return new ParsedCommand { Help = true };
        }

        switch (a[0])
        {
            case "state" when a.Length == 1:
                return Ok(new ControlRequest { Command = Commands.State }, json);
            case "reload" when a.Length == 1:
                return Ok(new ControlRequest { Command = Commands.Reload }, json);
            case "quit" when a.Length == 1:
                return Ok(new ControlRequest { Command = Commands.Quit }, json);
            case "frame" when a.Length >= 3:
                return ParseFrame(a, json, monitor);
            default:
                return Fail($"Unknown or incomplete command: {string.Join(' ', a)}");
        }
    }

    private static ParsedCommand ParseFrame(string[] a, bool json, string? monitor)
    {
        string verb = a[1];
        string frame = a[2];
        switch (verb)
        {
            case "move" or "resize":
                if (a.Length != 5) return Fail($"frame {verb} needs <frame> and two numbers.");
                if (!TryNumber(a[3], out double first) || !TryNumber(a[4], out double second))
                {
                    return Fail($"frame {verb}: \"{a[3]}\" and \"{a[4]}\" must be numbers.");
                }
                if (verb == "resize" && (first <= 0 || second <= 0)) return Fail("frame resize: width and height must be positive.");
                return Ok(verb == "move"
                    ? new ControlRequest { Command = Commands.Move, Frame = frame, X = first, Y = second, Monitor = monitor }
                    : new ControlRequest { Command = Commands.Resize, Frame = frame, Width = first, Height = second }, json);
            case "lock" or "unlock" or "minimize" or "restore":
                if (a.Length != 3) return Fail($"frame {verb} takes only <frame>.");
                return Ok(new ControlRequest { Command = "frame." + verb, Frame = frame }, json);
            default:
                return Fail($"Unknown frame command: {verb}");
        }
    }

    private static bool TryNumber(string s, out double value) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private static ParsedCommand Ok(ControlRequest request, bool json) => new() { Request = request, Json = json };

    private static ParsedCommand Fail(string error) => new() { Error = error };
}
