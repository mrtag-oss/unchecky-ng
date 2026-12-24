[CmdletBinding()]
param(
    [string]$Version = '1.0.0',
    [switch]$SelfContained,
    [switch]$NoRestore
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

if (-not $env:DOTNET_CLI_HOME) { $env:DOTNET_CLI_HOME = $env:TEMP }
if (-not $env:APPDATA) { $env:APPDATA = $env:TEMP }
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
$releaseDir = Join-Path $root 'release'
$scFlag = if ($SelfContained) { 'true' } else { 'false' }

Write-Host "=== 1/2 Publishing UncheckyNg.App (win-x64, single-file, self-contained=$scFlag) ==="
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
Copy-Item -Force (Join-Path $root 'README.ru.md') (Join-Path $payloadDir 'README.ru.md')

Write-Host "=== 2/2 Compiling native Inno Setup 6 installer (release\UncheckyNg_Setup.exe) ==="
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null

$isccCandidates = @(
    'C:\Program Files (x86)\Inno Setup 6\ISCC.exe',
    'C:\Program Files\Inno Setup 6\ISCC.exe',
    (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
)
$iscc = $isccCandidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) {
    $cmd = Get-Command iscc -ErrorAction SilentlyContinue
    if ($cmd) { $iscc = $cmd.Source }
}

if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) was not found. Install it via 'winget install JRSoftware.InnoSetup' (see installer/UncheckyNg.iss)."
}

$issPath = Join-Path $root 'installer\UncheckyNg.iss'
& $iscc "/DMyAppVersion=$Version" $issPath
if ($LASTEXITCODE -ne 0) { throw "ISCC.exe failed (exit $LASTEXITCODE)" }

$setupExe = Join-Path $releaseDir 'UncheckyNg_Setup.exe'
$fi = Get-Item $setupExe
$hash = (Get-FileHash $setupExe -Algorithm SHA256).Hash
Write-Host ""
Write-Host "Installer ready:"
Write-Host "  Path:   $($fi.FullName)"
Write-Host "  Size:   $([Math]::Round($fi.Length / 1KB, 1)) KB ($($fi.Length) bytes)"
Write-Host "  SHA256: $hash"
