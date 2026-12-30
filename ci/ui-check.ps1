# UI checks for the published app on a Windows CI runner, using Windows UI Automation.
# Run after ci/smoke-test.ps1: it reuses the config.json that the smoke test leaves (frames Docs and File frame).
# Opens the tray menu, Settings, About, a frame's title-bar menu and Frame Settings, and checks that the parts
# removed in the UI cleanup are gone. Each "gone" check has a "still there" check beside it, so a part that
# UI Automation cannot see fails instead of passing by accident. The title-bar icons are checked by pixels.
# The Ko-fi badge is not visible to UI Automation; it sat in the same footer panel as the DragWin and
# Everything Quick Search tiles, which are checked. Exits 1 if any check fails.
# Needs Windows PowerShell 5.1 (UIAutomationClient).
param([string]$PublishDir = "publish")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class Mouse {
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
        System.Threading.Thread.Sleep(100);
    }
}
// Keyboard input for the frame's Explorer keys: presses the keys together (modifiers first), then releases them.
public static class Kbd {
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    public static void Press(params byte[] vks) {
        foreach (var k in vks) keybd_event(k, 0, 0, UIntPtr.Zero);
        for (int i = vks.Length - 1; i >= 0; i--) keybd_event(vks[i], 0, 2, UIntPtr.Zero);
        System.Threading.Thread.Sleep(300);
    }
}
// The frame's title-bar menu is a native Win32 menu. UI Automation shows it as an empty pane, so read it with Win32.
public static class NativeMenu {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr m);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetMenuString(IntPtr m, uint item, System.Text.StringBuilder s, int max, uint flags);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetMenuItemRect(IntPtr h, IntPtr m, uint item, out RECT r);
    // The open popup menu (MN_GETHMENU on the visible #32768 menu window), or zero.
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
    public static void ClickItem(IntPtr m, int i) {
        RECT r;
        GetMenuItemRect(IntPtr.Zero, m, (uint)i, out r);
        Mouse.Click((r.L + r.R) / 2, (r.T + r.B) / 2, false);
    }
}
'@

$exe = Join-Path (Resolve-Path $PublishDir) 'deskportals.exe'
$cli = Join-Path (Resolve-Path $PublishDir) 'deskportals-cli.exe'
$docs = Join-Path $env:RUNNER_TEMP 'smoke-docs'
$A = [System.Windows.Automation.AutomationElement]
$root = $A::RootElement
$walker = [System.Windows.Automation.TreeWalker]::RawViewWalker
$script:failures = @()

function Check([bool]$ok, [string]$what) {
    if ($ok) { Write-Host "PASS $what" } else { Write-Host "FAIL $what"; $script:failures += $what }
}

# All elements under $el in the raw view (includes TextBlocks inside templates), as Name/Id/Type objects.
function Get-Raw($el, [int]$depth = 0) {
    if ($depth -gt 40) { return }
    # try/catch around the walker too: an element can vanish mid-walk (a file removed by the key checks).
    $child = $null
    try { $child = $walker.GetFirstChild($el) } catch { return }
    while ($null -ne $child) {
        try {
            $c = $child.Current
            [pscustomobject]@{ Name = $c.Name; Id = $c.AutomationId; Type = $c.ControlType.ProgrammaticName; El = $child }
            Get-Raw $child ($depth + 1)
        } catch { }
        try { $child = $walker.GetNextSibling($child) } catch { return }
    }
}

function Show-Tree($items, [string]$title) {
    Write-Host "--- UI tree: $title ---"
    $items | ForEach-Object { Write-Host "  $($_.Type) id='$($_.Id)' name='$($_.Name)'" }
}

# Waits for an element of our process that matches $match (scriptblock on Name/Id/Type), searching from the desktop.
function Wait-For([scriptblock]$match, [int]$seconds = 10) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $cond = New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $script:app.Id)
        foreach ($el in $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)) {
            try {
                $c = $el.Current
                $o = [pscustomobject]@{ Name = $c.Name; Id = $c.AutomationId; Type = $c.ControlType.ProgrammaticName; El = $el }
                if (@($o | Where-Object $match).Count -gt 0) { return $o }
            } catch { }
        }
        Start-Sleep -Milliseconds 500
    }
    return $null
}

