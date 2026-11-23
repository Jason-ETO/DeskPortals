# Checks HTML frames (decision 2026-11-23) on a Windows CI runner, using Windows UI Automation.
# Run after ci/ui-check.ps1. Starts the published app with one HTML frame on a local test page (its own config.json;
# the one left by the earlier checks is put back afterwards) and checks: kind and source in state.json, the page
# title in the title bar, a real click and typing into the page (the frame leaves the desktop layer while in use and
# goes back when another window is activated), a pop-up link opening in the frame, Back, reload when the file
# changes, minimize and restore, and the title-bar menu. Exits 1 if any check fails.
# Needs Windows PowerShell 5.1 (UIAutomationClient).
param([string]$PublishDir = "publish")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type -ReferencedAssemblies System.Drawing @'
using System;
using System.Runtime.InteropServices;
public static class HtmlMouse {
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, uint x, uint y, uint d, UIntPtr e);
    public static void Click(int x, int y, bool right) {
        SetCursorPos(x, y);
        System.Threading.Thread.Sleep(100);
        mouse_event(right ? 0x0008u : 0x0002u, 0, 0, 0, UIntPtr.Zero);
        mouse_event(right ? 0x0010u : 0x0004u, 0, 0, 0, UIntPtr.Zero);
    }
    // Left-drags from (x1, y1) to (x2, y2) in small steps.
    public static void Drag(int x1, int y1, int x2, int y2) {
        SetCursorPos(x1, y1);
        System.Threading.Thread.Sleep(100);
        mouse_event(0x0002u, 0, 0, 0, UIntPtr.Zero);
        System.Threading.Thread.Sleep(100);
        for (int i = 1; i <= 10; i++) {
            SetCursorPos(x1 + (x2 - x1) * i / 10, y1 + (y2 - y1) * i / 10);
            System.Threading.Thread.Sleep(60);
        }
        System.Threading.Thread.Sleep(200);
        mouse_event(0x0004u, 0, 0, 0, UIntPtr.Zero);
        System.Threading.Thread.Sleep(300);
    }
    [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(PT p);
    // The class and process of the window at a screen point.
    public static string ClassAt(int x, int y) {
        IntPtr h = WindowFromPoint(new PT { X = x, Y = y });
        var sb = new System.Text.StringBuilder(256);
        GetClassName(h, sb, 256);
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        return sb + " pid=" + pid;
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int max);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    // The foreground window's class and process, for a failed keyboard check.
    public static string Foreground() {
        IntPtr h = GetForegroundWindow();
        var sb = new System.Text.StringBuilder(256);
        GetClassName(h, sb, 256);
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        return sb + " pid=" + pid;
    }
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    // The class of a window's parent: SHELLDLL_DefView while the frame is on the desktop layer, "" when top-level.
    public static string ParentClass(IntPtr h) {
        IntPtr p = GetParent(h);
        if (p == IntPtr.Zero) return "";
        var sb = new System.Text.StringBuilder(256);
        GetClassName(p, sb, 256);
        return sb.ToString();
    }
}
// Captures a screen area about every 10 ms on a worker thread (Start ... Stop) and finds a flash: a capture that
// matches neither the first nor the last one. Each capture is reduced to a grid of mean brightness values.
public static class FlashMeter {
    const int Cols = 12, Rows = 9;
    static System.Collections.Generic.List<int[]> shots = new System.Collections.Generic.List<int[]>();
    static System.Collections.Generic.List<byte[]> pngs = new System.Collections.Generic.List<byte[]>();
    // The worst capture as a PNG, for the log (set by Stop when there is a flash).
    public static byte[] WorstPng;
    // Per capture: ms since Start, whether the frame is a desktop child (D) or top-level (T), and whether a cover
    // window (a visible layered top-level window of the app) is up.
    static System.Collections.Generic.List<string> marks = new System.Collections.Generic.List<string>();
    static IntPtr frame;
    static uint appPid;
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    public static void Watch(IntPtr frameHandle, int pid) { frame = frameHandle; appPid = (uint)pid; }
    static string Mark(long ms) {
        bool topLevel = (GetWindowLong(frame, -16) & 0x40000000) == 0;   // no WS_CHILD
        bool cover = false;
        EnumWindows((h, l) => {
            uint pid; GetWindowThreadProcessId(h, out pid);
            if (pid == appPid && h != frame && IsWindowVisible(h) && (GetWindowLong(h, -20) & 0x00080000) != 0) { cover = true; return false; }
            return true;
        }, IntPtr.Zero);
        return ms + "ms " + (topLevel ? "T" : "D") + (cover ? "C" : "-");
    }
    static System.Threading.Thread worker;
    static volatile bool stop;
    public static int Flashes;
    public static void Start(int x, int y, int w, int h) {
        shots.Clear();
        pngs.Clear();
        marks.Clear();
        WorstPng = null;
        stop = false;
        worker = new System.Threading.Thread(() => {
            using (var bmp = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var g = System.Drawing.Graphics.FromImage(bmp)) {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (!stop) {
                    if (frame != IntPtr.Zero) marks.Add(Mark(clock.ElapsedMilliseconds)); else marks.Add(clock.ElapsedMilliseconds + "ms");
                    try { g.CopyFromScreen(x, y, 0, 0, new System.Drawing.Size(w, h)); } catch { continue; }
                    shots.Add(Grid(bmp));
                    using (var ms = new System.IO.MemoryStream()) {
                        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                        pngs.Add(ms.ToArray());
                    }
                    System.Threading.Thread.Sleep(5);
                }
            }
        });
        worker.Start();
    }
    static int[] Grid(System.Drawing.Bitmap bmp) {
        var cells = new long[Cols * Rows];
        var counts = new int[Cols * Rows];
        var data = bmp.LockBits(new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height),
            System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try {
            var row = new byte[data.Stride];
            for (int py = 0; py < bmp.Height; py += 3) {
                Marshal.Copy(data.Scan0 + py * data.Stride, row, 0, data.Stride);
                int cy = py * Rows / bmp.Height;
                for (int px = 0; px < bmp.Width; px += 3) {
                    int i = px * 4;
                    int lum = (row[i] + row[i + 1] * 2 + row[i + 2]) / 4;
                    int c = cy * Cols + px * Cols / bmp.Width;
                    cells[c] += lum; counts[c]++;
                }
            }
        } finally { bmp.UnlockBits(data); }
        var result = new int[Cols * Rows];
        for (int c = 0; c < result.Length; c++) result[c] = counts[c] == 0 ? 0 : (int)(cells[c] / counts[c]);
        return result;
    }
    static int Changed(int[] a, int[] b) {
        int n = 0;
        for (int c = 0; c < a.Length; c++) if (Math.Abs(a[c] - b[c]) > 30) n++;
        return n;
    }
    // Stops capturing; returns a report. Flashes: captures that differ from both ends in at least 5 cells.
    public static string Stop() {
        stop = true;
        worker.Join();
        Flashes = 0;
        if (shots.Count < 3) return "only " + shots.Count + " captures";
        var first = shots[0]; var last = shots[shots.Count - 1];
        int worst = -1, worstN = 0;
        for (int i = 1; i < shots.Count - 1; i++) {
            int n = Math.Min(Changed(shots[i], first), Changed(shots[i], last));
            if (n >= 5) Flashes++;
            if (n > worstN) { worstN = n; worst = i; }
        }
        var sb = new System.Text.StringBuilder();
        if (Flashes > 0) {
            sb.Append("timeline (capture: time, D desktop child / T top-level, C cover up, cells off vs first/last):");
            for (int i = 0; i < shots.Count; i++) {
                if (i % 6 == 0) sb.Append("\n    ");
                sb.AppendFormat("{0}: {1} {2}/{3}  ", i, i < marks.Count ? marks[i] : "?", Changed(shots[i], first), Changed(shots[i], last));
            }
            sb.Append("\n  ");
        }
        sb.AppendFormat("{0} captures, {1} flash captures, first vs last {2} cells changed", shots.Count, Flashes, Changed(first, last));
        if (worst >= 0 && Flashes > 0) WorstPng = pngs[worst];
        if (worst >= 0) {
            sb.AppendFormat("; worst capture {0} ({1} cells off). Brightness first / worst / last per row:", worst, worstN);
            for (int r = 0; r < Rows; r++) {
                sb.Append("\n    ");
                for (int c = 0; c < Cols; c++) sb.AppendFormat("{0,3}/{1,3}/{2,3} ", first[r * Cols + c], shots[worst][r * Cols + c], last[r * Cols + c]);
            }
        }
        return sb.ToString();
    }
}
// The frame's title-bar menu is a native Win32 menu; read it with Win32 (as in ci/ui-check.ps1).
public static class HtmlMenu {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr m);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetMenuString(IntPtr m, uint item, System.Text.StringBuilder s, int max, uint flags);
    public static IntPtr Open() {
        IntPtr w = IntPtr.Zero;
        while ((w = FindWindowEx(IntPtr.Zero, w, "#32768", null)) != IntPtr.Zero) {
            if (IsWindowVisible(w)) return SendMessage(w, 0x01E1, IntPtr.Zero, IntPtr.Zero);
        }
        return IntPtr.Zero;
    }
    public static string[] Items(IntPtr m) {
        int n = Math.Max(0, GetMenuItemCount(m));
        var items = new string[n];
        for (int i = 0; i < n; i++) {
            var sb = new System.Text.StringBuilder(256);
            GetMenuString(m, (uint)i, sb, 256, 0x400);
            items[i] = sb.ToString();
        }
        return items;
    }
}
'@

