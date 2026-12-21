# Downloads the latest master build (the exe files on the 'latest' prerelease, which CI replaces on each green
# master build) into a folder.
# Uses $env:GITHUB_TOKEN when set (the workflow's install job), else the GitHub login Git already stores
# (git credential fill), so no separate token is needed.
# If deskportals is running from that folder, it is stopped, updated and started again; -Start starts it even if it
# was not running. A started build that does not answer is rolled back (previous exe files and config.json), and that
# build is not installed again. Does nothing when the folder already has the latest build.
#
#   powershell -ExecutionPolicy Bypass -File tools\get-latest.ps1
#   powershell -ExecutionPolicy Bypass -File tools\get-latest.ps1 -Dest D:\Apps\deskportals
param(
    [string]$Dest = (Join-Path $env:LOCALAPPDATA 'Programs\deskportals'),
    [string]$Repo = 'Jason-ETO/deskportals',
    [switch]$Start
)
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$token = $env:GITHUB_TOKEN
if (-not $token) {
    # Feed "git credential fill" from a file through cmd: input piped from Windows PowerShell does not reach it
    # intact ("missing protocol field"). The file holds only the protocol and host, no secret.
    $request = [IO.Path]::GetTempFileName()
    try {
        [IO.File]::WriteAllText($request, "protocol=https`nhost=github.com`n`n")
        $credential = cmd /c "git credential fill < `"$request`"" 2>$null
    }
    finally {
        Remove-Item $request -ErrorAction SilentlyContinue
    }
    $token = ($credential | Where-Object { $_ -like 'password=*' } | Select-Object -First 1) -replace '^password=', ''
}
if (-not $token) { throw 'No GitHub login stored in Git. Sign in once (for example with "git fetch" in the repo) and try again.' }
$headers = @{ Authorization = "Bearer $token"; Accept = 'application/vnd.github+json' }
$api = "https://api.github.com/repos/$Repo"

try { $release = Invoke-RestMethod -Headers $headers "$api/releases/tags/latest" }
catch { throw "No 'latest' prerelease found ($($_.Exception.Message)). CI creates it on each green master build." }
$assets = @($release.assets | Where-Object { $_.name -like '*.exe' })
if ($assets.Count -eq 0) { throw "The 'latest' prerelease has no exe files." }
Write-Host "$($release.body) (published $($release.published_at))"

$build = $release.target_commitish
$exe = Join-Path $Dest 'deskportals.exe'
$cli = Join-Path $Dest 'deskportals-cli.exe'
$installed = Join-Path $Dest 'installed.txt'
$rejected = Join-Path $Dest 'rejected.txt'
if ((Test-Path $exe) -and (Test-Path $installed) -and (Get-Content $installed) -eq $build) {
    Write-Host 'Already installed.'
    return
}
if ((Test-Path $rejected) -and (Get-Content $rejected) -eq $build) {
    Write-Host 'This build did not start here before; waiting for a newer one.'
    return
}

function Get-Running { Get-Process deskportals -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } }
function Stop-Running {
    $p = Get-Running
    if ($p) {
        Write-Host 'Stopping deskportals...'
        # Ask it to quit, so it removes its tray icon; kill what is left (an older build does not know "quit").
        try { & $cli quit 2>$null | Out-Null } catch { }
        if ($LASTEXITCODE -eq 0) { $p | ForEach-Object { $_.WaitForExit(10000) | Out-Null } }
        $p | Where-Object { -not $_.HasExited } | Stop-Process -Force
        $p | ForEach-Object { $_.WaitForExit(10000) | Out-Null }
    }
}
# Start it through Explorer, not as a child of this script: run from a Claude desktop-app session, a child would
# live in the app's MSIX container and see a redirected %APPDATA% (wrong config), and the Actions runner ends its
# job's child processes.
function Start-App { Start-Process explorer.exe -ArgumentList "`"$exe`"" }
# True once the app from this folder answers deskportals-cli and is still running 10 seconds later.
function Test-Started {
    $deadline = (Get-Date).AddSeconds(60)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 2
        # try/catch: CLI output on stderr is an error under ErrorActionPreference Stop.
        try { $state = & $cli state --json 2>$null | Out-String | ConvertFrom-Json } catch { continue }
        if (-not $state -or (Get-Running).Id -notcontains $state.app.processId) { continue }
        Start-Sleep -Seconds 10
        return [bool](Get-Running)
    }
    return $false
}

$temp = Join-Path ([IO.Path]::GetTempPath()) "deskportals-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory $temp | Out-Null
try {
    $files = New-Item -ItemType Directory (Join-Path $temp 'files')
    $ProgressPreference = 'SilentlyContinue'
    $download = @{ Authorization = "Bearer $token"; Accept = 'application/octet-stream' }
    foreach ($asset in $assets) {
        Write-Host "Downloading $($asset.name) ($([math]::Round($asset.size / 1MB)) MB)..."
        Invoke-WebRequest -Headers $download -Uri $asset.url -OutFile (Join-Path $files.FullName $asset.name) -UseBasicParsing
    }

    # Stop a copy running from the target folder so its exe can be replaced.
    $wasRunning = [bool](Get-Running)
    Stop-Running

    New-Item -ItemType Directory $Dest -Force | Out-Null
    $kept = @($exe, $cli, (Join-Path $Dest 'config.json')) | Where-Object { Test-Path $_ }
    $kept | ForEach-Object { Copy-Item $_ "$_.prev" -Force }
    Copy-Item (Join-Path $temp 'files\*.exe') $Dest -Force
    Write-Host "Installed to $Dest"
    if ($wasRunning -or $Start) {
        Start-App
        if (-not (Test-Started)) {
            Stop-Running
            $kept | ForEach-Object { Copy-Item "$_.prev" $_ -Force }
            Set-Content $rejected $build
            if (Test-Path $exe) { Start-App }
            throw 'The new build did not start; the previous one was restored.'
        }
        Write-Host 'DeskPortals is running the new build.'
    }
    Set-Content $installed $build
    $other = Get-Process deskportals -ErrorAction SilentlyContinue | Where-Object { $_.Path -ne $exe }
    if ($other) { Write-Host "Note: deskportals is running from $($other[0].Path). Quit it before starting the copy in $Dest." }
}
finally {
    Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue
}
