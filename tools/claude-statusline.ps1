# Claude Code status line for the deskportals usage meter.
# Claude Code passes a JSON document on stdin. This script takes rate_limits.five_hour and rate_limits.seven_day
# (used_percentage 0-100, resets_at in Unix seconds), writes them to %APPDATA%\deskportals\claude-usage.json
# for the meter frame, and prints a short status line, e.g. "5h 42% | wk 18%".
# rate_limits is present only for Pro/Max plans, after the first API response of a session, and each window
# may be absent (Claude Code drops a window once it resets). With neither window, the file is left as it is.
# The file is written to a temp file and moved over the old one, so the meter never reads a partial file.
#
# Claude Code settings (%USERPROFILE%\.claude\settings.json), with forward slashes in the path:
#   "statusLine": {
#     "type": "command",
#     "command": "powershell -NoProfile -ExecutionPolicy Bypass -File C:/path/to/deskportals/tools/claude-statusline.ps1"
#   }
param([string]$OutFile = (Join-Path $env:APPDATA 'deskportals\claude-usage.json'))
$ErrorActionPreference = 'Stop'

# One window for the file, or $null when Claude Code did not report it.
function Get-UsageWindow($w) {
    if ($null -eq $w -or $null -eq $w.used_percentage) { return $null }
    $o = [ordered]@{ usedPercentage = [double]$w.used_percentage }
    if ($null -ne $w.resets_at) { $o.resetsAt = [long]$w.resets_at }
    return $o
}

# Rounded like the meter (42.5 -> 43).
function Format-UsageWindow([string]$label, $w) {
    if ($null -eq $w) { return "$label -" }
    return "$label $([math]::Round($w.usedPercentage, [MidpointRounding]::AwayFromZero))%"
}

function Save-Atomic([string]$path, [string]$text) {
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
    $tmp = "$path.$PID.tmp"
    [IO.File]::WriteAllText($tmp, $text, (New-Object Text.UTF8Encoding $false))
    # Retries: the meter may be reading the file, or another Claude Code session writing it.
    for ($try = 1; ; $try++) {
        try {
            if ([IO.File]::Exists($path)) { [IO.File]::Replace($tmp, $path, [NullString]::Value) } else { [IO.File]::Move($tmp, $path) }
            return
        }
        catch {
            if ($try -ge 5) { Remove-Item $tmp -Force -ErrorAction SilentlyContinue; throw }
            Start-Sleep -Milliseconds 50
        }
    }
}

try {
    $in = [Console]::In.ReadToEnd() | ConvertFrom-Json
    $limits = $in.rate_limits
    $fiveHour = Get-UsageWindow $limits.five_hour
    $sevenDay = Get-UsageWindow $limits.seven_day
    if ($null -ne $fiveHour -or $null -ne $sevenDay) {
        $usage = [ordered]@{
            fiveHour  = $fiveHour
            sevenDay  = $sevenDay
            updatedAt = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
        }
        Save-Atomic $OutFile ($usage | ConvertTo-Json -Depth 5)
    }
    Write-Output "$(Format-UsageWindow '5h' $fiveHour) | $(Format-UsageWindow 'wk' $sevenDay)"
}
catch {
    # Claude Code shows the status line only when the script exits with 0; the error goes to stderr
    # (visible with "claude --debug").
    [Console]::Error.WriteLine("claude-statusline: $($_.Exception.Message)")
    Write-Output '5h ? | wk ?'
}
exit 0