$publish = (Resolve-Path $PublishDir).Path
$exe = Join-Path $publish 'deskportals.exe'
$cli = Join-Path $publish 'deskportals-cli.exe'
$configPath = Join-Path $publish 'config.json'
$backup = "$configPath.html-check"
$pageDir = Join-Path $env:RUNNER_TEMP 'html-check'
$page = Join-Path $pageDir 'index.html'
# A folder frame beside it, to compare resizing with.
$folderDir = Join-Path $env:RUNNER_TEMP 'html-check-folder'
$folderTitle = 'html-check-folder'
$A = [System.Windows.Automation.AutomationElement]
$root = $A::RootElement
$script:failures = @()

function Check([bool]$ok, [string]$what) {
    if ($ok) { Write-Host "PASS $what" } else { Write-Host "FAIL $what"; $script:failures += $what }
}

function Write-Page([string]$title) {
    Set-Content -LiteralPath $page -Encoding UTF8 -Value @"
<!doctype html>
<html><head><meta charset="utf-8"><title>$title</title></head>
<body style="font-family:Segoe UI">
<p><a href="second.html" target="_blank">Second in new window</a></p>
<input id="box" aria-label="box" style="width:200px">
</body></html>
"@
}

# The frame's title text (TextBlock "title" in the app's process).
function Get-Title {
    $cond = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $script:app.Id)),
        (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, 'title')))
    foreach ($el in $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)) {
        if ($el.Current.Name -ne $folderTitle) { return $el }   # the HTML frame, not the folder frame
    }
    return $null
}

