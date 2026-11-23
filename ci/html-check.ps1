# Checks HTML frames (decision 2026-11-23) on a Windows CI runner, using Windows UI Automation.
# Run after ci/ui-check.ps1. Starts the published app with one HTML frame on a local test page (its own config.json;
# the one left by the earlier checks is put back afterwards) and checks: kind and source in state.json, the page
# title in the title bar, a real click and typing into the page (the frame leaves the desktop layer while in use and
# goes back when another window is activated), a pop-up link opening in the frame, Back, reload when the file
# changes, minimize and restore, and the title-bar menu. Exits 1 if any check fails.
# Needs Windows PowerShell 5.1 (UIAutomationClient).
param([string]$PublishDir = "publish")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms
Add-Type @'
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
    // The class of a window's parent: SHELLDLL_DefView while the frame is on the desktop layer, "" when top-level.
    public static string ParentClass(IntPtr h) {
        IntPtr p = GetParent(h);
        if (p == IntPtr.Zero) return "";
        var sb = new System.Text.StringBuilder(256);
        GetClassName(p, sb, 256);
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
    $el = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    if ($null -eq $el) { return $null }
    return $el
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

function Get-Frame {
    $state = & $cli state --json | Out-String | ConvertFrom-Json
    return @($state.frames)[0]
}

New-Item -ItemType Directory -Force $pageDir | Out-Null
Write-Page 'deskportals html check'
Set-Content -LiteralPath (Join-Path $pageDir 'second.html') -Encoding UTF8 -Value '<!doctype html><html><body>Second page</body></html>'

Copy-Item $configPath $backup -Force
$config = [ordered]@{
    schemaVersion = 1
    settings = @{ startOnLogin = $false; allowWriteCommands = $true; theme = 'Dark' }
    defaults = @{}
    frames = @(@{ id = 'aaaaaaaa-0000-0000-0000-000000000001'; kind = 'html'; name = 'index.html'; folder = ''; source = $page
                  posX = 200; posY = 200; width = 420; height = 320 })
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
        Click-Center $box
        Start-Sleep -Milliseconds 1000
        [System.Windows.Forms.SendKeys]::SendWait('abc')
        Start-Sleep -Milliseconds 500
        $value = $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
        Check ($value -eq 'abc') "page: typing into the input after a click (value '$value')"
        if ($value -ne 'abc') {
            $f = $A::FocusedElement.Current
            Write-Host "  focus: '$($f.Name)' $($f.ControlType.ProgrammaticName) class=$($f.ClassName) pid=$($f.ProcessId) (app $($script:app.Id))"
            Write-Host "  foreground: $([HtmlMouse]::Foreground())"
        }
        # Activating another window puts the frame back onto the desktop layer.
        $frameHandle = [IntPtr](Get-Title).Current.NativeWindowHandle
        if ($frameHandle -eq [IntPtr]::Zero) {
            $w = [System.Windows.Automation.TreeWalker]::ControlViewWalker
            $el = Get-Title
            while ($null -ne $el -and $el.Current.ControlType -ne [System.Windows.Automation.ControlType]::Window) { $el = $w.GetParent($el) }
            if ($null -ne $el) { $frameHandle = [IntPtr]$el.Current.NativeWindowHandle }
        }
        $parent = [HtmlMouse]::ParentClass($frameHandle)
        # '' or the desktop window itself (#32769): either way not on the desktop layer (SHELLDLL_DefView).
        Check ($parent -in '', '#32769') "typing: the frame is a normal window while in use (parent '$parent')"
        $notepad = Start-Process notepad -PassThru
        Start-Sleep -Seconds 2
        $parent = [HtmlMouse]::ParentClass($frameHandle)
        Check ($parent -eq 'SHELLDLL_DefView') "deactivate: the frame is back on the desktop layer (parent '$parent')"
        Stop-Process $notepad -Force -ErrorAction SilentlyContinue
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
