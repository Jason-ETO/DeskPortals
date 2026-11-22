# Builds deskportals from this checkout with the .NET 8 SDK, for testing a branch before CI publishes it.
# The build needs the .NET 8 Desktop Runtime to run (no Visual Studio, no Windows SDK).
#
#   powershell -ExecutionPolicy Bypass -File tools\build-local.ps1
#   powershell -ExecutionPolicy Bypass -File tools\build-local.ps1 -Dest D:\Desktop\deskportals-win-x64\deskportals-test
#
# Get the SDK once (about 285 MB, no admin rights):
#   & ([scriptblock]::Create((iwr -UseBasicParsing https://dot.net/v1/dotnet-install.ps1))) -Channel 8.0 -InstallDir D:\Desktop\deskportals-win-x64\dotnet -NoPath
param(
    [string]$Dest = (Join-Path $PSScriptRoot '..\artifacts\local'),
    [string]$Dotnet = 'D:\Desktop\deskportals-win-x64\dotnet\dotnet.exe'
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Dotnet)) { $Dotnet = 'dotnet' }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

# CsWinRTGenerateProjection=false: the CsWinRT package would otherwise look for the Windows SDK
# (Windows Kits), which is not installed here; the app does not use the generated projection.
& $Dotnet build (Join-Path $PSScriptRoot '..\deskportals\deskportals.csproj') -c Release -o $Dest -v q -nologo `
    -p:CsWinRTGenerateProjection=false
if ($LASTEXITCODE -ne 0) { throw "Build failed (exit $LASTEXITCODE)." }
Write-Host "Built to $((Resolve-Path $Dest).Path)\deskportals.exe"
Write-Host 'Quit any running deskportals first: only one copy runs at a time. This build keeps its own settings next to its exe,'
Write-Host 'but if %APPDATA%\deskportals still exists (the installed copy has not started since data moved next to the exe), its first start moves those settings here.'