# The window around a frame's title element.
function Get-WindowOf($el) {
    $w = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    while ($null -ne $el -and $el.Current.ControlType -ne [System.Windows.Automation.ControlType]::Window) { $el = $w.GetParent($el) }
    if ($null -eq $el) { return [IntPtr]::Zero }
    return [IntPtr]$el.Current.NativeWindowHandle
}

function Wait-Title([string]$text, [int]$seconds = 15) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        $el = Get-Title
        if ($null -ne $el -and $el.Current.Name -eq $text) { return $true }
        Start-Sleep -Milliseconds 300
    } while ((Get-Date) -lt $deadline)
    if ($null -ne $el) { Write-Host "  title is '$($el.Current.Name)'" }
    return $false
}

# An element of the page (other process: msedgewebview2) by name and control type.
function Wait-PageElement([string]$name, $type, [int]$seconds = 15) {
    $cond = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $name)),
        (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $type)))
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        $el = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if ($null -ne $el) { return $el }
        Start-Sleep -Milliseconds 500
    } while ((Get-Date) -lt $deadline)
    return $null
}

function Click-Center($el, [bool]$right = $false) {
    $r = $el.Current.BoundingRectangle
    [HtmlMouse]::Click([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2), $right)
}

# The frame's window handle (the window around the title TextBlock).
function Get-FrameHandle {
    $w = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    $el = Get-Title
    while ($null -ne $el -and $el.Current.ControlType -ne [System.Windows.Automation.ControlType]::Window) { $el = $w.GetParent($el) }
    if ($null -eq $el) { return [IntPtr]::Zero }
    return [IntPtr]$el.Current.NativeWindowHandle
}