# Mouse clicks rather than InvokePattern: Invoke would block on the ShowDialog calls behind these buttons.
function Click-El($el, [bool]$right = $false) {
    $r = $el.Current.BoundingRectangle
    [Mouse]::Click([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2), $right)
}

function Get-Window($el) {
    while ($null -ne $el -and $el.Current.ControlType -ne [System.Windows.Automation.ControlType]::Window) { $el = $walker.GetParent($el) }
    return $el
}

function Close-Window($el) {
    $p = $null
    if ($el.TryGetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern, [ref]$p)) { $p.Close() }
    Start-Sleep -Milliseconds 500
}

# Top-level windows that overlap $rect (to find what covers a frame when a check fails).
function Show-WindowsOver($rect) {
    Write-Host "--- windows over $rect ---"
    foreach ($w in $root.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
        try {
            $c = $w.Current
            if ($c.BoundingRectangle.IntersectsWith($rect)) { Write-Host "  '$($c.Name)' class=$($c.ClassName) pid=$($c.ProcessId) rect=$($c.BoundingRectangle)" }
        } catch { }
    }
}

# Minimizes other apps' windows over $rect. Frames stay at desktop level, so a window such as the runner's
# terminal (it sometimes sits at the top left) covers them and takes their clicks.
function Clear-WindowsOver($rect) {
    foreach ($w in $root.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
        try {
            $c = $w.Current
            if ($c.ProcessId -eq $script:app.Id -or $c.ClassName -in 'Progman', 'WorkerW', 'Shell_TrayWnd') { continue }
            if (-not $c.BoundingRectangle.IntersectsWith($rect)) { continue }
            $p = $null
            if ($w.TryGetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern, [ref]$p) -and $p.Current.CanMinimize) {
                Write-Host "Minimizing '$($c.Name)' (over the frame)"
                $p.SetWindowVisualState([System.Windows.Automation.WindowVisualState]::Minimized)
            }
        } catch { }
    }
    Start-Sleep -Milliseconds 500
}

# Runs $checks; if any of them fails, prints the UI tree they looked at.
function Section([string]$name, $items, [scriptblock]$checks) {
    $before = $script:failures.Count
    & $checks
    if ($script:failures.Count -gt $before) { Show-Tree $items $name }
}

function Has($items, [scriptblock]$match) { @($items | Where-Object $match).Count -gt 0 }

# Waits until $path exists (or is gone); true when it got there.
function Wait-Path([string]$path, [bool]$exists, [int]$seconds = 8) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Test-Path -LiteralPath $path) -ne $exists -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    return (Test-Path -LiteralPath $path) -eq $exists
}

# Prints a screenshot of a window to the log as a base64 PNG (artifacts are not used), for failed checks.
function Show-Screenshot($window) {
    try {
        $r = $window.Current.BoundingRectangle
        $bmp = New-Object System.Drawing.Bitmap ([int]$r.Width), ([int]$r.Height)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen([int]$r.X, [int]$r.Y, 0, 0, $bmp.Size)
        $g.Dispose()
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        Write-Host "FRAME-PNG-BEGIN $([Convert]::ToBase64String($ms.ToArray())) FRAME-PNG-END"
    } catch { Write-Host "  screenshot: $($_.Exception.Message)" }
}

# The on-screen item (icon tile or row) for a name, or $null. The icon view's labels have no position of their
# own, so the item around them is used; the hidden details view lists the same names off screen.
function Get-VisibleItem($window, [string]$name) {
    foreach ($label in @(Get-Raw $window) | Where-Object { $_.Name -eq $name }) {
        $el = $label.El
        while ($null -ne $el -and $el.Current.ControlType.ProgrammaticName -notin 'ControlType.DataItem', 'ControlType.ListItem', 'ControlType.Window') {
            $el = $walker.GetParent($el)
        }
        if ($null -eq $el -or $el.Current.ControlType.ProgrammaticName -eq 'ControlType.Window') { continue }
        if (-not $el.Current.IsOffscreen -and -not $el.Current.BoundingRectangle.IsEmpty) { return $el }
    }
    return $null
}

