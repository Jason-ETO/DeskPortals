param(
    [string]$Root = 'D:\Desktop\Obsidian Vault\Duet_Claude_Codex\_handoff',
    [string]$Out = (Join-Path (Split-Path $PSScriptRoot) '.local\task-board.json')
)
$ErrorActionPreference = 'Stop'
function Get-Dir($recorded, $title, $description) {
    foreach ($source in 'record', 'description') {
        $value = $recorded
        if ($source -eq 'description') {
            if ([string]$description -notmatch '(?:\u5DE5\u4F5C\u76EE\u5F55\u662F|WorkDir\s*\u662F)\s*([A-Za-z0-9_\-]+)') { break }
            $value = $Matches[1]
        }
        $name = (([string]$value).Trim().TrimEnd('\','/') -split '[\\/]')[-1]
        if ($name -eq 'Obsidian Vault') { break }
        if ($name -and $name -notmatch '^(T-\d+$|wt-)') {
            return ($name -replace '^Duet_Claude_Codex$', 'Duet')
        }
    }
    # ASCII boundaries allow a project name directly beside Chinese text.
    if ([string]$title -match '(?<![a-z0-9_])(Tapprove|ADIS|DeskPortals|Duet)(?![a-z0-9_])') {
        return $Matches[1]
    }
    return '-'
}
function Read-StatusFile($directory, $name) {
    $path = Join-Path $directory $name
    if (Test-Path -LiteralPath $path -PathType Leaf) {
        try { return ([IO.File]::ReadAllText($path) | ConvertFrom-Json) }
        catch { $script:unreadable++ }
    }
}
$unreadable = 0
# a running task with no update for this long is flagged as stuck
$staleHours = 3
$previous = @{}
try { foreach ($task in ([IO.File]::ReadAllText($Out) | ConvertFrom-Json).tasks) { $previous[$task.id] = $task } } catch {}
$problem = ''
$tasks = @()
$needsDir = @{}
try {
    $tasks = @(Get-ChildItem -LiteralPath $Root -Directory | Where-Object {
        $_.Name -match '^T-\d+$' -and -not ($_.Attributes -band [IO.FileAttributes]::ReparsePoint)
    } | ForEach-Object {
        $task = Read-StatusFile $_.FullName '任务.json'
        if ($null -ne $task) {
            $result = Read-StatusFile $_.FullName '结果.json'
            $state = Read-StatusFile $_.FullName '状态.json'
            $needsDir[$_.Name] = [string]::IsNullOrWhiteSpace($state.work_dir)
            $status = if ($result.status -match '^(waiting_approval|waiting|blocked)$' -or $task.status -eq 'waiting_approval') { '等 Jason' }
                elseif ($result.status -eq 'success') { '完成' }
                elseif ($result.status -match '^(failed|failure|error)$') { '失败' }
                elseif ($state.status) { $state.status }
                elseif ($task.status -eq 'completed') { '完成' }
                elseif ($task.status -match '^(failed|failure)$') { '失败' }
                elseif ($task.status -match '^(running|in_progress)$') { '进行中' }
                else { '排队' }
            # it has run but has not been accepted yet (no 结果.json)
            if (-not $result -and $status -match '完成$') { $status = '待验收' }
            $executor = if ($result.agent) { $result.agent } elseif ($state.executor) { $state.executor } else { $task.assigned_to }
            if ($executor -match 'claude') { $executor = 'Claude' }
            elseif ($executor -match 'codex') { $executor = 'Codex' }
            [pscustomobject]@{
                id = $_.Name
                description = [string]$(if ($result.summary) { $result.summary } else { $task.description })
                status = $status
                executor = $executor
                dir = Get-Dir $state.work_dir $task.title $task.description
                depends_on = @($task.depends_on | Where-Object { $_ -cmatch "^T-\d+$" })
                title = [string]$task.title
                started = $state.started_at
                finished = $state.finished_at
            }
        }
    })
} catch { $problem = 'cannot read the task folder' }
$folder = @{}
foreach ($task in $tasks) { $folder[$task.id] = $true }
$names = @{ success = '完成'; partial = '部分完成'; running = '进行中'; waiting = '等 Jason'; review = '待验收'; failed = '失败' }
$byId = @{}
foreach ($task in $tasks) { $byId[$task.id] = $task }
try {
    $archive = Join-Path ([IO.DirectoryInfo]$Root).Parent.FullName '记录.jsonl'
    if (Test-Path -LiteralPath $archive -PathType Leaf) {
        # read in one go, so a writer is not locked out while the rows are parsed
        foreach ($line in [IO.File]::ReadAllLines($archive)) {
            if ([string]::IsNullOrWhiteSpace($line)) { continue }
            try { $record = $line | ConvertFrom-Json }
            catch { $unreadable++; continue }
            if ($record.task_id -notmatch '^T-\d+$' -or -not $names.ContainsKey([string]$record.status)) {
                $unreadable++
                continue
            }
            # later lines win; while the task folder exists, only a final row overrides it
            if ($folder[$record.task_id] -and $record.status -notmatch '^(success|partial)$') {
                if ($needsDir[$record.task_id] -and -not [string]::IsNullOrWhiteSpace($record.work_dir)) {
                    $row = $byId[$record.task_id]
                    $row.dir = Get-Dir $record.work_dir $row.title $row.description
                }
                continue
            }
            $needsDir.Remove($record.task_id)
            $executor = $record.executor
            if ($executor -match 'claude') { $executor = 'Claude' }
            elseif ($executor -match 'codex') { $executor = 'Codex' }
            $links = $record.depends_on
            if ($null -eq $links) { $links = $byId[$record.task_id].depends_on }
            $byId[$record.task_id] = [pscustomobject]@{
                depends_on = @($links | Where-Object { $_ -cmatch "^T-\d+$" })
                id = $record.task_id
                description = [string]$record.description
                status = $names[[string]$record.status]
                executor = $executor
                dir = Get-Dir $record.work_dir $record.title $record.description
                title = [string]$record.title
                started = $record.started_at
                finished = $record.finished_at
            }
        }
    }
} catch {
    # a program is writing it: keep the last result, so archived tasks do not vanish
    $problem += ' cannot read the archive'
    foreach ($id in $previous.Keys) { if (-not $folder[$id] -or $previous[$id].status -match '完成$') { $byId[$id] = $previous[$id] } }
}
$tasks = @($byId.Values | Sort-Object id -Descending)
# last update: the start, the moment the board saw it running again, or a newer file in the task folder
foreach ($task in $tasks) {
    $updated = $null
    $stale = $false
    if ($task.status -eq '进行中') {
        $old = $previous[$task.id]
        $updated = if ($old.status -eq '进行中' -and $old.updated) { $old.updated }
            elseif ($old -and $old.status -ne '进行中') { [DateTimeOffset]::Now.ToString('o') }
            else { $task.started }
        $last = [DateTimeOffset]::MinValue
        [void][DateTimeOffset]::TryParse([string]$updated, [ref]$last)
        if ($folder[$task.id]) {
            foreach ($file in Get-ChildItem -LiteralPath (Join-Path $Root $task.id) -File -ErrorAction SilentlyContinue) {
                if ([DateTimeOffset]$file.LastWriteTime -gt $last) { $last = [DateTimeOffset]$file.LastWriteTime; $updated = $last.ToString('o') }
            }
        }
        $stale = $last -gt [DateTimeOffset]::MinValue -and ([DateTimeOffset]::Now - $last).TotalHours -ge $staleHours
    }
    $task | Add-Member -NotePropertyName updated -NotePropertyValue $updated -Force
    $task | Add-Member -NotePropertyName stale -NotePropertyValue $stale -Force
}
if ($unreadable) { $problem += " $unreadable status files or archive rows cannot be read" }
# the files behind this result: the page runs this script again when one of them changes
$watch = @($archive) + @($folder.Keys | Sort-Object | ForEach-Object {
    foreach ($name in '任务.json', '状态.json', '结果.json') { Join-Path (Join-Path $Root $_) $name }
})
$data = @{ generatedAt = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds(); problem = $problem; tasks = $tasks; watch = $watch }
$folder = Split-Path -Parent $Out
[IO.Directory]::CreateDirectory($folder) | Out-Null
$tmp = "$Out.tmp"
[IO.File]::WriteAllText($tmp, ($data | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
Move-Item -LiteralPath $tmp -Destination $Out -Force

