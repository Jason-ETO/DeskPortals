# Smoke test for the published app on a Windows CI runner.
# Seeds DeskFrame registry settings, starts deskportals.exe three times and checks the
# import, config.json, state.json and deskportals-cli, then the one-time move of %APPDATA%\deskportals
# next to the exe. Exits 1 if any check fails.
param([string]$PublishDir = "publish")
$ErrorActionPreference = 'Stop'

$exe = Join-Path (Resolve-Path $PublishDir) 'deskportals.exe'
$cli = Join-Path (Resolve-Path $PublishDir) 'deskportals-cli.exe'
$data = (Resolve-Path $PublishDir).Path   # data lives next to deskportals.exe
$appData = Join-Path $env:APPDATA 'deskportals'
$configPath = Join-Path $data 'config.json'
$oldData = Join-Path $env:APPDATA 'DeskFrame'
$regRoot = 'HKCU:\SOFTWARE\DeskFrame'
$runKey = 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run'
$guid = '0f8fad5b-d9cb-469f-a165-70867728950e'
$script:failures = @()

function Check([bool]$ok, [string]$what) {
    if ($ok) { Write-Host "PASS $what" } else { Write-Host "FAIL $what"; $script:failures += $what }
}

function Get-State {
    $out = & $cli state --json 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { throw "deskportals-cli state failed ($LASTEXITCODE): $out" }
    return $out | ConvertFrom-Json
}

function Start-App {
    $p = Start-Process -FilePath $exe -PassThru
    $deadline = (Get-Date).AddSeconds(60)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 500
        if ($p.HasExited) { throw "deskportals.exe exited with code $($p.ExitCode)" }
        & $cli state --json *> $null
        if ($LASTEXITCODE -eq 0) { return $p }
    }
    throw "deskportals did not answer on the pipe within 60 s"
}

function Stop-App($p) {
    Stop-Process -Id $p.Id -Force
    $p.WaitForExit(10000) | Out-Null
    Start-Sleep -Seconds 1
}

function Invoke-Cli {
    & $cli @args 2>&1 | Out-Host
    return $LASTEXITCODE
}

function Get-Frame($state, $name) { $state.frames | Where-Object { $_.name -eq $name } | Select-Object -First 1 }

function Near($a, $b) { [math]::Abs([double]$a - [double]$b) -le 1 }

# --- Seed DeskFrame settings: one folder frame, one file frame, defaults, autostart entry ---
foreach ($item in 'config.json', 'state.json', 'shortcuts', 'iconcache.bin') { Remove-Item (Join-Path $data $item) -Recurse -Force -ErrorAction SilentlyContinue }
Remove-Item $appData -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item $regRoot -Recurse -Force -ErrorAction SilentlyContinue
$docs = Join-Path $env:RUNNER_TEMP 'smoke-docs'
New-Item -ItemType Directory $docs -Force | Out-Null
Set-Content (Join-Path $docs 'a.txt') 'x'
$shortcutOld = Join-Path $oldData $guid
New-Item -ItemType Directory $shortcutOld -Force | Out-Null
Set-Content (Join-Path $shortcutOld 'app.lnk') 'x'

New-Item -Path "$regRoot\Instances\Docs" -Force | Out-Null
New-Item -Path "$regRoot\Instances\$guid" -Force | Out-Null
New-ItemProperty -Path $regRoot -Name 'startOnLogin' -Value 'False' | Out-Null
New-ItemProperty -Path $regRoot -Name 'Opacity' -Value '90' | Out-Null
$frames = @{
    'Docs' = @{ Name = 'Docs'; Folder = $docs; PosX = '100'; PosY = '100'; Width = '300'; Height = '250'; IsLocked = 'False'; TitleText = 'Docs' }
    $guid  = @{ Name = $guid; Folder = $shortcutOld; PosX = '500'; PosY = '100'; Width = '200'; Height = '200'; TitleText = 'File frame' }
}
foreach ($key in $frames.Keys) {
    foreach ($value in $frames[$key].GetEnumerator()) {
        New-ItemProperty -Path "$regRoot\Instances\$key" -Name $value.Key -Value $value.Value | Out-Null
    }
}
if (-not (Test-Path $runKey)) { New-Item -Path $runKey -Force | Out-Null }   # missing on some runner images
New-ItemProperty -Path $runKey -Name 'DeskFrame' -Value 'C:\nowhere\DeskFrame.exe' -Force | Out-Null