# Runs $action while capturing the frame's area; checks that nothing flashes (decision 2026-11-23).
function Measure-Flash([IntPtr]$handle, [string]$what, [scriptblock]$action) {
    $r = New-Object HtmlMouse+RECT
    [void][HtmlMouse]::GetWindowRect($handle, [ref]$r)
    $screen = Get-ScreenPng
    [FlashMeter]::Watch($handle, $script:app.Id)
    [FlashMeter]::Start($r.L, $r.T, $r.R - $r.L, $r.B - $r.T)
    Start-Sleep -Milliseconds 200
    & $action
    Start-Sleep -Milliseconds 1500
    $report = [FlashMeter]::Stop()
    Write-Host "  $what`: $report"
    Check ([FlashMeter]::Flashes -eq 0) "$what`: no flash"
    if ([FlashMeter]::Flashes -gt 0) {
        Write-Png "$what - worst capture" ([FlashMeter]::WorstPng)
        Write-Png "$what - screen before" $screen
    }
}

# A click on empty desktop (top right of the work area, away from the frame) activates the desktop.
function Click-Desktop {
    $wa = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    [HtmlMouse]::Click($wa.Right - 40, $wa.Top + 40, $false)
}

# Writes a PNG to the log as base64 between markers (CI keeps no artifacts); tools can decode it from the log.
function Write-Png([string]$name, [byte[]]$png) {
    if ($null -eq $png) { return }
    $b64 = [Convert]::ToBase64String($png)
    Write-Host "PNG-BEGIN $name"
    for ($i = 0; $i -lt $b64.Length; $i += 2000) { Write-Host ("PNG|" + $b64.Substring($i, [Math]::Min(2000, $b64.Length - $i))) }
    Write-Host "PNG-END $name"
}

# The whole primary screen at half size, as PNG bytes.
function Get-ScreenPng {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $full = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($full)
    $g.CopyFromScreen($b.X, $b.Y, 0, 0, $full.Size)
    $half = New-Object System.Drawing.Bitmap ([int]($b.Width / 2)), ([int]($b.Height / 2))
    $g2 = [System.Drawing.Graphics]::FromImage($half)
    $g2.DrawImage($full, 0, 0, $half.Width, $half.Height)
    $ms = New-Object System.IO.MemoryStream
    $half.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $g2.Dispose(); $full.Dispose(); $half.Dispose()
    return $ms.ToArray()
}

function Get-Frame([string]$kind = 'html') {
    $state = & $cli state --json | Out-String | ConvertFrom-Json
    return @($state.frames | Where-Object { $_.kind -eq $kind })[0]
}

function Get-WindowWidth([IntPtr]$handle) {
    $r = New-Object HtmlMouse+RECT
    [void][HtmlMouse]::GetWindowRect($handle, [ref]$r)
    return $r.R - $r.L
}

New-Item -ItemType Directory -Force $pageDir, $folderDir | Out-Null
Write-Page 'deskportals html check'
Set-Content -LiteralPath (Join-Path $pageDir 'second.html') -Encoding UTF8 -Value '<!doctype html><html><body>Second page</body></html>'

