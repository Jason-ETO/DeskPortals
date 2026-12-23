# Helper for system-monitor.hta: one long-running, hidden PowerShell that writes CPU usage and the busiest programs
# to a small JSON file every few seconds. It starts no other process (the C# compiler runs once, at its start).
# It ends when DeskPortals quits or the frame is removed, and only one copy runs.
#   powershell -NoProfile -File system-monitor.ps1 -Out <file.json>          (-Once: write one reading and end)
param(
    [string]$Out = (Join-Path (Split-Path $PSScriptRoot) '.local\system-monitor.json'),
    [int]$Seconds = 3,
    [switch]$Once
)
$ErrorActionPreference = 'Stop'
$mutex = New-Object Threading.Mutex($false, 'Local\DeskPortalsSystemMonitor')
try { if (-not $mutex.WaitOne(0)) { return } } catch [Threading.AbandonedMutexException] {}

# One NtQuerySystemInformation call gives every process's name and CPU time without opening
# any process, so it also covers protected ones. The offsets are those of 64-bit Windows.
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

public static class SystemSample
{
    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int kind, IntPtr buffer, int length, out int needed);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    class Program { public string Name; public double Cpu; public int Count; }

    static Dictionary<string, long> last = new Dictionary<string, long>();
    static long lastIdle, lastTotal;
    static Stopwatch clock;
    static IntPtr buffer;
    static int size = 1 << 20;

    // Returns the JSON for the time since the previous call, or null on the first call.
    public static string Next()
    {
        if (IntPtr.Size != 8) throw new NotSupportedException("needs 64-bit PowerShell");
        if (buffer == IntPtr.Zero) buffer = Marshal.AllocHGlobal(size);
        int needed, status;
        while ((status = NtQuerySystemInformation(5, buffer, size, out needed)) == unchecked((int)0xC0000004))
        {
            size = needed + (1 << 16);
            buffer = Marshal.ReAllocHGlobal(buffer, (IntPtr)size);
        }
        if (status != 0) throw new InvalidOperationException("process list failed: " + status.ToString("X"));

        long idle, kernel, user;
        GetSystemTimes(out idle, out kernel, out user);
        long total = kernel + user;
        double elapsed = clock == null ? 0 : clock.Elapsed.TotalSeconds * 1e7 * Environment.ProcessorCount;
        clock = Stopwatch.StartNew();

        var now = new Dictionary<string, long>();
        var programs = new Dictionary<string, Program>(StringComparer.OrdinalIgnoreCase);
        for (int at = 0; ; )
        {
            IntPtr entry = IntPtr.Add(buffer, at);
            long pid = Marshal.ReadInt64(entry, 80);
            if (pid != 0) // 0 is the idle process
            {
                int length = Marshal.ReadInt16(entry, 56);
                string name = length > 0 ? Marshal.PtrToStringUni(Marshal.ReadIntPtr(entry, 64), length / 2) : "System";
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
                string key = pid + ":" + Marshal.ReadInt64(entry, 32); // id and start time, as ids are reused
                long time = Marshal.ReadInt64(entry, 40) + Marshal.ReadInt64(entry, 48);
                now[key] = time;
                Program program;
                if (!programs.TryGetValue(name, out program)) programs[name] = program = new Program { Name = name };
                program.Count++;
                long before;
                if (elapsed > 0 && last.TryGetValue(key, out before)) program.Cpu += 100.0 * (time - before) / elapsed;
            }
            int next = Marshal.ReadInt32(entry);
            if (next == 0) break;
            at += next;
        }

        double cpu = total > lastTotal ? 100.0 * (1 - (double)(idle - lastIdle) / (total - lastTotal)) : 0;
        bool first = lastTotal == 0;
        last = now; lastIdle = idle; lastTotal = total;
        if (first) return null;

        var top = programs.Values.OrderByDescending(p => p.Cpu).Take(12);
        var c = CultureInfo.InvariantCulture;
        var json = new StringBuilder("{\"generatedAt\":");
        json.Append((long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds);
        json.Append(",\"cpu\":").Append(Math.Max(0, Math.Min(100, cpu)).ToString("0.0", c));
        json.Append(",\"programs\":[").Append(string.Join(",", top.Select(p => "{\"name\":\"" + Escape(p.Name) +
            "\",\"cpu\":" + p.Cpu.ToString("0.0", c) + ",\"count\":" + p.Count + "}")));
        return json.Append("]}").ToString();
    }

    static string Escape(string text)
    {
        var result = new StringBuilder();
        foreach (char ch in text)
        {
            if (ch == '"' || ch == '\\') result.Append('\\').Append(ch);
            else if (ch < ' ' || ch > '~') result.Append("\\u").Append(((int)ch).ToString("x4"));
            else result.Append(ch);
        }
        return result.ToString();
    }
}
'@

[Diagnostics.Process]::GetCurrentProcess().PriorityClass = 'BelowNormal'
[IO.Directory]::CreateDirectory((Split-Path -Parent $Out)) | Out-Null
$page = Join-Path $PSScriptRoot 'system-monitor.hta'
$app = Get-Process deskportals -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $app -and -not $Once) { return }
$state = if ($app.Path) { Join-Path (Split-Path $app.Path) 'state.json' }
if (-not $state -or -not (Test-Path -LiteralPath $state)) { $state = Join-Path $env:APPDATA 'deskportals\state.json' }

[void][SystemSample]::Next()
if ($Once) { $Seconds = 1 }
$minimized = $false
$missing = 0
for ($i = 0; ; $i++) {
    # every few readings: is the frame still there, and is it minimized? (state.json is small)
    if (-not $Once -and $i % 5 -eq 0) {
        try {
            $frames = @(([IO.File]::ReadAllText($state) | ConvertFrom-Json).frames | Where-Object { ([string]$_.source).Trim('"') -eq $page })
            if ($frames) { $missing = 0; $minimized = -not ($frames | Where-Object { -not $_.minimized }) }
            elseif (++$missing -ge 4) { return }
        } catch {} # being written: ask again next time
    }
    Start-Sleep -Seconds $Seconds
    if (-not $Once -and $app.HasExited) { return }
    if ($minimized) { continue }
    $text = [SystemSample]::Next()
    try {
        [IO.File]::WriteAllText("$Out.tmp", $text)
        Move-Item -LiteralPath "$Out.tmp" -Destination $Out -Force
    } catch {} # the page is reading it: the next reading replaces it
    if ($Once) { return }
}
