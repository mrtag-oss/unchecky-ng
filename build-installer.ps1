[CmdletBinding()]
param(
    [switch]$SelfContained,
    [switch]$NoRestore
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

if (-not $env:DOTNET_CLI_HOME) { $env:DOTNET_CLI_HOME = $env:TEMP }
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:MSBuildEnableWorkloadResolver = 'false'

$localPkgs = Join-Path $root 'obj\pkgs'
$extraArgs = @()
if (Test-Path $localPkgs) {
    $env:NUGET_PACKAGES = $localPkgs
}
if ($NoRestore) { $extraArgs += '--no-restore' }

$payloadDir = Join-Path $root 'obj\installer-payload'
$payloadZip = Join-Path $root 'obj\UncheckyNg.Payload.zip'
$releaseDir = Join-Path $root 'release'
$scFlag = if ($SelfContained) { 'true' } else { 'false' }

Write-Host "=== 1/3 Publishing UncheckyNg.App (win-x64, single-file, self-contained=$scFlag) ==="
if (Test-Path $payloadDir) { Remove-Item -Recurse -Force $payloadDir }
New-Item -ItemType Directory -Force -Path $payloadDir | Out-Null

$appArgs = @(
    'publish', 'src\UncheckyNg.App\UncheckyNg.App.csproj',
    '-c', 'Release',
    '-r', 'win-x64',
    '--self-contained', $scFlag,
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:DebugType=none',
    '-p:DebugSymbols=false',
    '-m:1', '-nr:false',
    '-o', $payloadDir
) + $extraArgs
& dotnet @appArgs
if ($LASTEXITCODE -ne 0) { throw "Failed to publish UncheckyNg.App (exit $LASTEXITCODE)" }

Copy-Item -Force (Join-Path $root 'rules.default.json') (Join-Path $payloadDir 'rules.default.json')
Copy-Item -Force (Join-Path $root 'README.md') (Join-Path $payloadDir 'README.md')

Write-Host "=== 2/3 Packing embedded payload archive ($payloadZip) ==="
if (Test-Path $payloadZip) { Remove-Item -Force $payloadZip }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($payloadDir, $payloadZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host "=== 3/3 Publishing single-file installer (release\UncheckyNg_Setup.exe) ==="
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null

$setupArgs = @(
    'publish', 'src\UncheckyNg.Setup\UncheckyNg.Setup.csproj',
    '-c', 'Release',
    '-r', 'win-x64',
    '--self-contained', $scFlag,
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:DebugType=none',
    '-p:DebugSymbols=false',
    "-p:PayloadZipPath=$payloadZip",
    '-m:1', '-nr:false',
    '-o', $releaseDir
) + $extraArgs
& dotnet @setupArgs
if ($LASTEXITCODE -ne 0) { throw "Failed to publish UncheckyNg.Setup (exit $LASTEXITCODE)" }

$setupExe = Join-Path $releaseDir 'UncheckyNg_Setup.exe'
$fi = Get-Item $setupExe
$hash = (Get-FileHash $setupExe -Algorithm SHA256).Hash
Write-Host ""
Write-Host "Installer ready:"
Write-Host "  Path:   $($fi.FullName)"
Write-Host "  Size:   $([Math]::Round($fi.Length / 1KB, 1)) KB ($($fi.Length) bytes)"
Write-Host "  SHA256: $hash"