Copy-Item $configPath $backup -Force
$config = [ordered]@{
    schemaVersion = 1
    settings = @{ startOnLogin = $false; allowWriteCommands = $true; theme = 'Dark' }
    defaults = @{}
    frames = @(@{ id = 'aaaaaaaa-0000-0000-0000-000000000001'; kind = 'html'; name = 'index.html'; folder = ''; source = $page
                  posX = 200; posY = 200; width = 420; height = 320 },
               @{ id = 'aaaaaaaa-0000-0000-0000-000000000002'; name = $folderTitle; folder = $folderDir
                  posX = 700; posY = 200; width = 250; height = 250 })
}
$config | ConvertTo-Json -Depth 10 | Set-Content $configPath

$script:app = Start-Process -FilePath $exe -PassThru
try {
    $deadline = (Get-Date).AddSeconds(60)
    do {
        Start-Sleep -Milliseconds 500
        $ready = $false
        try { & $cli state --json *> $null; $ready = $LASTEXITCODE -eq 0 } catch { }
    } while (-not $ready -and (Get-Date) -lt $deadline)
    # Frames stay at desktop level: minimize anything that could cover the test frame.
    (New-Object -ComObject Shell.Application).MinimizeAll()
    Start-Sleep -Seconds 1

    $frame = Get-Frame
    Check ($frame.kind -eq 'html') 'state: frame kind is html'
    Check ($frame.source -eq $page) 'state: frame source is the test page'
    Check (Wait-Title 'deskportals html check') 'title bar: shows the page title'

    # A real click gives the page the keyboard; typed text lands in the input.
    $box = Wait-PageElement 'box' ([System.Windows.Automation.ControlType]::Edit)
    Check ($null -ne $box) 'page: input found'
    if ($null -ne $box) {
        $frameHandle = Get-FrameHandle
        Measure-Flash $frameHandle 'leaving the desktop layer (click in the page)' { Click-Center $box }
        [System.Windows.Forms.SendKeys]::SendWait('abc')
        Start-Sleep -Milliseconds 500
        $value = $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
        Check ($value -eq 'abc') "page: typing into the input after a click (value '$value')"
        if ($value -ne 'abc') {
            $f = $A::FocusedElement.Current
            Write-Host "  focus: '$($f.Name)' $($f.ControlType.ProgrammaticName) class=$($f.ClassName) pid=$($f.ProcessId) (app $($script:app.Id))"
            Write-Host "  foreground: $([HtmlMouse]::Foreground())"
        }
        # Activating another window (here the desktop) puts the frame back onto the desktop layer.
        $parent = [HtmlMouse]::ParentClass($frameHandle)
        # GetParent gives the owner of a top-level window (the app's own window); only SHELLDLL_DefView means the
        # frame is still on the desktop layer.
        Check ($parent -ne 'SHELLDLL_DefView') "typing: the frame is a normal window while in use (parent '$parent')"
        Measure-Flash $frameHandle 'going back to the desktop layer (click on the desktop)' { Click-Desktop }
        $parent = [HtmlMouse]::ParentClass($frameHandle)
        Check ($parent -eq 'SHELLDLL_DefView') "deactivate: the frame is back on the desktop layer (parent '$parent')"

        # A frame in use can still be resized by its edge (it goes back onto the desktop layer first).
        Click-Center $box
        Start-Sleep -Milliseconds 1000
        $before = Get-WindowWidth $frameHandle
        $stateBefore = (Get-Frame).width
        $r = New-Object HtmlMouse+RECT
        [void][HtmlMouse]::GetWindowRect($frameHandle, [ref]$r)
        $y = [int](($r.T + $r.B) / 2)
        [HtmlMouse]::Drag($r.R - 2, $y, $r.R + 58, $y)
        Start-Sleep -Milliseconds 1000
        $after = Get-WindowWidth $frameHandle
        Check ($after -ge $before + 30) "resize: dragging the edge of a frame in use widens it ($before -> $after px)"
        Write-Host "  stored width (state): $stateBefore -> $((Get-Frame).width)"
        # The same drag on a folder frame, for comparison of the stored width.
        $folderEl = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $folderTitle)))
        $folderHandle = if ($null -ne $folderEl) { Get-WindowOf $folderEl } else { [IntPtr]::Zero }
        if ($folderHandle -ne [IntPtr]::Zero) {
            $fr = New-Object HtmlMouse+RECT
            [void][HtmlMouse]::GetWindowRect($folderHandle, [ref]$fr)
            $fStateBefore = (Get-Frame 'folder').width
            $fy = [int](($fr.T + $fr.B) / 2)
            [HtmlMouse]::Drag($fr.R - 2, $fy, $fr.R + 48, $fy)
            Start-Sleep -Milliseconds 1000
            Write-Host "  folder frame: window $($fr.R - $fr.L) -> $(Get-WindowWidth $folderHandle) px, stored width $fStateBefore -> $((Get-Frame 'folder').width)"
        }
        else { Write-Host '  folder frame: not found' }
        if ($after -lt $before + 30) {
            Write-Host "  frame rect before the drag: $($r.L),$($r.T) - $($r.R),$($r.B); under the drag start: $([HtmlMouse]::ClassAt($r.R - 2, $y))"
            Write-Png 'resize - screen after the drag' (Get-ScreenPng)
        }
        Click-Desktop
        Start-Sleep -Milliseconds 500
    }

    # A pop-up link opens in the frame, not in a browser window; Back returns.
    $link = Wait-PageElement 'Second in new window' ([System.Windows.Automation.ControlType]::Hyperlink)
    Check ($null -ne $link) 'page: link found'
    if ($null -ne $link) {
        Click-Center $link
        Check (Wait-Title 'second.html') 'pop-up link: opens in the frame (title falls back to the file name)'
        Check ($null -eq (Get-Process msedge -ErrorAction SilentlyContinue)) 'pop-up link: no browser window'
        $back = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, 'PathToBackButton')))
        Check ($null -ne $back -and -not $back.Current.IsOffscreen) 'Back: shown after navigating'
        if ($null -ne $back) {
            Click-Center $back
            Check (Wait-Title 'deskportals html check') 'Back: returns to the first page'
        }
    }

    # Editing the local file reloads the page.
    Write-Page 'edited title'
    Check (Wait-Title 'edited title') 'file change: page reloads'

    # Minimize suspends the page, restore shows it again; it still reloads afterwards.
    & $cli frame minimize index.html *> $null
    Start-Sleep -Seconds 1
    Check ((Get-Frame).minimized -eq $true) 'cli: frame minimize'
    & $cli frame restore index.html *> $null
    Start-Sleep -Seconds 1
    Check ((Get-Frame).minimized -eq $false) 'cli: frame restore'
    Write-Page 'after restore'
    Check (Wait-Title 'after restore') 'restore: page works again'

    # Title-bar menu: the HTML items, without the folder items.
    $title = Get-Title
    if ($null -ne $title) {
        Click-Center $title $true
        Start-Sleep -Milliseconds 800
        $menu = [HtmlMenu]::Open()
        $items = if ($menu -ne [IntPtr]::Zero) { [HtmlMenu]::Items($menu) } else { @() }
        Write-Host "  menu: $($items -join ' | ')"
        Check ($items -contains 'Change file or URL...') 'menu: Change file or URL...'
        Check ($items -contains 'Refresh') 'menu: Refresh'
        Check ($items -contains 'Remember last page') 'menu: Remember last page'
        Check (-not ($items -contains 'View')) 'menu: no View'
        [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
    }

    $errors = @((& $cli state --json | Out-String | ConvertFrom-Json).errors)
    if ($errors.Count -gt 0) { $errors | ForEach-Object { Write-Host "  error: $($_.message)" } }
    Check ($errors.Count -eq 0) 'state: no errors'
}
finally {
    Get-Process deskportals -ErrorAction SilentlyContinue | Stop-Process -Force
    Move-Item $backup $configPath -Force
}

if ($script:failures.Count -gt 0) {
    Write-Host "$($script:failures.Count) HTML frame check(s) failed"
    exit 1
}
Write-Host 'All HTML frame checks passed'
