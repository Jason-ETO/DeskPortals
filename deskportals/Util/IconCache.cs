using Microsoft.Win32;
using Microsoft.WindowsAPICodePack.Shell;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Path = System.IO.Path;

namespace DeskPortals.Util;

/// <summary>
/// Icons for file items (decision 2026-11-23). Memory cache backed by iconcache.bin in the data folder (20 MB,
/// least used dropped, entries of deleted files pruned). Files whose icon comes from their type share one icon.
/// Shell calls run on STA worker threads, so a folder never waits for its icons; a cached icon is fetched again
/// once per session at low priority and replaced if it changed.
/// </summary>
public sealed class IconCache
{
    public static readonly IconCache Shared = new();

    private const int Magic = 0x43495044;   // "DPIC"
    private const int FormatVersion = 1;
    private const long MaxDiskBytes = 20L * 1024 * 1024;
    private const int MaxPrefetchFolders = 50;
    private const int MaxPrefetchItems = 200;
    // Above this size the shell draws folders with a preview of their content, so each folder has its own icon.
    private const int MaxSharedFolderIconSize = 32;
    private const string ThumbnailHandler = @"ShellEx\{e357fccd-a995-4576-b01f-234630154e96}";
    private static readonly string[] OwnIconTypes = { ".lnk", ".url", ".exe", ".ico", ".cur", ".ani", ".scr", ".cpl", ".appref-ms", ".msc", ".website" };

    private sealed class Entry
    {
        public byte[] Png = Array.Empty<byte>();
        public long LastUsed;
        public BitmapSource? Image;
    }

    private sealed record Job(string Key, string Path, int Size, bool Arrow, double Scale, bool Recheck);

    private readonly object _lock = new();
    private readonly Dictionary<string, Entry> _entries = new();
    private readonly Dictionary<string, List<Action<BitmapSource?>>> _waiting = new();
    private readonly Dictionary<string, bool> _waitingRecheck = new();
    private readonly HashSet<string> _started = new();
    private readonly HashSet<string> _rechecked = new();
    private readonly ConcurrentQueue<Job> _high = new();
    private readonly ConcurrentQueue<Job> _low = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly ConcurrentDictionary<string, bool> _ownIconTypes = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Threading.Timer _saveTimer;
    private bool _dirty;
    private string? _path;
    private BitmapSource? _folderPlaceholder;
    private BitmapSource? _filePlaceholder;

    /// <summary>Completes when iconcache.bin is read; folder loads wait for it so the first load uses it.</summary>
    public Task Ready { get; private set; } = Task.CompletedTask;

