# Helper for codex-usage.hta: writes a small JSON file with the Codex plan limits and the token use of the last days.
#   powershell -NoProfile -File codex-usage.ps1 -Out <file.json>
# Limits: "codex app-server" (JSON lines on stdin/stdout), account/rateLimits/read. Codex uses its own sign-in; no token
# is read or passed here. Tokens: the session files in <Codex folder>\sessions and archived_sessions (the folder is
# $env:CODEX_HOME, else ~\.codex). Codex's own daily counts (account/usage/read) lag behind, so they are not used.
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
# DeskPortals keeps the environment it was started with: without this, a CODEX_HOME set afterwards is missing and Codex
# looks in ~\.codex, where it is not signed in
if (-not $env:CODEX_HOME) { $env:CODEX_HOME = [Environment]::GetEnvironmentVariable('CODEX_HOME', 'User') }
$resetCredits = $null
$limits = $null; $problem = $null; $server = $null
try {
    $codex = (Get-Command codex.cmd, codex.exe -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    if (-not $codex) { throw 'codex was not found on PATH' }
    $start = New-Object Diagnostics.ProcessStartInfo
    $start.FileName = $env:ComSpec
    $start.Arguments = '/d /s /c ""' + $codex + '" app-server"'
    $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true; $start.RedirectStandardOutput = $true
    $server = [Diagnostics.Process]::Start($start)
    function Send($line) {
        $bytes = [Text.Encoding]::ASCII.GetBytes($line + "`n")
        $server.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length); $server.StandardInput.BaseStream.Flush()
    }
    # PowerShell may put a byte order mark in front of the first line: spend it on an empty one
    Send ''
    Send '{"id":1,"method":"initialize","params":{"clientInfo":{"name":"deskportals-codex-usage","version":"1"}}}'
    $deadline = [DateTime]::UtcNow.AddSeconds(45)
    while ($true) {
        $read = $server.StandardOutput.ReadLineAsync()
        $left = [int][Math]::Max(0, ($deadline - [DateTime]::UtcNow).TotalMilliseconds)
        if (-not $read.Wait($left)) { throw 'codex app-server did not answer in time' }
        if ($null -eq $read.Result) { throw 'codex app-server stopped' }
        try { $reply = $read.Result | ConvertFrom-Json } catch { continue }
        if ($reply.id -eq 1) {
            Send '{"method":"initialized"}'
            Send '{"id":2,"method":"account/rateLimits/read"}'
        } elseif ($reply.id -eq 2) {
            if ($reply.error) { $problem = [string]$reply.error.message } else {
                $limits = $reply.result.rateLimits
                $resetCredits = $reply.result.rateLimitResetCredits
            }
            break
        }
    }
} catch { $problem = $_.Exception.Message }
finally {
    if ($server) {
        try { $server.StandardInput.Close() } catch { }
        # cmd.exe starts node, which starts codex: end the whole tree if it does not leave by itself
        if (-not $server.WaitForExit(5000)) { & taskkill.exe /T /F /PID $server.Id | Out-Null }
    }
}

# The windows are told apart by their length (300 minutes and 7 days), not by being "primary" or "secondary".
$five = $null; $week = $null
foreach ($window in @($limits.primary, $limits.secondary)) {
    if (-not $window) { continue }
    $entry = [ordered]@{ percent = $window.usedPercent; resetsAt = $window.resetsAt }
    if ($window.windowDurationMins -eq 10080) { $week = $entry } elseif ($window.windowDurationMins -eq 300) { $five = $entry }
}
# Tokens per day of this PC's last 7 days: input that was not cached, plus output. A "token_count" line repeats while
# nothing new was used, so only a changed session total counts.
$since = [DateTime]::Today.AddDays(-6)
$home_ = if ($env:CODEX_HOME) { $env:CODEX_HOME } else { Join-Path $env:USERPROFILE '.codex' }
$days = $null
try {
    $sum = @{}
    foreach ($folder in 'sessions', 'archived_sessions') {
        $root = Join-Path $home_ $folder
        if (-not (Test-Path -LiteralPath $root)) { continue }
        foreach ($file in Get-ChildItem -LiteralPath $root -Recurse -Filter *.jsonl -File | Where-Object { $_.LastWriteTime -ge $since }) {
            # a running Codex session keeps its file open for writing
            $reader = New-Object IO.StreamReader (New-Object IO.FileStream $file.FullName, 'Open', 'Read', 'ReadWrite')
            try {
                $total = -1
                while ($null -ne ($line = $reader.ReadLine())) {
                    if (-not $line.Contains('"token_count"')) { continue }
                    try { $event = $line | ConvertFrom-Json } catch { continue }
                    $info = $event.payload.info
                    if ($event.payload.type -ne 'token_count' -or -not $info -or $info.total_token_usage.total_tokens -eq $total) { continue }
                    $total = $info.total_token_usage.total_tokens
                    $time = ([DateTimeOffset]$event.timestamp).LocalDateTime
                    if ($time -lt $since) { continue }
                    $last = $info.last_token_usage
                    $sum[$time.ToString('yyyy-MM-dd')] += [long]$last.input_tokens - [long]$last.cached_input_tokens + [long]$last.output_tokens
                }
            } finally { $reader.Dispose() }
        }
    }
    $days = @($sum.Keys | Sort-Object | ForEach-Object { [ordered]@{ date = $_; tokens = $sum[$_] } })
} catch { if (-not $problem) { $problem = "session files: $($_.Exception.Message)" } }
if ($problem.Length -gt 200) { $problem = $problem.Substring(0, 200) }
$result = [ordered]@{
    resetCards = @(
        if ($resetCredits.availableCount -gt 0) {
            $nowSeconds = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
            if (!$resetCredits.credits) { $null }
            foreach ($credit in $resetCredits.credits) {
                if ($credit.status -eq 'available' -and ($null -eq $credit.expiresAt -or $credit.expiresAt -gt $nowSeconds)) {
                    $credit.expiresAt
                }
            }
        }
    )
    generatedAt = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    problem = $problem
    planType = $limits.planType
    week = $week
    five = $five
    days = $days
}
$dir = Split-Path -Parent $Out
if ($dir) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
$tmp = "$Out.tmp"
[IO.File]::WriteAllText($tmp, ($result | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding $false))
Move-Item -LiteralPath $tmp -Destination $Out -Force
