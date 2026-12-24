# Helper for tapprove-pending.hta. Two jobs, both write one small JSON file:
#   list    powershell -NoProfile -File tapprove-pending.ps1 -Out <file.json>
#           runs "tapprove pending" and "tapprove show <id>" (read only) and writes the cards waiting for approval.
#   decide  powershell -NoProfile -File tapprove-pending.ps1 -Out <file.json> -Act approve|reject -Id p_xxxx
#           runs "tapprove approve <id>" or "tapprove reject <id>" and writes what Tapprove said.
# A local approve makes Tapprove ask Windows Hello (the owner's own check). This script never bypasses it and uses no
# agent or hook token. It does not open the admin page, a login link or any file under .tapprove.
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$Act = '',
    [string]$Id = '',
    [string]$Reason64 = ''
)
$ErrorActionPreference = 'Stop'
$yesText = [string][char]0x662F; $noText = [string][char]0x5426

# Runs tapprove.exe without a window. Gives { Code; Text; Err }; stops it (and what it started) after $ms.
function RunTapprove($exe, $argList, $ms) {
    $startInfo = New-Object Diagnostics.ProcessStartInfo
    $startInfo.FileName = $exe
    $startInfo.Arguments = $argList
    $startInfo.UseShellExecute = $false; $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true; $startInfo.RedirectStandardError = $true
    $startInfo.StandardOutputEncoding = [Text.Encoding]::UTF8
    $startInfo.StandardErrorEncoding = [Text.Encoding]::UTF8
    $proc = [Diagnostics.Process]::Start($startInfo)
    $outTask = $proc.StandardOutput.ReadToEndAsync()
    $errTask = $proc.StandardError.ReadToEndAsync()
    if (-not $proc.WaitForExit($ms)) {
        try { & taskkill.exe /PID $proc.Id /T /F | Out-Null } catch {}
        throw ('tapprove ' + $argList.Split(' ')[0] + ' did not finish within ' + [int]($ms / 60000) + ' minutes and was stopped')
    }
    $proc.WaitForExit()
    [pscustomobject]@{ Code = $proc.ExitCode; Text = [string]$outTask.Result; Err = [string]$errTask.Result }
}

# Plain text for any JSON value: no braces or quotes, "name: value" for objects.
function ValueText($v) {
    if ($null -eq $v) { return '' }
    if ($v -is [bool]) { if ($v) { return $yesText } else { return $noText } }
    if ($v -is [string]) { return $v }
    if ($v -is [System.Array]) { return (@($v | ForEach-Object { ValueText $_ }) -join '; ') }
    if ($v -is [pscustomobject]) { return (@($v.PSObject.Properties | ForEach-Object { $_.Name + ': ' + (ValueText $_.Value) }) -join ', ') }
    return [string]$v
}

function Money($v) { [string]::Format([Globalization.CultureInfo]::InvariantCulture, '{0:N2}', [double]$v) }

# Writes the result file as pure ASCII (the page reads it as ANSI text): other characters become \uXXXX.
function SaveResult($result) {
    $dir = Split-Path -Parent $Out
    if ($dir) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    $text = [regex]::Replace(($result | ConvertTo-Json -Depth 6), '[^\x00-\x7F]', { param($m) '\u{0:x4}' -f [int][char]$m.Value })
    $tmp = "$Out.tmp"
    [IO.File]::WriteAllText($tmp, $text, (New-Object Text.UTF8Encoding $false))
    Move-Item -LiteralPath $tmp -Destination $Out -Force
}

