# Usage meter check for the published app on a Windows CI runner, using Windows UI Automation.
# Run after ci/smoke-test.ps1: it adds a meter frame to the config.json that the smoke test leaves and
# restores that file at the end. Feeds sample Claude Code status line input to tools\claude-statusline.ps1
# (as Claude Code does), then checks the meter frame's texts, a live update, "no data" and the frame kind in
# deskportals-cli state. Only reads texts through UI Automation (no clicks), so windows over the frame do not
# matter. Exits 1 if any check fails.
# Needs Windows PowerShell 5.1 (UIAutomationClient).
param([string]$PublishDir = "publish")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

$exe = Join-Path (Resolve-Path $PublishDir) 'deskportals.exe'
$cli = Join-Path (Resolve-Path $PublishDir) 'deskportals-cli.exe'
$statusLine = Join-Path $PSScriptRoot '..\tools\claude-statusline.ps1'
$data = Join-Path $env:APPDATA 'deskportals'
$configPath = Join-Path $data 'config.json'
$usagePath = Join-Path $data 'claude-usage.json'
$A = [System.Windows.Automation.AutomationElement]
$script:failures = @()

function Check([bool]$ok, [string]$what) {
    if ($ok) { Write-Host "PASS $what" } else { Write-Host "FAIL $what"; $script:failures += $what }
}

# Runs the status line script as Claude Code does: JSON on stdin, one line on stdout.
function Invoke-StatusLine([string]$json) {
    $ErrorActionPreference = 'Continue'   # its stderr (errors) must not stop this script
    $out = $json | & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $statusLine
    return ($out | Out-String).Trim()
}

function Get-StateJson {
    # try/catch: in Windows PowerShell, CLI output on stderr becomes an error under ErrorActionPreference Stop.
    try { return (& $cli state --json 2>$null | Out-String | ConvertFrom-Json) } catch { return $null }
}

# Text of the meter's TextBlock with this AutomationId, or $null while it is not shown. Waits until $want
# (scriptblock on the text) matches or $seconds pass, and returns the last text seen.
function Wait-Text([string]$id, [scriptblock]$want, [int]$seconds = 10) {
    $cond = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $script:app.Id)),
        (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, $id)))
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        $text = $null
        try {
            $el = $A::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
            if ($null -ne $el) { $text = $el.Current.Name }
        } catch { }
        if (@($text | Where-Object $want).Count -gt 0) { return $text }
        Start-Sleep -Milliseconds 500
    } while ((Get-Date) -lt $deadline)
    return $text
}

$now = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
$configBackup = Get-Content $configPath -Raw

