# Downloads the latest successful master build (CI artifact deskportals-win-x64) and unpacks it into a folder.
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

$run = (Invoke-RestMethod -Headers $headers "$api/actions/runs?branch=master&event=push&status=success&per_page=1").workflow_runs | Select-Object -First 1
if (-not $run) { throw 'No successful master build found.' }
$artifact = (Invoke-RestMethod -Headers $headers "$api/actions/runs/$($run.id)/artifacts").artifacts |
    Where-Object { $_.name -eq 'deskportals-win-x64' -and -not $_.expired } | Select-Object -First 1
if (-not $artifact) { throw "Build $($run.head_sha.Substring(0, 7)) has no deskportals-win-x64 artifact (it may have expired)." }
Write-Host "Build $($run.head_sha.Substring(0, 7)) from $($run.created_at): $($run.display_title)"

$temp = Join-Path ([IO.Path]::GetTempPath()) "deskportals-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory $temp | Out-Null
try {
    $zip = Join-Path $temp 'deskportals-win-x64.zip'
    Write-Host "Downloading $([math]::Round($artifact.size_in_bytes / 1MB)) MB..."
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest -Headers $headers -Uri $artifact.archive_download_url -OutFile $zip -UseBasicParsing
    Expand-Archive $zip (Join-Path $temp 'files')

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
        Start-Process $exe
        Write-Host 'Started deskportals again.'
    }
    $other = Get-Process deskportals -ErrorAction SilentlyContinue | Where-Object { $_.Path -ne $exe }
    if ($other) { Write-Host "Note: deskportals is running from $($other[0].Path). Quit it before starting the copy in $Dest." }
}
finally {
    Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue
}
