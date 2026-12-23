# Run with PowerShell 7 and the .NET 8 SDK. No UI, registry writes or live cache access.
param([string]$Dotnet = 'dotnet')
$ErrorActionPreference = 'Stop'
$base = Join-Path (Split-Path $PSScriptRoot) ".local\bundle-$([guid]::NewGuid())"
$null = New-Item -ItemType Directory -Path $base
Copy-Item "$PSScriptRoot\..\deskportals\BundleCache.cs" $base
@'
<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup>
  <TargetFramework>net8.0-windows</TargetFramework>
  <OutputType>Exe</OutputType><UseWPF>true</UseWPF>
  <ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>
</PropertyGroup>
<ItemGroup><PackageReference Include="Microsoft.Web.WebView2" Version="1.0.2903.40" /></ItemGroup>
</Project>
'@ | Set-Content "$base\deskportals.csproj"
@'
using DeskPortals;
using System.IO;
if (args.Length != 2 || Path.GetTempPath() != args[0] + "\\") return 1;
BundleCache.Trim(args[0], () => args[1] == "busy");
return 0;
'@ | Set-Content "$base\Program.cs"
& $Dotnet publish "$base\deskportals.csproj" -o "$base\pub" -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:NuGetAudit=false
if ($LASTEXITCODE) { throw 'publish failed' }
function Invoke-BundleProbe([string]$Mode = 'idle', [string]$Version = 'pub') {
    $start = [Diagnostics.ProcessStartInfo]::new("$base\$Version\deskportals.exe")
    $start.UseShellExecute = $false
    $start.Environment['TEMP'] = $start.Environment['TMP'] = $base
    $null = $start.Environment.Remove('DOTNET_BUNDLE_EXTRACT_BASE_DIR')
    $start.ArgumentList.Add($base)
    $start.ArgumentList.Add($Mode)
    $p = [Diagnostics.Process]::Start($start)
    $p.WaitForExit()
    if ($p.ExitCode) { throw 'probe failed' }
}
Invoke-BundleProbe
$root = "$base\.net\deskportals"
$current = (Get-ChildItem $root -Directory -ErrorAction Stop).FullName
$dll = "$current\PresentationNative_cor3.dll"
$time = (Get-Item $dll).CreationTimeUtc
$old = "$root\OldBundle001"
Copy-Item $current $old -Recurse
Invoke-BundleProbe busy
if (!(Test-Path $old)) { throw 'busy version removed' }
$lock = [IO.File]::Open("$old\wpfgfx_cor3.dll",'Open','Read','None')
try {
    Invoke-BundleProbe
    if (@(Get-ChildItem $old -File -Recurse).Count -ne 7) { throw 'locked cache changed' }
} finally { $lock.Dispose() }
$unknown = "$root\OtherFiles01"
Copy-Item $current $unknown -Recurse
Set-Content "$unknown\user.txt" 'keep'
$target = "$base\outside"
Copy-Item $current $target -Recurse
$null = New-Item -ItemType Junction -Path "$root\LinkedPath01" -Target $target
Invoke-BundleProbe
if (Test-Path $old) { throw "old cache remains in $root" }
if ((Get-Item $dll).CreationTimeUtc -ne $time) { throw 'current cache not reused' }
foreach ($path in $target,$unknown,"$root\LinkedPath01") {
    if (!(Test-Path "$path\PresentationNative_cor3.dll")) { throw "changed $path" }
}
# Publish a genuinely different bundle, then roll back to the first executable.
& $Dotnet publish "$base\deskportals.csproj" -o "$base\v2" -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:Version=2.0.0 --no-restore
if ($LASTEXITCODE) { throw 'second publish failed' }
Invoke-BundleProbe idle v2
if (Test-Path $current) { throw 'old version retained' }
$next = @(Get-ChildItem $root -Directory | Where-Object Name -NotIn 'OtherFiles01','LinkedPath01')
if ($next.Count -ne 1) { throw 'expected one active version' }
Invoke-BundleProbe
if (!(Test-Path $dll) -or (Test-Path $next[0].FullName)) { throw 'rollback failed' }
Write-Output "PASS $base"
