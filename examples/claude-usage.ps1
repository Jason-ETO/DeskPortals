# Helper for claude-usage.hta: adds up this week's Claude Code token use from the local transcripts and writes a small
# JSON file for the page to read. A page cannot list folders or read big files itself, so the page starts this script.
#   powershell -NoProfile -File claude-usage.ps1 -Out <file.json>
# Reads only: <Claude config folder>\.claude.json and <Claude config folder>\projects\**\*.jsonl
# (the config folder is $env:CLAUDE_CONFIG_DIR, else ~\.claude).
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$now = [DateTimeOffset]::UtcNow
$cfg = if ($env:CLAUDE_CONFIG_DIR) { $env:CLAUDE_CONFIG_DIR } else { Join-Path $env:USERPROFILE '.claude' }
$epoch = [DateTimeOffset]'1970-01-01T00:00:00Z'
function ToUnix($t) { [long][Math]::Floor(($t - $epoch).TotalSeconds) }

# 1. Claude Code's own copy of the plan limits (.claude.json > cachedUsageUtilization). It is only rewritten when Claude Code
#    fetches /usage, so it can be old; the page shows how old.
$plan = $null; $resetAt = $null
try {
    $cache = (Get-Content -LiteralPath (Join-Path $cfg '.claude.json') -Raw -Encoding UTF8 | ConvertFrom-Json).cachedUsageUtilization
    if ($cache -and $cache.utilization.seven_day) {
        $seven = $cache.utilization.seven_day; $five = $cache.utilization.five_hour
        $plan = [ordered]@{
            fetchedAt = [long][Math]::Floor($cache.fetchedAtMs / 1000)
            sevenDayPercent = $seven.utilization; sevenDayResetsAt = ToUnix ([DateTimeOffset]$seven.resets_at)
            fiveHourPercent = $five.utilization; fiveHourResetsAt = ToUnix ([DateTimeOffset]$five.resets_at)
        }
        # The weekly reset repeats every 7 days at the same moment, so an old reading still gives the next one.
        $resetAt = [DateTimeOffset]$seven.resets_at
        while ($resetAt -le $now) { $resetAt = $resetAt.AddDays(7) }
    }
} catch { $plan = $null }
$weekStart = if ($resetAt) { $resetAt.AddDays(-7) } else { $now.AddDays(-7) }

# 2. Tokens in the transcripts since the week began. A reply is written more than once while it streams, so keep one entry
#    per message id (the one with the most output).
$rx = @{
    id = [regex]'"message":\{"model":"([^"]*)","id":"([^"]+)"'
    time = [regex]'"timestamp":"([^"]+)"'
    input = [regex]'"usage":\{"input_tokens":(\d+)'
    write = [regex]'"cache_creation_input_tokens":(\d+)'
    read = [regex]'"cache_read_input_tokens":(\d+)'
    output = [regex]'"output_tokens":(\d+)'
}
$messages = @{}
$files = 0
$root = Join-Path $cfg 'projects'
if (Test-Path -LiteralPath $root) {
    foreach ($file in Get-ChildItem -LiteralPath $root -Recurse -Filter *.jsonl -File | Where-Object { $_.LastWriteTimeUtc -ge $weekStart.UtcDateTime }) {
        $files++
        foreach ($line in [IO.File]::ReadLines($file.FullName)) {
            if (-not $line.Contains('"type":"assistant"') -or -not $line.Contains('"usage":{')) { continue }
            $m = $rx.id.Match($line); $t = $rx.time.Match($line)
            if (-not $m.Success -or -not $t.Success -or $m.Groups[1].Value -eq '<synthetic>') { continue }
            $time = [DateTimeOffset]::Parse($t.Groups[1].Value)
            if ($time -lt $weekStart) { continue }
            $tail = $line.Substring($line.IndexOf('"usage":{'))
            if ($tail.Length -gt 700) { $tail = $tail.Substring(0, 700) }
            $entry = @{
                model = $m.Groups[1].Value; time = $time
                input = [long]$rx.input.Match($tail).Groups[1].Value; write = [long]$rx.write.Match($tail).Groups[1].Value
                read = [long]$rx.read.Match($tail).Groups[1].Value; output = [long]$rx.output.Match($tail).Groups[1].Value
            }
            $old = $messages[$m.Groups[2].Value]
            if (-not $old -or $entry.output -ge $old.output) { $messages[$m.Groups[2].Value] = $entry }
        }
    }
}

# 3. Totals, per Melbourne day and per model family.
$zone = [TimeZoneInfo]::FindSystemTimeZoneById('AUS Eastern Standard Time')
$days = @{}; $families = @{}
$total = @{ input = 0L; write = 0L; read = 0L; output = 0L; messages = 0 }
foreach ($e in $messages.Values) {
    $total.input += $e.input; $total.write += $e.write; $total.read += $e.read; $total.output += $e.output; $total.messages++
    $day = [TimeZoneInfo]::ConvertTime($e.time, $zone).ToString('yyyy-MM-dd')
    if (-not $days[$day]) { $days[$day] = @{ tokens = 0L; messages = 0 } }
    $days[$day].tokens += $e.input + $e.write + $e.output; $days[$day].messages++
    $family = if ($e.model -match 'opus') { 'Opus' } elseif ($e.model -match 'sonnet') { 'Sonnet' } elseif ($e.model -match 'haiku') { 'Haiku' } elseif ($e.model -match 'fable') { 'Fable' } else { 'Other' }
    if (-not $families[$family]) { $families[$family] = @{ tokens = 0L; messages = 0 } }
    $families[$family].tokens += $e.input + $e.write + $e.output; $families[$family].messages++
}

$result = [ordered]@{
    generatedAt = ToUnix $now
    weekStart = ToUnix $weekStart
    resetAt = if ($resetAt) { ToUnix $resetAt } else { $null }
    plan = $plan
    totals = $total
    days = @($days.Keys | Sort-Object | ForEach-Object { [ordered]@{ date = $_; tokens = $days[$_].tokens; messages = $days[$_].messages } })
    families = @($families.Keys | Sort-Object { -$families[$_].tokens } | ForEach-Object { [ordered]@{ name = $_; tokens = $families[$_].tokens; messages = $families[$_].messages } })
    files = $files
}
$dir = Split-Path -Parent $Out
if ($dir) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
$tmp = "$Out.tmp"
[IO.File]::WriteAllText($tmp, ($result | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding $false))
Move-Item -LiteralPath $tmp -Destination $Out -Force