try {
    # --- Status line script: no rate_limits yet (first turn of a session) writes nothing ---
    Remove-Item $usagePath -Force -ErrorAction SilentlyContinue
    $line = Invoke-StatusLine '{"model":{"display_name":"Opus"}}'
    Check ($line -eq '5h - | wk -') "status line: no limits yet (got '$line')"
    Check (-not (Test-Path $usagePath)) 'status line: no file without limits'

    # --- Both windows; the weekly one already reset (greyed out in the meter, "reset" instead of "resets") ---
    $line = Invoke-StatusLine ('{"rate_limits":{"five_hour":{"used_percentage":42.4,"resets_at":' + ($now + 7200) +
        '},"seven_day":{"used_percentage":18,"resets_at":' + ($now - 3600) + '}}}')
    Check ($line -eq '5h 42% | wk 18%') "status line: '5h 42% | wk 18%' (got '$line')"
    Check (Test-Path $usagePath) 'status line: claude-usage.json written'
    $usage = Get-Content $usagePath -Raw | ConvertFrom-Json
    Check ($usage.fiveHour.usedPercentage -eq 42.4 -and $usage.fiveHour.resetsAt -eq ($now + 7200)) 'claude-usage.json: 5-hour window'
    Check ($usage.sevenDay.usedPercentage -eq 18 -and [math]::Abs($usage.updatedAt - $now) -le 60) 'claude-usage.json: weekly window and updatedAt'
    Check (@(Get-ChildItem $data -Filter '*.tmp').Count -eq 0) 'claude-usage.json: no temp file left'

    # --- A meter frame in config.json (the tray item "Add usage meter" adds the same) ---
    $config = $configBackup | ConvertFrom-Json
    $meter = [pscustomobject]@{ id = [guid]::NewGuid().ToString(); kind = 'meter'; name = 'Usage meter'; folder = ''
        posX = 300; posY = 400; width = 240; height = 170 }
    $config.frames = @($config.frames) + $meter
    $config | ConvertTo-Json -Depth 20 | Set-Content $configPath

    $script:app = Start-Process -FilePath $exe -PassThru
    $deadline = (Get-Date).AddSeconds(60)
    do { Start-Sleep -Milliseconds 500; $state = Get-StateJson } while ($null -eq $state -and (Get-Date) -lt $deadline)
    Check ($null -ne $state) 'app answers on the pipe'

    $frame = $state.frames | Where-Object { $_.name -eq 'Usage meter' } | Select-Object -First 1
    Check ($frame.kind -eq 'meter') "state: frame of kind meter (got '$($frame.kind)')"
    Check (@($state.frames | Where-Object { $_.kind -eq 'folder' }).Count -ge 1) 'state: folder frames have kind folder'
    Check ($frame.assignedMonitor -ne '') 'state: meter assigned to a monitor'
    $text = ''
    try { $text = & $cli state 2>$null | Out-String } catch { }
    Check ($text -match 'meter\s+Usage meter') 'cli: text output shows the meter kind'

    $t = Wait-Text 'MeterFiveHourPercent' { $_ -eq '42%' }
    Check ($t -eq '42%') "meter: 5-hour 42% (got '$t')"
    $t = Wait-Text 'MeterSevenDayPercent' { $_ -eq '18%' }
    Check ($t -eq '18%') "meter: weekly 18% (got '$t')"
    $t = Wait-Text 'MeterFiveHourReset' { $_ -like 'resets *' }
    Check ($t -like 'resets *') "meter: 5-hour reset time ahead (got '$t')"
    $t = Wait-Text 'MeterSevenDayReset' { $_ -like 'reset *' }
    Check ($t -like 'reset *' -and $t -notlike 'resets *') "meter: weekly reset time passed (got '$t')"
    $t = Wait-Text 'MeterAsOf' { $_ -like 'as of *' }
    Check ($t -like 'as of *') "meter: as-of time (got '$t')"

    # --- Live update: the meter watches the file ---
    $line = Invoke-StatusLine ('{"rate_limits":{"five_hour":{"used_percentage":55,"resets_at":' + ($now + 7200) + '}}}')
    Check ($line -eq '5h 55% | wk -') "status line: 5-hour only (got '$line')"
    $t = Wait-Text 'MeterFiveHourPercent' { $_ -eq '55%' }
    Check ($t -eq '55%') "meter: updates to 55% after the file changes (got '$t')"
    $t = Wait-Text 'MeterSevenDayReset' { $_ -eq 'no data' }
    Check ($t -eq 'no data') "meter: weekly window missing shows no data (got '$t')"

    # --- File removed: "no data" ---
    Remove-Item $usagePath -Force
    $t = Wait-Text 'MeterNoData' { $_ -eq 'no data' }
    Check ($t -eq 'no data') "meter: no data when the file is missing (got '$t')"

    $state = Get-StateJson
    Check ($state.errors.Count -eq 0) "state: no errors ($(($state.errors | ForEach-Object { $_.message }) -join ' | '))"
    Start-Sleep -Seconds 1   # let a debounced config.json write finish
    $saved = (Get-Content $configPath -Raw | ConvertFrom-Json).frames | Where-Object { $_.kind -eq 'meter' }
    Check (@($saved).Count -eq 1 -and $saved.name -eq 'Usage meter') 'config.json: meter frame kept with kind meter'
}
finally {
    Get-Process deskportals -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 1
    Set-Content $configPath $configBackup -NoNewline
    Remove-Item $usagePath -Force -ErrorAction SilentlyContinue
}

if ($script:failures.Count -gt 0) {
    Write-Host "$($script:failures.Count) meter check(s) failed"
    exit 1
}
Write-Host 'All meter checks passed'