try {
    # --- Run 1: first start imports the DeskFrame settings ---
    $app = Start-App
    $state = Get-State
    Check ($state.app.running -eq $true) 'state: app running'
    Check ($state.app.writeCommandsEnabled -eq $false) 'state: write commands off by default'
    Check ($state.frames.Count -eq 2) "state: 2 frames (got $($state.frames.Count))"
    Check ($null -ne (Get-Frame $state 'Docs')) 'state: Docs frame imported'
    Check ($null -ne (Get-Frame $state $guid)) 'state: file frame imported'
    Check (@($state.frames | Where-Object { -not $_.assignedMonitor }).Count -eq 0) 'state: every frame assigned to a monitor'
    Check ($state.monitors.Count -ge 1) "state: monitors listed (got $($state.monitors.Count))"
    Check ($state.errors.Count -eq 0) "state: no errors ($(($state.errors | ForEach-Object { $_.message }) -join ' | '))"
    $docsId = (Get-Frame $state 'Docs').id

    # Folder load times (decision 2026-11-23): items first, then every icon from the worker threads.
    $deadline = (Get-Date).AddSeconds(10)
    do { $load = (Get-Frame (Get-State) 'Docs').lastLoad; if ($null -ne $load.iconsMs) { break }; Start-Sleep -Milliseconds 200 } while ((Get-Date) -lt $deadline)
    Check ($null -ne $load -and $load.items -eq 1) "state: lastLoad lists 1 item (got $($load.items))"
    Check ($null -ne $load.iconsMs -and $load.iconsMs -ge $load.itemsMs) "state: all icons loaded (items $($load.itemsMs) ms, icons $($load.iconsMs) ms)"

    Check (Test-Path $configPath) 'config.json written'
    $config = Get-Content $configPath -Raw | ConvertFrom-Json
    Check ($config.frames.Count -eq 2) 'config.json: 2 frames'
    Check ($config.settings.startOnLogin -eq $false) 'config.json: startOnLogin imported'
    Check ($config.defaults.opacity -eq 90) 'config.json: default style imported'
    Check (-not (Test-Path $regRoot)) 'registry: DeskFrame key deleted'
    Check ($null -eq (Get-ItemProperty -Path $runKey -Name 'DeskFrame' -ErrorAction SilentlyContinue)) 'registry: DeskFrame autostart removed'
    Check (Test-Path (Join-Path $data "shortcuts\$guid\app.lnk")) 'file frame folder moved'
    # state.json is written 500 ms (debounced) after a change, so allow it a moment after the pipe answers.
    $statePath = Join-Path $data 'state.json'
    $deadline = (Get-Date).AddSeconds(5)
    while (-not (Test-Path $statePath) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200 }
    Check (Test-Path $statePath) 'state.json written'
    if (Test-Path $statePath) {
        $fileState = Get-Content $statePath -Raw | ConvertFrom-Json
        Check ($fileState.frames.Count -eq 2 -and $fileState.app.running -eq $true) 'state.json matches the CLI (2 frames, running)'
    }

    Check ((Invoke-Cli frame lock Docs) -eq 1) 'cli: write command refused while off'
    $text = & $cli state 2>&1 | Out-String
    Check ($text -match 'Docs') 'cli: text output lists frames'
    # The icon cache is written 3 s after new icons arrive.
    $cachePath = Join-Path $data 'iconcache.bin'
    $deadline = (Get-Date).AddSeconds(10)
    while (-not (Test-Path $cachePath) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200 }
    Check (Test-Path $cachePath) 'icon cache written next to the exe'
    Stop-App $app

    # --- Run 2: settings load from config.json; write commands enabled ---
    $config = Get-Content $configPath -Raw | ConvertFrom-Json
    $config.settings.allowWriteCommands = $true
    $config | ConvertTo-Json -Depth 20 | Set-Content $configPath
    $app = Start-App
    $state = Get-State
    Check ($state.frames.Count -eq 2) 'restart: 2 frames'
    Check ((Get-Frame $state 'Docs').id -eq $docsId) 'restart: frame id kept'

    Check ((Invoke-Cli frame move Docs 200 150) -eq 0) 'cli: frame move'
    $docsFrame = Get-Frame (Get-State) 'Docs'
    Check ((Near $docsFrame.x 200) -and (Near $docsFrame.y 150)) "cli: frame moved to 200,150 (got $($docsFrame.x),$($docsFrame.y))"

    Check ((Invoke-Cli frame move Docs 10 20 --monitor primary) -eq 0) 'cli: frame move --monitor primary'
    $state = Get-State
    $docsFrame = Get-Frame $state 'Docs'
    $primary = $state.monitors | Where-Object { $_.primary } | Select-Object -First 1
    Check ((Near $docsFrame.offsetX 10) -and (Near $docsFrame.offsetY 20)) "cli: offset 10,20 (got $($docsFrame.offsetX),$($docsFrame.offsetY))"
    Check ($docsFrame.assignedMonitor -eq $primary.id) 'cli: assigned to primary monitor'

    Check ((Invoke-Cli frame lock Docs) -eq 0 -and (Get-Frame (Get-State) 'Docs').locked -eq $true) 'cli: frame lock'
    Check ((Invoke-Cli frame unlock Docs) -eq 0 -and (Get-Frame (Get-State) 'Docs').locked -eq $false) 'cli: frame unlock'
    Check ((Invoke-Cli frame minimize Docs) -eq 0 -and (Get-Frame (Get-State) 'Docs').minimized -eq $true) 'cli: frame minimize'
    Check ((Invoke-Cli frame restore Docs) -eq 0 -and (Get-Frame (Get-State) 'Docs').minimized -eq $false) 'cli: frame restore'
    Check ((Invoke-Cli frame move Nope 1 1) -eq 1) 'cli: unknown frame refused'
    Check ((Invoke-Cli frame move Docs 50000 50000) -eq 1) 'cli: off-screen move refused'
    Start-Sleep -Seconds 2   # let the debounced config.json write finish
    Stop-App $app

    # --- Run 3: the CLI move survived a restart ---
    $app = Start-App
    $docsFrame = Get-Frame (Get-State) 'Docs'
    Check ((Near $docsFrame.offsetX 10) -and (Near $docsFrame.offsetY 20)) "restart: offset kept (got $($docsFrame.offsetX),$($docsFrame.offsetY))"
    Check ((Get-State).errors.Count -eq 0) 'restart: no errors'
    Stop-App $app

    # --- Run 4: settings in %APPDATA%\deskportals (older builds) move next to the exe once ---
    New-Item -ItemType Directory $appData -Force | Out-Null
    # Copy and delete: Move-Item cannot move a folder to another drive (%APPDATA% is on C:, the runner's publish folder on D:).
    Copy-Item (Join-Path $data 'shortcuts') $appData -Recurse
    Remove-Item (Join-Path $data 'shortcuts') -Recurse -Force
    Remove-Item (Join-Path $data 'state.json') -ErrorAction SilentlyContinue
    $config = Get-Content $configPath -Raw | ConvertFrom-Json
    $fileFrame = $config.frames | Where-Object { $_.folder -like "*$guid" }
    $fileFrame.folder = Join-Path $appData "shortcuts\$guid"
    $config | ConvertTo-Json -Depth 20 | Set-Content (Join-Path $appData 'config.json')
    Remove-Item $configPath
    $app = Start-App
    $state = Get-State
    Check ($state.frames.Count -eq 2) "move: 2 frames (got $($state.frames.Count))"
    Check ($state.errors.Count -eq 0) "move: no errors ($(($state.errors | ForEach-Object { $_.message }) -join ' | '))"
    Check (Test-Path $configPath) 'move: config.json next to the exe'
    Check (Test-Path (Join-Path $data "shortcuts\$guid\app.lnk")) 'move: file frame folder next to the exe'
    $config = Get-Content $configPath -Raw | ConvertFrom-Json
    $fileFrame = $config.frames | Where-Object { $_.folder -like "*$guid" }
    Check ($fileFrame.folder -eq (Join-Path $data "shortcuts\$guid")) "move: file frame path rewritten (got $($fileFrame.folder))"
    Check (-not (Test-Path $appData)) 'move: %APPDATA%\deskportals removed'
    Stop-App $app
}
finally {
    $out = Join-Path $env:RUNNER_TEMP 'smoke-data'
    New-Item -ItemType Directory $out -Force | Out-Null
    Copy-Item (Join-Path $data '*.json') $out -ErrorAction SilentlyContinue
    Get-Process deskportals -ErrorAction SilentlyContinue | Stop-Process -Force
}

if ($script:failures.Count -gt 0) {
    Write-Host "$($script:failures.Count) check(s) failed"
    exit 1
}
Write-Host 'All smoke checks passed'