# Waits until the frame no longer shows an item that was removed on disk. Until then the items after it sit one
# place further on, and a click meant for one of them lands on its neighbour.
function Wait-Unlisted($window, [string]$name, [int]$seconds = 5) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ($null -ne (Get-VisibleItem $window $name) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
}

# Clicks the item called $name in a frame window; true when found.
function Click-Item($window, [string]$name, [int]$seconds = 8) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        $item = Get-VisibleItem $window $name
        if ($null -ne $item) { Click-El $item; Start-Sleep -Milliseconds 500; return $true }
        Start-Sleep -Milliseconds 500
    } while ((Get-Date) -lt $deadline)
    return $false
}

# Title-bar icons (SymbolIcon) are not visible to UI Automation, so look at the pixels instead: the width of
# everything drawn in the right 100 px of the title bar. The chevron alone is about 20 px; the removed loading
# ring and two icons made it about 80 px.
function Get-RightIconWidth($window, $title) {
    $w = $window.Current.BoundingRectangle
    $t = $title.Current.BoundingRectangle
    $x0 = [int]($w.Right - 100); $y0 = [int]$t.Top; $h = [int]$t.Height
    $bmp = New-Object System.Drawing.Bitmap 100, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($x0, $y0, 0, 0, $bmp.Size)
    $g.Dispose()
    $counts = @{}
    for ($x = 0; $x -lt 100; $x++) { for ($y = 0; $y -lt $h; $y++) { $c = $bmp.GetPixel($x, $y).ToArgb(); $counts[$c] = 1 + $counts[$c] } }
    $bg = [System.Drawing.Color]::FromArgb(($counts.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 1).Key)
    $ink = @()
    for ($x = 0; $x -lt 100; $x++) {
        for ($y = 0; $y -lt $h; $y++) {
            $p = $bmp.GetPixel($x, $y)
            if ([math]::Abs($p.R - $bg.R) + [math]::Abs($p.G - $bg.G) + [math]::Abs($p.B - $bg.B) -gt 90) { $ink += $x; break }
        }
    }
    $bmp.Dispose()
    if ($ink.Count -eq 0) { return 0 }
    return ($ink[-1] - $ink[0] + 1)
}

# A hidden file: every frame now shows hidden files and file extensions.
$hidden = Join-Path $docs 'hidden.txt'
Set-Content $hidden 'x'
(Get-Item $hidden).Attributes = 'Hidden'
# A subfolder to drop onto (drop rules check).
$sub = Join-Path $docs 'sub'
New-Item -ItemType Directory -Force $sub | Out-Null

# Turn the removed title-bar icons on in config.json: the old app then draws them; the cleaned-up app ignores the keys.
$configPath = Join-Path (Resolve-Path $PublishDir) 'config.json'   # data lives next to deskportals.exe
$config = Get-Content $configPath -Raw | ConvertFrom-Json
foreach ($f in $config.frames) {
    $f | Add-Member -NotePropertyName showFileExtensionIcon -NotePropertyValue $true -Force
    $f | Add-Member -NotePropertyName showHiddenFilesIcon -NotePropertyValue $true -Force
}
$config | ConvertTo-Json -Depth 20 | Set-Content $configPath

