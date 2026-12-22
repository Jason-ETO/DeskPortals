param(
    [string]$Root = 'D:\Desktop\Obsidian Vault\Duet_Claude_Codex\_handoff',
    [string]$Out = (Join-Path (Split-Path $PSScriptRoot) '.local\task-board.json')
)
$ErrorActionPreference = 'Stop'
# short project name: recorded at dispatch, else read from the sheet text of older tasks
function Get-Dir($recorded, $text) {
    $name = [string]$recorded
    if (-not $name -and [string]$text -match '(?:\u5DE5\u4F5C\u76EE\u5F55\u662F|WorkDir\s*\u662F)\s*([A-Za-z0-9_\-]+)') { $name = $Matches[1] }
    $name -replace '^Duet_Claude_Codex$', 'Duet'
}
function Read-StatusFile($directory, $name) {
    $path = Join-Path $directory $name
    if (Test-Path -LiteralPath $path -PathType Leaf) {
        try { return ([IO.File]::ReadAllText($path) | ConvertFrom-Json) }
        catch { $script:unreadable++ }
    }
}
$unreadable = 0
$problem = ''
$tasks = @()
try {
    $tasks = @(Get-ChildItem -LiteralPath $Root -Directory | Where-Object {
        $_.Name -match '^T-\d+$' -and -not ($_.Attributes -band [IO.FileAttributes]::ReparsePoint)
    } | ForEach-Object {
        $task = Read-StatusFile $_.FullName '任务.json'
        if ($null -ne $task) {
            $result = Read-StatusFile $_.FullName '结果.json'
            $state = Read-StatusFile $_.FullName '状态.json'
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
                dir = Get-Dir $state.work_dir $task.description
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
        foreach ($line in [IO.File]::ReadLines($archive)) {
            if ([string]::IsNullOrWhiteSpace($line)) { continue }
            try { $record = $line | ConvertFrom-Json }
            catch { $unreadable++; continue }
            if ($record.task_id -notmatch '^T-\d+$' -or -not $names.ContainsKey([string]$record.status)) {
                $unreadable++
                continue
            }
            # later lines win; while the task folder exists, only a final row overrides it
            if ($folder[$record.task_id] -and $record.status -notmatch '^(success|partial)$') { continue }
            $executor = $record.executor
            if ($executor -match 'claude') { $executor = 'Claude' }
            elseif ($executor -match 'codex') { $executor = 'Codex' }
            $byId[$record.task_id] = [pscustomobject]@{
                id = $record.task_id
                description = [string]$record.description
                status = $names[[string]$record.status]
                executor = $executor
                dir = Get-Dir $record.work_dir $record.description
                title = [string]$record.title
                started = $record.started_at
                finished = $record.finished_at
            }
        }
    }
} catch { $problem += ' cannot read the archive' }
$tasks = @($byId.Values | Sort-Object id -Descending)
if ($unreadable) { $problem += " $unreadable status files or archive rows cannot be read" }
$data = @{ generatedAt = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds(); problem = $problem; tasks = $tasks }
$folder = Split-Path -Parent $Out
[IO.Directory]::CreateDirectory($folder) | Out-Null
$tmp = "$Out.tmp"
[IO.File]::WriteAllText($tmp, ($data | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
Move-Item -LiteralPath $tmp -Destination $Out -Force

