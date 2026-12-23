using Microsoft.Win32.SafeHandles;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace DeskPortals;

internal static class BundleCache
{
    // .NET 8 win-x64 self-extract layout. Leave other layouts and host staging dirs alone.
    private static readonly string[] Directories = ["runtimes", @"runtimes\win-x64", @"runtimes\win-x64\native"];
    private static readonly string[] Files = [
        "D3DCompiler_47_cor3.dll", "PenImc_cor3.dll", "PresentationNative_cor3.dll",
        "vcruntime140_cor3.dll", "WebView2Loader.dll", "wpfgfx_cor3.dll",
        @"runtimes\win-x64\native\WebView2Loader.dll"
    ];

    internal static void Trim() => Trim(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"), OtherInstance);

    internal static void Trim(string expectedTemp, Func<bool> busy)
    {
        try
        {
            if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("DOTNET_BUNDLE_EXTRACT_BASE_DIR") != null)
                return;

            var root = Path.Combine(Path.GetTempPath(), ".net", "deskportals");
            if (!Path.TrimEndingDirectorySeparator(Path.GetTempPath()).Equals(expectedTemp, StringComparison.OrdinalIgnoreCase)
                || !Path.IsPathFullyQualified(root) || root.StartsWith(@"\\") ||
                !string.Equals(Path.GetFileName(Environment.ProcessPath), "deskportals.exe", StringComparison.OrdinalIgnoreCase))
                return;

            // Use the host's search path, never timestamps (including on rollback).
            var paths = (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string)?.Split(Path.PathSeparator);
            var current = paths?.Select(Path.TrimEndingDirectorySeparator).Distinct(StringComparer.OrdinalIgnoreCase).SingleOrDefault(p =>
                string.Equals(Path.GetDirectoryName(p), root, StringComparison.OrdinalIgnoreCase));
            if (current == null || !IsBundle(current)) return;

            using var pins = new Handles();
            foreach (var dir in Ancestors(root))
                pins.Pin(dir, true);
            pins.Pin(current, true);
            foreach (var dir in Directories)
                pins.Pin(Path.Combine(current, dir), true);
            foreach (var file in Files)
                pins.Pin(Path.Combine(current, file), false);

            foreach (var candidate in Directory.GetDirectories(root))
            {
                if (!IsBundle(candidate) || candidate.Equals(current, StringComparison.OrdinalIgnoreCase)) continue;
                try { RemoveIdleBundle(candidate, busy); }
                catch (IOException) { } // Locked or changing. Retry on another launch.
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) { Trace.WriteLine($"Skipping bundle cleanup: {ex.Message}"); }
    }

    private static bool IsBundle(string path) =>
        Regex.IsMatch(Path.GetFileName(path), @"\A(?:[A-Za-z0-9_+]{12}|[A-Za-z0-9_+]{31}=)\z");

    private static IEnumerable<string> Ancestors(string path)
    {
        var stack = new Stack<string>();
        for (DirectoryInfo? d = new(path); d != null; d = d.Parent)
            stack.Push(d.FullName);
        return stack;
    }

    private static void RemoveIdleBundle(string path, Func<bool> busy)
    {
        using var handles = new Handles();
        var dirs = new List<SafeFileHandle>();
        foreach (var dir in Directories.Prepend(""))
        {
            var full = Path.Combine(path, dir);
            dirs.Add(handles.Pin(full, true, delete: true));
            foreach (var entry in Directory.EnumerateFileSystemEntries(full))
            {
                var relative = Path.GetRelativePath(path, entry);
                if (!Directories.Contains(relative) && !Files.Contains(relative)) return;
            }
        }

        // Hold ALL exclusive opens before marking anything for deletion. Never recurse
        // through a path after validation. Delete the exact objects we inspected.
        var files = Files.Select(f => handles.Pin(Path.Combine(path, f), false, delete: true)).ToArray();
        Span<byte> magic = stackalloc byte[2];
        foreach (var file in files)
            if (RandomAccess.Read(file, magic, 0) != 2 || !magic.SequenceEqual("MZ"u8)) return;
        if (busy()) return;

        foreach (var handle in files.Concat(dirs.AsEnumerable().Reverse()))
        {
            int remove = 1;
            if (!SetFileInformationByHandle(handle, 4 /* FileDispositionInfo */, ref remove, sizeof(int))) return;
            handle.Dispose();
        }
    }

    private static bool OtherInstance()
    {
        var processes = Process.GetProcessesByName("deskportals");
        try { return processes.Any(p => p.Id != Environment.ProcessId); }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    private sealed class Handles : IDisposable
    {
        private readonly Stack<SafeFileHandle> opened = new();

        internal SafeFileHandle Pin(string path, bool directory, bool delete = false)
        {
            const uint OpenReparsePoint = 0x00200000, BackupSemantics = 0x02000000, Delete = 0x10000;
            var handle = CreateFileW(path, delete ? Delete | (directory ? 0x80u : 0x80000000u) : 0x80u,
                directory || !delete ? FileShare.ReadWrite : FileShare.None, 0, FileMode.Open,
                OpenReparsePoint | BackupSemantics, 0);
            opened.Push(handle);
            if (handle.IsInvalid || !GetFileInformationByHandleEx(handle, 9 /* FileAttributeTagInfo */, out var info, 8)
                || (info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) !=
                   (directory ? FileAttributes.Directory : 0))
                throw new IOException("Unexpected or busy bundle path");
            return handle;
        }

        public void Dispose()
        {
            while (opened.TryPop(out var handle)) handle.Dispose();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AttributeTag { public FileAttributes Attributes; public uint Tag; }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
        nint security, FileMode mode, uint flags, nint template);

    [DllImport("kernel32.dll")]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int type, out AttributeTag info, int size);

    [DllImport("kernel32.dll")]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int type, ref int info, int size);
}
