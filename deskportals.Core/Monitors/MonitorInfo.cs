using DeskPortals.Core.Control;

namespace DeskPortals.Core.Monitors;

/// <summary>One connected monitor. Bounds and work area are in physical pixels.</summary>
public sealed class MonitorInfo
{
    /// <summary>Stable fingerprint, see MonitorIds.Create.</summary>
    public string Id { get; set; } = "";

    /// <summary>EDID PnP manufacturer id such as "GSM"; null when Windows has no EDID ids for the monitor.</summary>
    public string? Manufacturer { get; set; }

    public int? ProductCode { get; set; }
    public int? Connector { get; set; }
    public string Name { get; set; } = "";

    /// <summary>GDI device name, e.g. \\.\DISPLAY1. Can change after a reboot or driver update.</summary>
    public string GdiName { get; set; } = "";

    public bool Primary { get; set; }
    public RectState Bounds { get; set; } = new();
    public RectState WorkArea { get; set; } = new();
    public int Dpi { get; set; } = 96;

    public double Scale => Dpi / 96.0;
}

/// <summary>The monitor a frame belongs to, as stored in config.json.</summary>
public sealed class MonitorRef
{
    public string Id { get; set; } = "";
    public string? Manufacturer { get; set; }
    public int? ProductCode { get; set; }
    public int? Connector { get; set; }

    /// <summary>Monitor bounds when the frame was assigned; used only to break ties.</summary>
    public RectState Bounds { get; set; } = new();

    public static MonitorRef From(MonitorInfo m) => new()
    {
        Id = m.Id,
        Manufacturer = m.Manufacturer,
        ProductCode = m.ProductCode,
        Connector = m.Connector,
        Bounds = new RectState { X = m.Bounds.X, Y = m.Bounds.Y, Width = m.Bounds.Width, Height = m.Bounds.Height },
    };
}

public static class MonitorIds
{
    /// <summary>
    /// Decodes an EDID manufacturer id as returned by DisplayConfigGetDeviceInfo (EDID bytes 8-9 read as a
    /// little-endian ushort) into its three-letter PnP id, e.g. 0x6D1E -> "GSM".
    /// </summary>
    public static string DecodePnpId(ushort edidManufactureId)
    {
        int v = ((edidManufactureId & 0xFF) << 8) | (edidManufactureId >> 8);
        char Letter(int shift) => (char)('A' - 1 + ((v >> shift) & 0x1F));
        return new string(new[] { Letter(10), Letter(5), Letter(0) });
    }

    /// <summary>
    /// "MFR-PROD-connector" (e.g. "GSM-5B09-0") when EDID ids are known; otherwise "path:" + device path,
    /// or "gdi:" + GDI name as a last resort.
    /// </summary>
    public static string Create(string? manufacturer, int? productCode, int? connector, string? devicePath, string gdiName)
    {
        if (manufacturer != null && productCode != null)
        {
            return $"{manufacturer}-{productCode.Value:X4}-{connector ?? 0}";
        }
        if (!string.IsNullOrEmpty(devicePath)) return "path:" + devicePath;
        return "gdi:" + gdiName;
    }
}