    private IconCache()
    {
        _saveTimer = new System.Threading.Timer(_ => Save());
        int workers = Math.Clamp(Environment.ProcessorCount / 2, 2, 4);
        for (int i = 0; i < workers; i++)
        {
            var thread = new Thread(Work) { IsBackground = true, Name = "icon loader", Priority = ThreadPriority.BelowNormal };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
    }

    /// <summary>Reads iconcache.bin from the data folder in the background.</summary>
    public void Open(string dataFolder)
    {
        _path = Path.Combine(dataFolder, "iconcache.bin");
        Ready = Task.Run(Load);
    }

    /// <summary>Writes pending changes now (app exit).</summary>
    public void Flush()
    {
        _saveTimer.Change(Timeout.Infinite, Timeout.Infinite);
        Save();
    }

    /// <summary>Cache key: per file (path, modified time, size) when the file has its own icon, otherwise per type.</summary>
    public string KeyFor(FileSystemInfo entry, int size, bool arrow)
    {
        bool own = entry is DirectoryInfo
            ? size > MaxSharedFolderIconSize || File.Exists(Path.Combine(entry.FullName, "desktop.ini"))
            : entry.Extension.Length > 0 && _ownIconTypes.GetOrAdd(entry.Extension, TypeHasOwnIcons);
        if (own)
        {
            long length = entry is FileInfo file ? file.Length : 0;
            return $"f|{size}|{(arrow ? 1 : 0)}|{entry.LastWriteTimeUtc.Ticks}|{length}|{entry.FullName}";
        }
        return entry is DirectoryInfo ? $"t|{size}|<folder>" : $"t|{size}|{entry.Extension.ToLowerInvariant()}";
    }

    public bool TryGet(string key, out BitmapSource? icon)
    {
        Entry? entry;
        lock (_lock)
        {
            if (!_entries.TryGetValue(key, out entry))
            {
                icon = null;
                return false;
            }
            entry.LastUsed = DateTime.UtcNow.Ticks;
            icon = entry.Image;
        }
        if (icon == null)
        {
            icon = Decode(entry.Png);
            entry.Image = icon;
        }
        return icon != null;
    }

    /// <summary>Fetches an icon that is not cached; done (may be null) runs on a worker thread.</summary>
    public void Request(string key, string path, int size, bool arrow, double scale, bool high, Action<BitmapSource?>? done)
    {
        lock (_lock)
        {
            if (!_entries.ContainsKey(key))
            {
                if (_waiting.TryGetValue(key, out var waiters))
                {
                    if (done != null) waiters.Add(done);
                    _waitingRecheck[key] = false;
                    if (!high) return;   // already queued
                }
                else
                {
                    _waiting[key] = done == null ? new() : new() { done };
                    _waitingRecheck[key] = false;
                }
                (high ? _high : _low).Enqueue(new Job(key, path, size, arrow, scale, Recheck: false));
                _signal.Release();
                return;
            }
        }
        if (done != null && TryGet(key, out var icon)) done(icon);
    }

    /// <summary>Fetches a cached icon again at low priority, once per session; changed runs only if it differs.</summary>
    public void Recheck(string key, string path, int size, bool arrow, double scale, Action<BitmapSource?> changed)
    {
        lock (_lock)
        {
            if (!_rechecked.Add(key) || _waiting.ContainsKey(key)) return;
            _waiting[key] = new() { changed };
            _waitingRecheck[key] = true;
        }
        _low.Enqueue(new Job(key, path, size, arrow, scale, Recheck: true));
        _signal.Release();
    }

    /// <summary>Fetches the icons of the direct subfolders' items (capped) at low priority, so opening one is instant.</summary>
    public void Prefetch(string folder, int size, bool arrow, double scale)
    {
        Task.Run(() =>
        {
            try
            {
                foreach (var dir in new DirectoryInfo(folder).EnumerateDirectories().Take(MaxPrefetchFolders))
                {
                    try
                    {
                        foreach (var entry in dir.EnumerateFileSystemInfos().Take(MaxPrefetchItems))
                        {
                            Request(KeyFor(entry, size, arrow), entry.FullName, size, arrow, scale, high: false, done: null);
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Prefetch of {dir.FullName} failed: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Prefetch of {folder} failed: {ex.Message}");
            }
        });
    }

    /// <summary>Generic folder or file icon, shown until the real icon arrives. UI thread.</summary>
    public BitmapSource? Placeholder(bool folder)
        => folder ? _folderPlaceholder ??= StockIcon(3 /* SIID_FOLDER */) : _filePlaceholder ??= StockIcon(0 /* SIID_DOCNOASSOC */);

    private void Work()
    {
        while (true)
        {
            _signal.Wait();
            if (!_high.TryDequeue(out var job) && !_low.TryDequeue(out job)) continue;
            lock (_lock)
            {
                if (!_waiting.ContainsKey(job.Key) || !_started.Add(job.Key)) continue;   // done, or another worker has it
            }
            BitmapSource? icon = null;
            byte[]? png = null;
            try
            {
                icon = LoadIcon(job.Path, job.Size, job.Arrow, job.Scale);
                if (icon != null) png = Encode(icon);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Loading the icon of {job.Path} failed: {ex.Message}");
            }
            List<Action<BitmapSource?>> waiters;
            bool notify = true;
            lock (_lock)
            {
                _waiting.Remove(job.Key, out waiters!);
                bool recheck = _waitingRecheck.Remove(job.Key, out bool r) && r;
                _started.Remove(job.Key);
                if (png != null)
                {
                    if (_entries.TryGetValue(job.Key, out var old) && old.Png.AsSpan().SequenceEqual(png))
                    {
                        notify = !recheck;
                    }
                    else
                    {
                        _entries[job.Key] = new Entry { Png = png, LastUsed = DateTime.UtcNow.Ticks, Image = icon };
                        _dirty = true;
                        _saveTimer.Change(3000, Timeout.Infinite);
                    }
                }
                else if (recheck)
                {
                    notify = false;   // keep the cached icon
                }
            }
            if (!notify) continue;
            foreach (var waiter in waiters)
            {
                try
                {
                    waiter(icon);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                }
            }
        }
    }

    private void Load()
    {
        try
        {
            if (_path == null || !File.Exists(_path)) return;
            var loaded = new List<(string Key, Entry Entry)>();
            bool pruned = false;
            using (var reader = new BinaryReader(File.OpenRead(_path)))
            {
                if (reader.ReadInt32() != Magic || reader.ReadInt32() != FormatVersion) return;
                int count = reader.ReadInt32();
                for (int i = 0; i < count; i++)
                {
                    string key = reader.ReadString();
                    long lastUsed = reader.ReadInt64();
                    byte[] png = reader.ReadBytes(reader.ReadInt32());
                    if (key.StartsWith("f|", StringComparison.Ordinal))
                    {
                        string path = key.Split('|', 6)[5];
                        if (!File.Exists(path) && !Directory.Exists(path))
                        {
                            pruned = true;
                            continue;
                        }
                    }
                    loaded.Add((key, new Entry { Png = png, LastUsed = lastUsed }));
                }
            }
            lock (_lock)
            {
                foreach (var (key, entry) in loaded) _entries.TryAdd(key, entry);
                _dirty |= pruned;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Reading the icon cache failed: {ex.Message}");
        }
    }

    private void Save()
    {
        if (_path == null) return;
        Ready.Wait();
        List<KeyValuePair<string, Entry>> keep;
        lock (_lock)
        {
            if (!_dirty) return;
            _dirty = false;
            var byUse = _entries.OrderByDescending(e => e.Value.LastUsed).ToList();
            long total = 0;
            int count = 0;
            foreach (var e in byUse)
            {
                total += e.Value.Png.Length + e.Key.Length * 2 + 16;
                if (total > MaxDiskBytes) break;
                count++;
            }
            foreach (var e in byUse.Skip(count)) _entries.Remove(e.Key);
            keep = byUse.Take(count).ToList();
        }
        try
        {
            string temp = _path + ".tmp";
            using (var writer = new BinaryWriter(File.Create(temp)))
            {
                writer.Write(Magic);
                writer.Write(FormatVersion);
                writer.Write(keep.Count);
                foreach (var (key, entry) in keep)
                {
                    writer.Write(key);
                    writer.Write(entry.LastUsed);
                    writer.Write(entry.Png.Length);
                    writer.Write(entry.Png);
                }
            }
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Writing the icon cache failed: {ex.Message}");
        }
    }

    /// <summary>True when files of this type can have different icons (thumbnails, icon handlers, own icons).</summary>
    private static bool TypeHasOwnIcons(string ext)
    {
        if (OwnIconTypes.Contains(ext, StringComparer.OrdinalIgnoreCase)) return true;
        try
        {
            using RegistryKey? key = Registry.ClassesRoot.OpenSubKey(ext);
            if (key == null) return false;
            if (key.GetValue("PerceivedType") is string perceived
                && (perceived.Equals("image", StringComparison.OrdinalIgnoreCase) || perceived.Equals("video", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
            if (HasKey(key, ThumbnailHandler) || HasKey(key, @"ShellEx\IconHandler")
                || HasKey(Registry.ClassesRoot, $@"SystemFileAssociations\{ext}\{ThumbnailHandler}"))
            {
                return true;
            }
            string? userChoice;
            using (RegistryKey? choice = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\{ext}\UserChoice"))
            {
                userChoice = choice?.GetValue("ProgId") as string;
            }
            foreach (string? progId in new[] { key.GetValue("") as string, userChoice })
            {
                if (string.IsNullOrEmpty(progId)) continue;
                using RegistryKey? prog = Registry.ClassesRoot.OpenSubKey(progId);
                if (prog == null) continue;
                if (HasKey(prog, ThumbnailHandler) || HasKey(prog, @"ShellEx\IconHandler")) return true;
                using RegistryKey? defaultIcon = prog.OpenSubKey("DefaultIcon");
                if (defaultIcon?.GetValue("") is string icon && icon.Contains("%1")) return true;
            }
            return false;
        }
        catch
        {
            return true;
        }
    }

    private static bool HasKey(RegistryKey root, string path)
    {
        using RegistryKey? key = root.OpenSubKey(path);
        return key != null;
    }

    private static byte[] Encode(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static BitmapSource? Decode(byte[] png)
    {
        try
        {
            using var stream = new MemoryStream(png);
            var frame = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            frame.Freeze();
            return frame;
        }
        catch
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHSTOCKICONINFO
    {
        public uint cbSize;
        public IntPtr hIcon;
        public int iSysImageIndex;
        public int iIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szPath;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetStockIconInfo(uint siid, uint uFlags, ref SHSTOCKICONINFO psii);

    private static BitmapSource? StockIcon(uint siid)
    {
        var info = new SHSTOCKICONINFO { cbSize = (uint)Marshal.SizeOf<SHSTOCKICONINFO>() };
        if (SHGetStockIconInfo(siid, 0x100 /* SHGSI_ICON */, ref info) != 0 || info.hIcon == IntPtr.Zero) return null;
        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            Interop.DestroyIcon(info.hIcon);
        }
    }

    // --- Shell icons (moved from DeskPortalsWindow; runs on an STA worker thread) ---

    private static BitmapSource? LoadIcon(string path, int iconSize, bool arrow, double scale)
    {
        if (string.IsNullOrWhiteSpace(path) || (!File.Exists(path) && !Directory.Exists(path))) return null;
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".svg") return LoadSvg(path, iconSize);
        BitmapSource? thumbnail = null;
        for (int attempt = 0; attempt < 3 && thumbnail == null; attempt++)
        {
            thumbnail = ShellThumbnail(path, iconSize);
        }
        bool isLink = ext == ".lnk" || ext == ".url";
        return thumbnail != null && isLink && arrow ? AddShortcutArrow(thumbnail, iconSize, scale) : thumbnail;
    }

    private static BitmapSource? ShellThumbnail(string path, int size)
    {
        try
        {
            using ShellObject shellObject = ShellObject.FromParsingName(path);
            ShellThumbnail shellThumbnail = shellObject.Thumbnail;
            shellThumbnail.CurrentSize = new System.Windows.Size(size, size);
            BitmapSource thumbnail = shellThumbnail.BitmapSource;
            thumbnail.Freeze();
            return thumbnail;
        }
        catch
        {
            return null;
        }
    }

    private static BitmapSource AddShortcutArrow(BitmapSource thumbnail, int iconSize, double scaleFactor)
    {
        IntPtr[] overlayIcons = new IntPtr[1];
        int overlayExtracted = Interop.ExtractIconEx(Environment.SystemDirectory + "\\shell32.dll", 29, overlayIcons, null, 1);
        if (overlayExtracted <= 0 || overlayIcons[0] == IntPtr.Zero) return thumbnail;

        BitmapSource overlay = Imaging.CreateBitmapSourceFromHIcon(overlayIcons[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        Interop.DestroyIcon(overlayIcons[0]);

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            double scale = iconSize / Math.Max(thumbnail.PixelWidth, thumbnail.PixelHeight);
            double thumbnailWidth = thumbnail.PixelWidth * scale;
            double thumbnailHeight = thumbnail.PixelHeight * scale;
            double thumbnailX = (iconSize - thumbnailWidth) / 2.0;
            double thumbnailY = (iconSize - thumbnailHeight) / 2.0;
            dc.DrawImage(thumbnail, new Rect(thumbnailX, thumbnailY, thumbnailWidth, thumbnailHeight));

            double overlayScale = iconSize < 32 ? iconSize / 32.0 : 1.0;
            if (scaleFactor != 1.0)
            {
                overlayScale *= 1 / scaleFactor;
            }
            if (overlayScale != 1.0)
            {
                overlay = new TransformedBitmap(overlay, new ScaleTransform(overlayScale, overlayScale));
                overlay.Freeze();
            }
            dc.DrawImage(overlay, new Rect(thumbnailX, thumbnailY + thumbnailHeight - overlay.PixelHeight, overlay.PixelWidth, overlay.PixelHeight));
        }
        var rtb = new RenderTargetBitmap(iconSize, iconSize, thumbnail.DpiX, thumbnail.DpiY, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return rtb;
    }

    private static BitmapSource? LoadSvg(string path, int iconSize)
    {
        try
        {
            var svgDocument = Svg.SvgDocument.Open(path);
            using var bitmap = svgDocument.Draw(iconSize, iconSize);
            using var ms = new MemoryStream();
            bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            ms.Seek(0, SeekOrigin.Begin);
            var bitmapImage = new BitmapImage();
            bitmapImage.BeginInit();
            bitmapImage.StreamSource = ms;
            bitmapImage.DecodePixelWidth = 64;
            bitmapImage.DecodePixelHeight = 64;
            bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
            bitmapImage.EndInit();
            bitmapImage.Freeze();
            return bitmapImage;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to load SVG thumbnail: {ex.Message}");
            return null;
        }
    }
}
