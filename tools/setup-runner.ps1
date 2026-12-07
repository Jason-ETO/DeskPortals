# One-time setup of the GitHub Actions runner that installs each new build on this PC (decision 2026-12-07).
# Run it in a normal PowerShell window, not in a Claude desktop-app terminal: processes started from that app see a
# redirected %APPDATA%.
#
#   powershell -ExecutionPolicy Bypass -File tools\setup-runner.ps1
#
# The runner runs as you, not elevated, from an HKCU Run value, so it can stop and start DeskPortals. At logon it
# first installs a build that was missed. To remove it: delete the Run value 'deskportals-runner', end the
# Runner.Listener process, delete the folder, and remove the runner in the repository's Settings > Actions > Runners.
param([string]$Repo = 'Jason-ETO/deskportals')
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$root = 'D:\actions-runner-deskportals'   # also named in .github/workflows/build.yml
$app = 'D:\Desktop\deskportals-win-x64'

if (-not (Test-Path (Join-Path $root '.runner'))) {
    $request = [IO.Path]::GetTempFileName()
    try {
        [IO.File]::WriteAllText($request, "protocol=https`nhost=github.com`n`n")
        $credential = cmd /c "git credential fill < `"$request`"" 2>$null
    }
    finally {
        Remove-Item $request -ErrorAction SilentlyContinue
    }
    $token = ($credential | Where-Object { $_ -like 'password=*' } | Select-Object -First 1) -replace '^password=', ''
    if (-not $token) { throw 'No GitHub login stored in Git.' }
    $headers = @{ Authorization = "Bearer $token"; Accept = 'application/vnd.github+json' }

    $release = Invoke-RestMethod 'https://api.github.com/repos/actions/runner/releases/latest'
    $asset = $release.assets | Where-Object { $_.name -match '^actions-runner-win-x64-[\d.]+\.zip$' }
    $zip = Join-Path ([IO.Path]::GetTempPath()) $asset.name
    Write-Host "Downloading $($asset.name)..."
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest $asset.browser_download_url -OutFile $zip -UseBasicParsing
    if ($asset.digest -ne "sha256:$((Get-FileHash $zip -Algorithm SHA256).Hash.ToLower())") {
        throw 'The download does not match its published checksum.'
    }
    New-Item -ItemType Directory $root -Force | Out-Null
    Expand-Archive $zip $root -Force
    Remove-Item $zip

    $registration = Invoke-RestMethod -Method Post -Headers $headers "https://api.github.com/repos/$Repo/actions/runners/registration-token"
    & (Join-Path $root 'config.cmd') --unattended --url "https://github.com/$Repo" --token $registration.token --name "$env:COMPUTERNAME-deskportals" --labels deskportals --replace
    if ($LASTEXITCODE -ne 0) { throw 'Runner configuration failed.' }
}

Copy-Item (Join-Path $PSScriptRoot 'get-latest.ps1') $root -Force
Set-Content (Join-Path $root 'start.ps1') @"
# Written by tools\setup-runner.ps1: catch up on a missed build, then listen for jobs.
try { & '$root\get-latest.ps1' -Dest '$app' -Start *> '$root\catch-up.log' } catch { `$_ | Out-File '$root\catch-up.log' -Append }
& '$root\run.cmd'
"@

$arguments = "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$root\start.ps1`""
Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'deskportals-runner' -Value "powershell.exe $arguments"

if (-not (Get-Process Runner.Listener -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$root\*" })) {
    Start-Process powershell.exe -WindowStyle Hidden -ArgumentList $arguments
}
Write-Host "Runner set up in $root. It starts at each logon."
