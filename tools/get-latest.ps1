# Downloads the latest master build (the exe files on the 'latest' prerelease, which CI replaces on each green
# master build) into a folder.
# Uses the GitHub login Git already stores (git credential fill), so no separate token is needed.
# If deskportals is running from that folder, it is stopped, updated and started again.
#
#   powershell -ExecutionPolicy Bypass -File tools\get-latest.ps1
#   powershell -ExecutionPolicy Bypass -File tools\get-latest.ps1 -Dest D:\Apps\deskportals
param(
    [string]$Dest = (Join-Path $env:LOCALAPPDATA 'Programs\deskportals'),
    [string]$Repo = 'Jason-ETO/deskportals'
)
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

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
if (-not $token) { throw 'No GitHub login stored in Git. Sign in once (for example with "git fetch" in the repo) and try again.' }
$headers = @{ Authorization = "Bearer $token"; Accept = 'application/vnd.github+json' }
$api = "https://api.github.com/repos/$Repo"

try { $release = Invoke-RestMethod -Headers $headers "$api/releases/tags/latest" }
catch { throw "No 'latest' prerelease found ($($_.Exception.Message)). CI creates it on each green master build." }
$assets = @($release.assets | Where-Object { $_.name -like '*.exe' })
if ($assets.Count -eq 0) { throw "The 'latest' prerelease has no exe files." }
Write-Host "$($release.body) (published $($release.published_at))"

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
    $exe = Join-Path $Dest 'deskportals.exe'
    $running = Get-Process deskportals -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
    if ($running) {
        Write-Host 'Stopping deskportals...'
        $running | Stop-Process -Force
        $running | ForEach-Object { $_.WaitForExit(10000) | Out-Null }
    }

    New-Item -ItemType Directory $Dest -Force | Out-Null
    Copy-Item (Join-Path $temp 'files\*.exe') $Dest -Force
    Write-Host "Installed to $Dest"
    if ($running) {
        # Start it through Explorer, not as a child of this script: run from a Claude desktop-app session,
        # a child process would live in the app's MSIX container and see a redirected %APPDATA% (wrong config).
        Start-Process explorer.exe -ArgumentList "`"$exe`""
        Write-Host 'Started deskportals again (through Explorer). If it does not show your frames, quit it and start it by hand.'
    }
    $other = Get-Process deskportals -ErrorAction SilentlyContinue | Where-Object { $_.Path -ne $exe }
    if ($other) { Write-Host "Note: deskportals is running from $($other[0].Path). Quit it before starting the copy in $Dest." }
}
finally {
    Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue
}
