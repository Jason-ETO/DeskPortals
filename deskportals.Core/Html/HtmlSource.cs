using System.Text.RegularExpressions;

namespace DeskPortals.Core.Html;

/// <summary>What an HTML frame shows: its source (a local file or a URL) as a page address, and its title.</summary>
public static class HtmlSource
{
    private static readonly Regex DrivePath = new(@"^[A-Za-z]:[\\/]");

    /// <summary>
    /// The page address for a source typed by the user: an http(s) or file URL as is, a Windows path
    /// (C:\pages\a.html or \\server\share\a.html) as a file URL, a bare host (example.com/x) as https.
    /// Null for anything else (empty, relative paths, other schemes).
    /// </summary>
    public static string? ToUri(string? source)
    {
        string s = (source ?? "").Trim().Trim('"').Trim();
        if (s.Length == 0) return null;
        if (DrivePath.IsMatch(s))
        {
            return Uri.TryCreate("file:///" + s.Replace('\\', '/'), UriKind.Absolute, out var file) ? file.AbsoluteUri : null;
        }
        if (s.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return Uri.TryCreate("file://" + s.TrimStart('\\').Replace('\\', '/'), UriKind.Absolute, out var unc) ? unc.AbsoluteUri : null;
        }
        if (s.Contains("://", StringComparison.Ordinal))
        {
            return Uri.TryCreate(s, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "file" ? uri.AbsoluteUri : null;
        }
        // A bare host such as example.com or localhost:8080/page.
        string host = s.Split('/', ':')[0];
        if (!s.Contains(' ') && (host.Contains('.') || host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            && Uri.TryCreate("https://" + s, UriKind.Absolute, out var web) && web.Host.Length > 0)
        {
            return web.AbsoluteUri;
        }
        return null;
    }

    /// <summary>
    /// True for a local .hta file (an HTML Application). HTML frames show it as HTML and give it the HTA bridge
    /// (decision 2026-11-23).
    /// </summary>
    public static bool IsHta(string? uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.IsFile
        && u.LocalPath.EndsWith(".hta", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True for the one web data source that pages in HTML frames may read although it sends no CORS header:
    /// Yahoo Finance's chart data (https://query1.finance.yahoo.com/v8/finance/chart/..., also query2), used for
    /// hourly exchange rates. The app fetches it for the page and adds the header.
    /// </summary>
    public static bool IsAllowedWebData(string? uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
        && u.Host is "query1.finance.yahoo.com" or "query2.finance.yahoo.com"
        && u.AbsolutePath.StartsWith("/v8/finance/chart/", StringComparison.Ordinal);

    /// <summary>A short name for a page address: the file name of a file URL, the host of a web URL.</summary>
    public static string DisplayName(string? uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u)) return uri ?? "";
        if (u.IsFile)
        {
            string name = Uri.UnescapeDataString(u.Segments.LastOrDefault() ?? "").TrimEnd('/');
            return name.Length > 0 ? name : u.LocalPath;
        }
        return u.Host.Length > 0 ? u.Host : u.AbsoluteUri;
    }

    /// <summary>
    /// The frame title (decision 2026-11-23): the custom title if set, else the page's title, else the file name
    /// or host. A page without a title reports its address (without the scheme) as its title; that counts as none.
    /// </summary>
    public static string Title(string? customTitle, string? documentTitle, string? currentUri)
    {
        if (!string.IsNullOrEmpty(customTitle)) return customTitle;
        string t = (documentTitle ?? "").Trim();
        string src = currentUri ?? "";
        bool isAddress = t.Length == 0 || t == src || src.EndsWith("://" + t, StringComparison.OrdinalIgnoreCase)
            || src.EndsWith("/" + t, StringComparison.OrdinalIgnoreCase);
        return isAddress ? DisplayName(currentUri) : t;
    }
}