$script:app = Start-Process -FilePath $exe -PassThru
try {
    $deadline = (Get-Date).AddSeconds(60)
    # try/catch: in Windows PowerShell, CLI output on stderr becomes an error under ErrorActionPreference Stop.
    do {
        Start-Sleep -Milliseconds 500
        $ready = $false
        try { & $cli state --json *> $null; $ready = $LASTEXITCODE -eq 0 } catch { }
    } while (-not $ready -and (Get-Date) -lt $deadline)
    Start-Sleep -Seconds 3   # let the frames load their files

    # --- Frame: title bar and body ---
    $title = Wait-For { $_.Id -eq 'title' -and $_.Name -eq 'Docs' }
    Check ($null -ne $title) 'frame: Docs title found'
    if ($null -ne $title) {
        $frameWindow = Get-Window $title.El
        Clear-WindowsOver $frameWindow.Current.BoundingRectangle
        $items = @(Get-Raw $frameWindow)
        Section 'Docs frame' $items {
            # Retries for anything else drawn over the frame for a moment. The old icons stay at about 77 px.
            for ($try = 0; $try -lt 3; $try++) {
                $iconWidth = Get-RightIconWidth $frameWindow $title.El
                if ($iconWidth -gt 0 -and $iconWidth -le 30) { break }
                Start-Sleep -Seconds 3
            }
            Check ($iconWidth -gt 0) "frame: chevron still there (icons on the right: $iconWidth px)"
            Check ($iconWidth -le 30) "frame: loading ring, hidden-files and file-extension icons gone (icons on the right: $iconWidth px)"
            if ($iconWidth -gt 30) { Show-WindowsOver $frameWindow.Current.BoundingRectangle }
            Check (Has $items { $_.Name -eq 'a.txt' }) 'frame: file extensions shown (a.txt)'
            Check (Has $items { $_.Name -eq 'hidden.txt' }) 'frame: hidden files shown (hidden.txt)'
        }

        # --- Resize: dragging the right edge stores the new width (WPF does not update it for frames) ---
        $r = $frameWindow.Current.BoundingRectangle
        $before = @((& $cli state --json | Out-String | ConvertFrom-Json).frames | Where-Object { $_.name -eq 'Docs' })[0].width
        $y = [int]($r.Y + $r.Height / 2)
        [Mouse]::Drag([int]($r.Right - 2), $y, [int]($r.Right + 48), $y)
        Start-Sleep -Seconds 1
        $after = @((& $cli state --json | Out-String | ConvertFrom-Json).frames | Where-Object { $_.name -eq 'Docs' })[0].width
        Check ($after -ge $before + 30) "frame: dragging the right edge stores the new width ($before -> $after)"

        # --- Frame title-bar menu (native Win32 menu, read with [NativeMenu]) ---
        $menu = [IntPtr]::Zero
        for ($try = 0; $try -lt 3; $try++) {
            Click-El $title.El $true
            $deadline = (Get-Date).AddSeconds(5)
            do { Start-Sleep -Milliseconds 300; $menu = [NativeMenu]::Open() } while ($menu -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline)
            if ($menu -ne [IntPtr]::Zero) { break }
        }
        $menuItems = @()
        if ($menu -ne [IntPtr]::Zero) { $menuItems = @([NativeMenu]::Items($menu)) }
        $settingsIndex = [Array]::IndexOf([string[]]$menuItems, 'Frame Settings')
        Check ($settingsIndex -ge 0) 'frame menu: Frame Settings still there'
        if ($settingsIndex -lt 0) { Write-Host "frame menu items: $($menuItems -join ' | ')"; Show-WindowsOver $frameWindow.Current.BoundingRectangle }
        if ($settingsIndex -ge 0) {
            foreach ($name in 'Reload', 'Hidden files', 'File extensions') {
                Check ($menuItems -notcontains $name) "frame menu: $name gone"
            }

            # --- Frame Settings ---
            [NativeMenu]::ClickItem($menu, $settingsIndex)
            $keep = Wait-For { $_.Id -eq 'ShowShortcutArrowCheckBox' }
            Check ($null -ne $keep) 'Frame Settings: shortcut arrow checkbox still there'
            if ($null -ne $keep) {
                $dialog = Get-Window $keep.El
                $items = @(Get-Raw $dialog)
                Section 'Frame Settings' $items {
                    Check (Has $items { $_.Id -eq 'IdleOpacitySlider' }) 'Frame Settings: idle opacity still there'
                    foreach ($id in 'ShowFileExtensionIconCheckBox', 'ShowHiddenFilesIconCheckBox', 'ShowLastAccessedToFirstRowCheckBox',
                        'HideTitleBarIconsWhenInactive_CheckBox', 'AutoExpandonCursorCheckBox', 'SnapWidthToIconWidth_CheckBox',
                        'GrayScaleEnabled_CheckBox', 'MaxGrayScaleStrengthSlider', 'ShowOnVirtualDesktopTextBox',
                        'FileFilterRegexTextBox', 'FileFilterHideRegexTextBox') {
                        Check (-not (Has $items { $_.Id -eq $id })) "Frame Settings: $id gone"
                    }
                }
                Close-Window $dialog
            }
        }

        # --- Explorer keys (decision 2026-11-19): a click gives the frame the keyboard ---
        $newFolder = Join-Path $docs 'New folder'
        $copy = Join-Path $docs 'a - Copy.txt'
        Check (Click-Item $frameWindow 'a.txt') 'keys: a.txt found and clicked'
        [Kbd]::Press(0x11, 0x10, 0x4E)   # Ctrl+Shift+N
        $made = Wait-Path $newFolder $true
        Check $made 'keys: Ctrl+Shift+N makes "New folder"'
        if ($made) {
            [Kbd]::Press(0x1B)           # Esc ends the rename of the new folder
            [Kbd]::Press(0x11, 0x5A)     # Ctrl+Z
            Check (Wait-Path $newFolder $false) 'keys: Ctrl+Z removes the new folder'
            Wait-Unlisted $frameWindow 'New folder'
        }
        $clicked = Click-Item $frameWindow 'a.txt'
        # Diagnostics, printed if the paste fails: where the keyboard is, and what Ctrl+C put on the clipboard.
        Add-Type -AssemblyName System.Windows.Forms
        $diag = @("a.txt clicked: $clicked")
        $diag += 'a.txt', 'hidden.txt' | ForEach-Object { $v = Get-VisibleItem $frameWindow $_; "item '$_' on screen at $(if ($v) { $v.Current.BoundingRectangle } else { 'none' })" }
        try { [System.Windows.Forms.Clipboard]::SetText('ui-check marker') } catch { $diag += "marker: $($_.Exception.Message)" }
        try {
            $f = [System.Windows.Automation.AutomationElement]::FocusedElement.Current
            $diag += "focus: '$($f.Name)' $($f.ControlType.ProgrammaticName) id='$($f.AutomationId)' class=$($f.ClassName) pid=$($f.ProcessId) (app $($script:app.Id))"
        } catch { $diag += "focus: $($_.Exception.Message)" }
        [Kbd]::Press(0x11, 0x43)         # Ctrl+C
        Start-Sleep -Milliseconds 500
        try {
            $d = [System.Windows.Forms.Clipboard]::GetDataObject()
            $diag += "after Ctrl+C: files=$([System.Windows.Forms.Clipboard]::GetFileDropList() -join '|')"
            $effect = $d.GetData('Preferred DropEffect')
            if ($effect -is [System.IO.MemoryStream]) { $diag += "Preferred DropEffect: $((New-Object System.IO.BinaryReader $effect).ReadInt32())" }
        } catch { $diag += "after Ctrl+C: $($_.Exception.Message)" }
        try {
            $f = [System.Windows.Automation.AutomationElement]::FocusedElement.Current
            $diag += "focus after Ctrl+C: '$($f.Name)' $($f.ControlType.ProgrammaticName) id='$($f.AutomationId)' class=$($f.ClassName) pid=$($f.ProcessId)"
        } catch { $diag += "focus after Ctrl+C: $($_.Exception.Message)" }
        [Kbd]::Press(0x11, 0x56)         # Ctrl+V
        $made = Wait-Path $copy $true
        Check $made 'keys: Ctrl+C, Ctrl+V makes "a - Copy.txt"'
        if (-not $made) {
            $diag | ForEach-Object { Write-Host "  $_" }
            Show-Screenshot $frameWindow
            try { (& $cli state --json 2>$null | Out-String | ConvertFrom-Json).errors | ForEach-Object { Write-Host "  app error: $($_.message)" } } catch { }
        }
        if ($made) {
            [Kbd]::Press(0x11, 0x5A)     # Ctrl+Z
            Check (Wait-Path $copy $false) 'keys: Ctrl+Z removes the copy'
            Wait-Unlisted $frameWindow 'a - Copy.txt'
            $null = Click-Item $frameWindow 'a.txt'
            [Kbd]::Press(0x11, 0x43)
            [Kbd]::Press(0x11, 0x56)
            if (Wait-Path $copy $true) {
                Check (Click-Item $frameWindow 'a - Copy.txt') 'keys: the copy is shown in the frame'
                [Kbd]::Press(0x2E)       # Delete
                if (-not (Wait-Path $copy $false 3)) { [Kbd]::Press(0x0D) }   # Enter, if Windows asks to confirm
                Check (Wait-Path $copy $false) 'keys: Delete removes the selected file'
            }
        }
        Check (Test-Path -LiteralPath (Join-Path $docs 'a.txt')) 'keys: a.txt itself untouched'

        # --- Rename: a click on empty frame space ends it with the typed name, as in Explorer ---
        $renamed = Join-Path $docs 'renamed.txt'
        $null = Click-Item $frameWindow 'a.txt'
        [Kbd]::Press(0x71)               # F2 selects "a" (the name without its extension)
        foreach ($c in 'RENAMED'.ToCharArray()) { [Kbd]::Press([byte][char]$c) }
        $r = $frameWindow.Current.BoundingRectangle
        [Mouse]::Click([int]($r.X + $r.Width * 0.75), [int]($r.Y + $r.Height * 0.8), $false)
        $made = Wait-Path $renamed $true
        Check ($made -and -not (Test-Path -LiteralPath (Join-Path $docs 'a.txt'))) 'rename: a click on empty space renames a.txt to renamed.txt'
        if (-not $made) {
            try { (& $cli state --json 2>$null | Out-String | ConvertFrom-Json).errors | Select-Object -Last 8 | ForEach-Object { Write-Host "  app error: $($_.message)" } } catch { }
            Show-Screenshot $frameWindow
        }
        if ($made) {
            # The rename box is closed: Ctrl+Z reaches the frame (not the box) and renames the file back.
            [Kbd]::Press(0x11, 0x5A)     # Ctrl+Z
            Check (Wait-Path (Join-Path $docs 'a.txt') $true) 'rename: the box closed and Ctrl+Z renames it back'
            Wait-Unlisted $frameWindow 'renamed.txt'

            # A click outside the frame (the desktop beside it) also ends the rename: the frame loses the keyboard.
            $outside = Join-Path $docs 'outside.txt'
            $null = Click-Item $frameWindow 'a.txt'
            [Kbd]::Press(0x71)           # F2
            foreach ($c in 'OUTSIDE'.ToCharArray()) { [Kbd]::Press([byte][char]$c) }
            $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
            $x = if ($r.Right + 150 -lt $screen.Right - 10) { $r.Right + 150 } else { $r.X - 150 }
            [Mouse]::Click([int]$x, [int]($r.Y + $r.Height / 2), $false)
            $made = Wait-Path $outside $true
            Check $made 'rename: a click outside the frame renames a.txt to outside.txt'
            if (-not $made) {
                try { (& $cli state --json 2>$null | Out-String | ConvertFrom-Json).errors | Select-Object -Last 8 | ForEach-Object { Write-Host "  app error: $($_.message)" } } catch { }
                Show-Screenshot $frameWindow
            }
            if ($made) {
                [Mouse]::Click([int]($r.X + $r.Width * 0.75), [int]($r.Y + $r.Height * 0.8), $false)   # the keyboard back to the frame
                [Kbd]::Press(0x11, 0x5A) # Ctrl+Z
                Check (Wait-Path (Join-Path $docs 'a.txt') $true) 'rename: Ctrl+Z renames outside.txt back'
                Wait-Unlisted $frameWindow 'outside.txt'
            }
        }

        # --- Selection box (decision 2026-11-19): dragging empty file area selects and does not move the frame ---
        $before = $frameWindow.Current.BoundingRectangle
        # Start inside the empty file area, away from the edges, where the file area's scroll bars sit.
        [Mouse]::Drag([int]($before.X + $before.Width * 0.75), [int]($before.Y + $before.Height * 0.8), [int]($before.X + 8), [int]($before.Y + 40))
        Start-Sleep -Milliseconds 500
        $after = $frameWindow.Current.BoundingRectangle
        Check ($after.X -eq $before.X -and $after.Y -eq $before.Y) 'selection box: the frame did not move'
        [System.Windows.Forms.Clipboard]::Clear()
        [Kbd]::Press(0x11, 0x43)         # Ctrl+C
        Start-Sleep -Milliseconds 500
        $copied = @([System.Windows.Forms.Clipboard]::GetFileDropList())
        Check ($copied.Count -ge 2) "selection box: selects the items under it ($($copied.Count) copied)"
        if ($copied.Count -lt 2) {
            $f = [System.Windows.Automation.AutomationElement]::FocusedElement.Current
            Write-Host "  focus: '$($f.Name)' $($f.ControlType.ProgrammaticName) id='$($f.AutomationId)' pid=$($f.ProcessId) (app $($script:app.Id))"
            try { (& $cli state --json 2>$null | Out-String | ConvertFrom-Json).errors | Select-Object -Last 8 | ForEach-Object { Write-Host "  app error: $($_.message)" } } catch { }
            Show-Screenshot $frameWindow
        }

        # --- Drop rules (decision 2026-11-19): a drop on the same drive moves; Ctrl+Z moves it back ---
        $aTxt = Join-Path $docs 'a.txt'
        $inSub = Join-Path $sub 'a.txt'
        $from = Get-VisibleItem $frameWindow 'a.txt'
        $to = Get-VisibleItem $frameWindow 'sub'
        Check ($null -ne $from -and $null -ne $to) 'drop: a.txt and the sub folder shown'
        if ($null -ne $from -and $null -ne $to) {
            Click-El $from                   # select just a.txt
            Start-Sleep -Milliseconds 500
            $f = $from.Current.BoundingRectangle; $t = $to.Current.BoundingRectangle
            [Mouse]::Drag([int]($f.X + $f.Width / 2), [int]($f.Y + $f.Height / 2), [int]($t.X + $t.Width / 2), [int]($t.Y + $t.Height / 2))
            $moved = Wait-Path $inSub $true
            Check ($moved -and -not (Test-Path -LiteralPath $aTxt)) 'drop: dragging a.txt onto sub moves it there'
            if (-not $moved) {
                try { (& $cli state --json 2>$null | Out-String | ConvertFrom-Json).errors | Select-Object -Last 8 | ForEach-Object { Write-Host "  app error: $($_.message)" } } catch { }
                Show-Screenshot $frameWindow
            }
            if ($moved) {
                # The move shows Windows' progress window, which holds the keyboard until it closes; then the
                # keyboard goes back to the frame that owns it. Press Ctrl+Z after that, as a person would.
                $byClass = New-Object System.Windows.Automation.PropertyCondition($A::ClassNameProperty, 'OperationStatusWindow')
                $deadline = (Get-Date).AddSeconds(10)
                while ($null -ne $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $byClass) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
                Start-Sleep -Milliseconds 300
                $f = [System.Windows.Automation.AutomationElement]::FocusedElement.Current
                $focus = "'$($f.Name)' $($f.ControlType.ProgrammaticName) id='$($f.AutomationId)' class=$($f.ClassName) pid=$($f.ProcessId) (app $($script:app.Id))"
                [Kbd]::Press(0x11, 0x5A)     # Ctrl+Z
                $back = Wait-Path $aTxt $true
                Check $back 'drop: Ctrl+Z moves a.txt back'
                if (-not $back) {
                    Write-Host "  focus before Ctrl+Z: $focus"
                    try { (& $cli state --json 2>$null | Out-String | ConvertFrom-Json).errors | Select-Object -Last 8 | ForEach-Object { Write-Host "  app error: $($_.message)" } } catch { }
                    Show-Screenshot $frameWindow
                }
            }
        }
    }

    # --- Tray menu: the DeskPortals icon on the taskbar (owned by Explorer), usually under "Show Hidden Icons" ---
    $byName = New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, 'DeskPortals')
    $tray = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byName)
    if ($null -eq $tray) {
        $more = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, 'Show Hidden Icons')))
        if ($null -ne $more) {
            Click-El $more
            $deadline = (Get-Date).AddSeconds(10)
            do { Start-Sleep -Milliseconds 500; $tray = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byName) }
            while ($null -eq $tray -and (Get-Date) -lt $deadline)
        }
    }
    Check ($null -ne $tray) 'tray: DeskPortals icon found'
    if ($null -eq $tray) {
        Write-Host '--- top-level windows ---'
        $root.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition) |
            ForEach-Object { Write-Host "  '$($_.Current.Name)' class=$($_.Current.ClassName)"; Show-Tree @(Get-Raw $_ 37) '' }
    }
    else {
        Click-El $tray $true
        $settingsButton = Wait-For { $_.Type -eq 'ControlType.MenuItem' -and $_.Name -eq 'Settings' }
        Check ($null -ne $settingsButton) 'tray menu: Settings still there'
        if ($null -ne $settingsButton) {
            $menu = @(Get-Raw $walker.GetParent($settingsButton.El))
            Section 'tray menu' $menu {
                Check (-not (Has $menu { $_.Name -eq 'Visit github' })) 'tray menu: Visit github gone'
                Check (-not (Has $menu { $_.Name -like 'version*' })) 'tray menu: version item gone'
            }

            # --- Settings window footer ---
            Click-El $settingsButton.El
            $about = Wait-For { $_.Id -eq 'AboutButton' }
            Check ($null -ne $about) 'Settings: About button still there'
            if ($null -ne $about) {
                $items = @(Get-Raw (Get-Window $about.El))
                Section 'Settings' $items {
                    Check (-not (Has $items { $_.Name -eq 'DragWin' })) 'Settings: DragWin tile gone'
                    Check (-not (Has $items { $_.Name -eq 'Everything QS' })) 'Settings: Everything Quick Search tile gone'
                    Check (-not (Has $items { $_.Name -like 'Made with*' })) 'Settings: "Made with" gone'
                    foreach ($id in 'SelectAll', 'EditSelected', 'StyleSource', 'ApplyStyle') {
                        Check (Has $items { $_.Id -eq $id }) "Settings: $id present"
                    }
                    Check (Has $items { $_.Id -eq 'SaveStyleButton' }) 'Settings: Save as default style still there'
                    Check (Has $items { $_.Id -eq 'DefaultFrameStyleButton' }) 'Settings: Default frame style still there'
                    foreach ($id in 'ManageFrameButton', 'ResetDefaultFrameStyleButton', 'ReloadAllFramesButton', 'DoubleClickToHideSwitch') {
                        Check (-not (Has $items { $_.Id -eq $id })) "Settings: $id gone"
                    }
                }

                # --- About window ---
                Click-El $about.El
                $mit = Wait-For { $_.Name -eq 'Based on DeskFrame. Copyright (c) 2025 PinchToDebug. MIT License.' }
                Check ($null -ne $mit) 'About: MIT notice shown'
                if ($null -ne $mit) {
                    $items = @(Get-Raw (Get-Window $mit.El))
                    Section 'About' $items { Check (-not (Has $items { $_.Id -eq 'Profile_TextBlock' })) 'About: PinchToDebug link gone' }
                }
                else {
                    Write-Host '--- top-level windows ---'
                    $root.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { Write-Host "  '$($_.Current.Name)' pid=$($_.Current.ProcessId)" }
                }
            }
        }
    }
}
finally {
    Stop-Process -Id $script:app.Id -Force -ErrorAction SilentlyContinue   # not a copy the user is running
    Remove-Item $hidden -Force -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $docs 'New folder'), (Join-Path $docs 'a - Copy.txt') -Recurse -Force -ErrorAction SilentlyContinue
    foreach ($n in 'renamed.txt', 'outside.txt') {
        if (-not (Test-Path (Join-Path $docs 'a.txt')) -and (Test-Path (Join-Path $docs $n))) { Move-Item (Join-Path $docs $n) (Join-Path $docs 'a.txt') }
    }
    if (-not (Test-Path (Join-Path $docs 'a.txt')) -and (Test-Path (Join-Path $sub 'a.txt'))) { Move-Item (Join-Path $sub 'a.txt') $docs }
    Remove-Item $sub -Recurse -Force -ErrorAction SilentlyContinue
}

if ($script:failures.Count -gt 0) {
    Write-Host "$($script:failures.Count) UI check(s) failed"
    exit 1
}
Write-Host 'All UI checks passed'
