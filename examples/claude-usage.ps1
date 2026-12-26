# Helper for claude-usage.hta: adds up the last 7 days' Claude Code token use from the local transcripts and writes a small
# JSON file for the page to read. A page cannot list folders or read big files itself, so the page starts this script.
#   powershell -NoProfile -File claude-usage.ps1 -Out <file.json>
# Runs "claude -p /usage" first (refreshes the saved plan limits), then reads <Claude config folder>\.claude.json and
# <Claude config folder>\projects\**\*.jsonl
# (the config folder is $env:CLAUDE_CONFIG_DIR, else ~\.claude).
# In claude-reset-card.txt beside -Out, add one expiry per card and remove its line after use.
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$now = [DateTimeOffset]::UtcNow
$cfg = if ($env:CLAUDE_CONFIG_DIR) { $env:CLAUDE_CONFIG_DIR } else { Join-Path $env:USERPROFILE '.claude' }
$epoch = [DateTimeOffset]'1970-01-01T00:00:00Z'
function ToUnix($t) { [long][Math]::Floor(($t - $epoch).TotalSeconds) }

# 0. Ask Claude Code for fresh numbers: "claude -p /usage" prints the session and week percentages. It uses Claude Code's
#    own sign-in (its files in the config folder); no token is read or passed here. If it fails (signed out, offline, too
#    slow), step 1 simply reads the older reading Claude Code saved in .claude.json.
$live = $null; $liveNote = $null
try {
    $claude = (Get-Command claude -ErrorAction SilentlyContinue).Source
    if (-not $claude) { $claude = Join-Path $env:USERPROFILE '.local\bin\claude.exe' }
    if (Test-Path -LiteralPath $claude) {
        $run = Start-Process -FilePath $claude -ArgumentList '-p', '/usage' -WindowStyle Hidden -PassThru `
            -RedirectStandardOutput "$env:TEMP\claude-usage-fetch.txt" -RedirectStandardError "$env:TEMP\claude-usage-fetch.err"
        if (-not $run.WaitForExit(60000)) { $run.Kill() }
        $text = Get-Content -LiteralPath "$env:TEMP\claude-usage-fetch.txt" -Raw -ErrorAction SilentlyContinue
        $week = [regex]::Match("$text", 'Current week \(all models\):\s*(\d+)% used(?:\s*\S\s*resets ([A-Za-z]{3} \d{1,2}), (\d{1,2})(?::(\d{2}))?([ap]m))?')
        $session = [regex]::Match("$text", 'Current session:\s*(\d+)% used')
        if ($week.Success) { $live = @{ week = [int]$week.Groups[1].Value; session = if ($session.Success) { [int]$session.Groups[1].Value } else { $null }; reset = $null } }
        else {
            $err = Get-Content -LiteralPath "$env:TEMP\claude-usage-fetch.err" -Raw -ErrorAction SilentlyContinue
            $liveNote = ("claude -p /usage: no weekly line (" + ("$text $err").Trim() + ")") -replace '\s+', ' '
            if ($liveNote.Length -gt 200) { $liveNote = $liveNote.Substring(0, 200) }
        }
        if ($live -and $week.Groups[2].Success) {
            # "resets Dec 21, 4am (Australia/Sydney)": the weekly reset itself, so a failed .claude.json read does not matter
            try {
                $hour = [int]$week.Groups[3].Value % 12 + $(if ($week.Groups[5].Value -eq 'pm') { 12 } else { 0 })
                $minute = if ($week.Groups[4].Success) { [int]$week.Groups[4].Value } else { 0 }
                $zoneLive = [TimeZoneInfo]::FindSystemTimeZoneById('AUS Eastern Standard Time')
                $local = [datetime]::ParseExact($week.Groups[2].Value + ' ' + [DateTime]::UtcNow.Year, 'MMM d yyyy', [Globalization.CultureInfo]::InvariantCulture).AddHours($hour).AddMinutes($minute)
                $when = [DateTimeOffset]::new($local, $zoneLive.GetUtcOffset($local))
                if ($when -lt $now.AddDays(-1)) { $when = $when.AddYears(1) }
                $live.reset = $when
            } catch { }
        }
    } else { $liveNote = 'claude.exe not found' }
} catch { $liveNote = "claude -p /usage failed: $($_.Exception.Message)" }

# 1. Claude Code's own copy of the plan limits (.claude.json > cachedUsageUtilization). It is only rewritten when Claude Code
#    fetches /usage, so it can be old; the page shows how old.
$plan = $null; $resetAt = $null
try {
    # .claude.json is rewritten all the time by running Claude sessions, so a read can hit a half-written file: try again
    $cache = $null
    foreach ($try in 1..4) {
        try { $cache = (Get-Content -LiteralPath (Join-Path $cfg '.claude.json') -Raw -Encoding UTF8 | ConvertFrom-Json).cachedUsageUtilization; break }
        catch { Start-Sleep -Milliseconds 300 }
    }
    if ($cache -and $cache.utilization.seven_day) {
        $seven = $cache.utilization.seven_day; $five = $cache.utilization.five_hour
        # Claude Code saves no reset time for the 5-hour limit while no 5-hour window is running (session at 0%).
        $fiveReset = if ($five -and $five.resets_at) { ToUnix ([DateTimeOffset]$five.resets_at) } else { $null }
        $plan = [ordered]@{
            fetchedAt = [long][Math]::Floor($cache.fetchedAtMs / 1000)
            sevenDayPercent = $seven.utilization; sevenDayResetsAt = ToUnix ([DateTimeOffset]$seven.resets_at)
            fiveHourPercent = if ($five) { $five.utilization } else { $null }; fiveHourResetsAt = $fiveReset
        }
        # The weekly reset repeats every 7 days at the same moment, so an old reading still gives the next one.
        $resetAt = [DateTimeOffset]$seven.resets_at
        while ($resetAt -le $now) { $resetAt = $resetAt.AddDays(7) }
    }
} catch { $plan = $null }
if ($live -and -not $resetAt -and $live.reset) { $resetAt = $live.reset }
if ($live -and $resetAt) {
    # fresh numbers from step 0 count as read now, for the current week
    $plan = [ordered]@{
        fetchedAt = ToUnix $now; sevenDayPercent = $live.week; sevenDayResetsAt = ToUnix $resetAt
        fiveHourPercent = $live.session; fiveHourResetsAt = if ($plan) { $plan.fiveHourResetsAt } else { $null }
    }
}
$weekStart = if ($resetAt) { $resetAt.AddDays(-7) } else { $now.AddDays(-7) }

# 2. Tokens in the transcripts of the last 7 days, today included (not the limit's week, which starts at its reset). A reply is written more than once while it streams, so keep one entry
#    per message id (the one with the most output).
$rx = @{
    id = [regex]'"message":\{"model":"([^"]*)","id":"([^"]+)"'
    time = [regex]'"timestamp":"([^"]+)"'
    input = [regex]'"usage":\{"input_tokens":(\d+)'
    write = [regex]'"cache_creation_input_tokens":(\d+)'
    read = [regex]'"cache_read_input_tokens":(\d+)'
    output = [regex]'"output_tokens":(\d+)'
}
$since = [DateTimeOffset][DateTime]::Today.AddDays(-6)
$messages = @{}
$files = 0
$root = Join-Path $cfg 'projects'
if (Test-Path -LiteralPath $root) {
    foreach ($file in Get-ChildItem -LiteralPath $root -Recurse -Filter *.jsonl -File | Where-Object { $_.LastWriteTimeUtc -ge $since.UtcDateTime }) {
        $files++
        foreach ($line in [IO.File]::ReadLines($file.FullName)) {
            if (-not $line.Contains('"type":"assistant"') -or -not $line.Contains('"usage":{')) { continue }
            $m = $rx.id.Match($line); $t = $rx.time.Match($line)
            if (-not $m.Success -or -not $t.Success -or $m.Groups[1].Value -eq '<synthetic>') { continue }
            $time = [DateTimeOffset]::Parse($t.Groups[1].Value)
            if ($time -lt $since) { continue }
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
    resetCards = @(
        try {
            $cardFile = Join-Path (Split-Path -Parent $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)) 'claude-reset-card.txt'
            foreach ($line in [IO.File]::ReadAllLines($cardFile)) {
                $expiry = [DateTimeOffset]::MinValue
                if ($line.TrimStart().StartsWith('#')) { continue }
                if ([DateTimeOffset]::TryParse($line, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::AllowWhiteSpaces, [ref]$expiry) -and $expiry -gt $now) {
                    ToUnix $expiry
                }
            }
        } catch { # Optional file missing or unreadable.
        }
    )
    generatedAt = ToUnix $now
    weekStart = ToUnix $weekStart
    resetAt = if ($resetAt) { ToUnix $resetAt } else { $null }
    plan = $plan
    liveNote = $liveNote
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
