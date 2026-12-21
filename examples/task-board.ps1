param(
    [string]$Root = 'D:\Desktop\Obsidian Vault\Duet_Claude_Codex\_handoff',
    [string]$Out = (Join-Path (Split-Path $PSScriptRoot) '.local\task-board.json')
)
$ErrorActionPreference = 'Stop'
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
            $executor = if ($result.agent) { $result.agent } elseif ($state.executor) { $state.executor } else { $task.assigned_to }
            if ($executor -match 'claude') { $executor = 'Claude' }
            elseif ($executor -match 'codex') { $executor = 'Codex' }
            $description = ([string]$task.description -split '[\r\n。！？]', 2)[0]
            [pscustomobject]@{
                id = $_.Name
                description = $description
                status = $status
                executor = $executor
                started = $state.started_at
                finished = $state.finished_at
            }
        }
    })
} catch { $problem = '无法读取任务目录' }
$byId = @{}
foreach ($task in $tasks) { $byId[$task.id] = $task }
try {
    $archive = Join-Path ([IO.DirectoryInfo]$Root).Parent.FullName '记录.jsonl'
    if (Test-Path -LiteralPath $archive -PathType Leaf) {
        foreach ($line in [IO.File]::ReadLines($archive)) {
            if ([string]::IsNullOrWhiteSpace($line)) { continue }
            try { $record = $line | ConvertFrom-Json }
            catch { $unreadable++; continue }
            if ($record.task_id -notmatch '^T-\d+$' -or $record.status -notmatch '^(success|partial)$') {
                $unreadable++
                continue
            }
            $byId[$record.task_id] = [pscustomobject]@{
                id = $record.task_id
                description = ([string]$record.description -split '[\r\n。！？]', 2)[0]
                status = if ($record.status -eq 'partial') { '部分完成' } else { '完成' }
                executor = $record.executor
                started = $record.started_at
                finished = $record.finished_at
            }
        }
    }
} catch { $problem += ' 无法读取归档记录' }
$tasks = @($byId.Values | Sort-Object id -Descending)
if ($unreadable) { $problem += "有 $unreadable 个状态文件或归档条目暂时无法读取" }
$data = @{ generatedAt = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds(); problem = $problem; tasks = $tasks }
$folder = Split-Path -Parent $Out
[IO.Directory]::CreateDirectory($folder) | Out-Null
$tmp = "$Out.tmp"
[IO.File]::WriteAllText($tmp, ($data | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
Move-Item -LiteralPath $tmp -Destination $Out -Force