# install.ts creates this Start Menu link and persists the install dir in User PATH.
# Never execute a shortcut or search the inherited PATH / current directory.
function ResolveTapprove {
    $registered = $null
    try {
        $link = [IO.Path]::Combine([Environment]::GetFolderPath('Programs'), 'Tapprove.lnk')
        if ([IO.File]::Exists($link)) {
            $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut($link)
            $dir = $shortcut.WorkingDirectory
            if ($shortcut.Arguments -eq ('"' + [IO.Path]::Combine($dir, 'open.vbs') + '"')) {
                $registered = $dir
            }
        }
    } catch { } # The shortcut may be missing or unavailable.
    $default = [IO.Path]::Combine([Environment]::GetFolderPath('LocalApplicationData'), 'Programs\Tapprove')
    $userDirs = [Environment]::GetEnvironmentVariable('Path', 'User') -split ';'
    $running = @(Get-Process -Name tapprove -ErrorAction SilentlyContinue | ForEach-Object {
        if ($_.Path) { [IO.Path]::GetDirectoryName($_.Path) }
    })
    # A running process can prioritize a known install, never introduce a new path.
    $known = @($default) + $userDirs
    $active = @($known | Where-Object { $running -contains $_ })
    foreach ($entry in (@($registered) + $active + $known)) {
        $dir = ([string]$entry).Trim().Trim('"').TrimEnd('\')
        if ($dir -notmatch '^[a-z]:\\' -or $dir.Substring(2).Contains(':')) { continue }
        try {
            if ([IO.Path]::GetFullPath($dir) -ne $dir) { continue }
            $exe = [IO.Path]::Combine($dir, 'tapprove.exe')
            if (![IO.File]::Exists($exe) -or ![IO.File]::Exists("$dir\keyring.node") -or
                ![IO.File]::Exists("$dir\sqlite3mc.node") -or ![IO.File]::Exists("$dir\open.vbs")) { continue }
            if ([IO.File]::GetAttributes($exe) -band [IO.FileAttributes]::ReparsePoint) { continue }
            if ([IO.File]::ReadAllLines("$dir\open.vbs") -contains ('exe = "' + $exe + '"')) { return $exe }
        } catch { continue }
    }
    throw 'tapprove.exe was not found'
}

if ($Act) {
    $done = $false; $message = ''
    try {
        if ($Act -cne 'approve' -and $Act -cne 'reject') { throw 'unknown action' }
        if ($Id -cnotmatch '^p_[0-9a-f]+\z') { throw 'bad card id' }
        $tapprove = ResolveTapprove
        $argList = $Act + ' ' + $Id
        if ($Act -ceq 'reject' -and $Reason64) {
            # quotes and line breaks would split the command line; a trailing backslash would swallow the closing quote
            $why = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($Reason64))
            $why = ($why -replace '[\x00-\x1f]', ' ' -replace '"', "'").Trim().TrimEnd('\')
            if ($why) { $argList += ' "--reason=' + $why + '"' }
        }
        $run = RunTapprove $tapprove $argList 180000
        $message = (($run.Text + "`n" + $run.Err).Trim())
        $done = ($run.Code -eq 0)
        if (-not $message) { $message = if ($done) { 'ok' } else { 'exit code ' + $run.Code } }
    } catch { $message = $_.Exception.Message }
    if ($message.Length -gt 400) { $message = $message.Substring(0, 400) }
    SaveResult ([ordered]@{ generatedAt = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds(); act = $Act; id = $Id; ok = $done; message = $message })
    return
}

$cards = @(); $problem = $null
try {
    $tapprove = ResolveTapprove
    $run = RunTapprove $tapprove 'pending' 30000
    if ($run.Code -ne 0) { throw ('tapprove pending failed (exit ' + $run.Code + ')') }
    $json = $run.Text.Trim()
    if (!$json) { throw 'tapprove pending returned no output' }
    $list = ConvertFrom-Json -InputObject $json
    if ($json.StartsWith('{')) { $list = $list.pending }
    if ($list -isnot [array] -or @($list | Where-Object { !$_.id }).Count) {
        throw 'Invalid tapprove pending response'
    }
    $cards = @(@($list) | Where-Object { $_ } | Select-Object -First 12 | ForEach-Object {
        $card = $_
        $detail = $null
        try {
            $showId = [string]$card.id
            if ($showId -cmatch '^p_[0-9a-f]+\z') { $detail = (RunTapprove $tapprove ('show ' + $showId) 30000).Text | ConvertFrom-Json }
        } catch {}
        $rows = New-Object Collections.ArrayList
        $seen = @{}
        $flags = New-Object Collections.ArrayList
        $add = {
            param($key, $value)
            $value = [string]$value
            if ($value.Length -gt 1500) { $value = $value.Substring(0, 1500) }
            if ($value -and ($key -eq 'line' -or -not $seen.ContainsKey($key))) { $seen[$key] = $true; [void]$rows.Add([ordered]@{ k = $key; v = $value }) }
        }
        $reason = ''; $note = ''; $stepUp = $false; $alsoBy = $false; $ruleLabel = ''; $expires = [string]$card.expires_at
        if ($detail) {
            $d = $detail.derived
            if ($d) {
                & $add 'to' (ValueText $d.to)
                & $add 'subject' (ValueText $d.subject)
                & $add 'customer' (ValueText $d.client)
                if ($null -ne $d.total) { & $add 'total' (Money $d.total) }
                if ($null -ne $d.margin) { & $add 'margin' (([string][math]::Round([double]$d.margin * 100)) + '%') }
                foreach ($l in @($d.lines | Select-Object -First 6)) {
                    if (-not $l) { continue }
                    $part = [string]$l.description
                    if ($null -ne $l.qty -and $l.code -ne 'DISCOUNT') { $part += ' x ' + $l.qty }
                    if ($null -ne $l.amount) { $part += ' = ' + (Money $l.amount) }
                    & $add 'line' $part
                }
                & $add 'ledger' (ValueText $d.ledger)
                if ($null -ne $d.bytes) { & $add 'bytes' ([string]$d.bytes) }
                if ($d.client_is_new) { [void]$flags.Add('new_client') }
                if ($d.off_list) { [void]$flags.Add('off_list') }
                if ($d.no_rule) { [void]$flags.Add('no_rule') }
                if ($d.duplicate) { [void]$flags.Add('duplicate') }
                if ($d.gst_ok -eq $false) { [void]$flags.Add('gst_bad') }
                if ($d.gst_without_abn) { [void]$flags.Add('gst_no_abn') }
                if ($d.abn_valid -eq $false) { [void]$flags.Add('abn_bad') }
                if ($d.in_lodged_period) { [void]$flags.Add('lodged') }
                if ($d.overwrites) { [void]$flags.Add('overwrites') }
                if ($d.edited_by_user) { [void]$flags.Add('edited') }
                if ($d.sensitive -and @($d.sensitive).Count) { [void]$flags.Add('sensitive:' + (ValueText $d.sensitive)) }
                if ($d.unread_attachments) { [void]$flags.Add('unread:' + $d.unread_attachments) }
                if ($d.usual_total -and $d.total) {
                    $ratio = [double]$d.total / [double]$d.usual_total
                    if ($ratio -ge 2 -or $ratio -le 0.5) { [void]$flags.Add('unusual:' + [string]::Format([Globalization.CultureInfo]::InvariantCulture, '{0:N1}', $ratio) + ':' + (Money $d.usual_total)) }
                }
            }
            if ($detail.input) { foreach ($prop in $detail.input.PSObject.Properties) { & $add $prop.Name (ValueText $prop.Value) } }
            $reason = [string]$detail.reason; $note = [string]$detail.note; $ruleLabel = [string]$detail.rule_label
            $stepUp = [bool]$detail.step_up; $alsoBy = [bool]$detail.also_by
            if ($detail.expires_at) { $expires = [string]$detail.expires_at }
        }
        [ordered]@{
            id = [string]$card.id
            action = [string]$card.action
            workspace = [string]$card.client
            rule = [string]$card.rule
            ruleLabel = $ruleLabel
            reason = $reason
            note = $note
            expiresAt = $expires
            stepUp = $stepUp
            alsoBy = $alsoBy
            hasDetail = [bool]$detail
            rows = $rows.ToArray()
            flags = $flags.ToArray()
        }
    })
} catch { $problem = $_.Exception.Message }
if ($problem.Length -gt 200) { $problem = $problem.Substring(0, 200) }
SaveResult ([ordered]@{
    generatedAt = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    problem = $problem
    cards = $cards
})
