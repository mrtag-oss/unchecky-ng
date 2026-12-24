[CmdletBinding()]
param(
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
$payloadZip = Join-Path $root 'obj\UncheckyNg.Payload.zip'
$innerSetupDir = Join-Path $root 'obj\setup-inner'
$innerSetupGz = Join-Path $root 'obj\UncheckyNg.Setup.Inner.exe.gz'
$releaseDir = Join-Path $root 'release'
$scFlag = if ($SelfContained) { 'true' } else { 'false' }
$totalSteps = if ($SelfContained) { 3 } else { 4 }

Write-Host "=== 1/$totalSteps Publishing UncheckyNg.App (win-x64, single-file, self-contained=$scFlag) ==="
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

Write-Host "=== 2/$totalSteps Packing embedded payload archive ($payloadZip) ==="
if (Test-Path $payloadZip) { Remove-Item -Force $payloadZip }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($payloadDir, $payloadZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null
$setupOutDir = if ($SelfContained) { $releaseDir } else { $innerSetupDir }
if (-not $SelfContained) {
    if (Test-Path $innerSetupDir) { Remove-Item -Recurse -Force $innerSetupDir }
    New-Item -ItemType Directory -Force -Path $innerSetupDir | Out-Null
}

Write-Host "=== 3/$totalSteps Publishing UncheckyNg.Setup (self-contained=$scFlag) ==="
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
    '-o', $setupOutDir
) + $extraArgs
& dotnet @setupArgs
if ($LASTEXITCODE -ne 0) { throw "Failed to publish UncheckyNg.Setup (exit $LASTEXITCODE)" }

$setupExe = Join-Path $releaseDir 'UncheckyNg_Setup.exe'

if (-not $SelfContained) {
    Write-Host "=== 4/$totalSteps Compiling .NET 10 Runtime Bootstrapper (.NET Framework 4.8 -> release\UncheckyNg_Setup.exe) ==="
    $innerExe = Join-Path $innerSetupDir 'UncheckyNg_Setup.exe'
    if (-not (Test-Path $innerExe)) { throw "Inner setup executable not found: $innerExe" }

    if (Test-Path $innerSetupGz) { Remove-Item -Force $innerSetupGz }
    $inStream = [System.IO.File]::OpenRead($innerExe)
    try {
        $outStream = [System.IO.File]::Create($innerSetupGz)
        try {
            $gz = New-Object System.IO.Compression.GZipStream($outStream, [System.IO.Compression.CompressionLevel]::Optimal)
            try { $inStream.CopyTo($gz) } finally { $gz.Dispose() }
        } finally { $outStream.Dispose() }
    } finally { $inStream.Dispose() }

    $csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path $csc)) { throw "Built-in Windows .NET Framework 4.x compiler not found at $csc" }

    $bootSrc = Join-Path $root 'src\UncheckyNg.Bootstrapper\Program.cs'
    $bootManifest = Join-Path $root 'src\UncheckyNg.Bootstrapper\app.manifest'
    $iconPath = Join-Path $root 'src\UncheckyNg.App\Assets\uncheckyng.ico'

    $cscArgs = @(
        '/nologo',
        '/target:winexe',
        '/platform:x64',
        '/optimize+',
        "/out:$setupExe",
        "/win32icon:$iconPath",
        "/win32manifest:$bootManifest",
        "/resource:$innerSetupGz,UncheckyNg.Setup.Inner.exe.gz",
        '/r:System.dll',
        '/r:System.Core.dll',
        '/r:System.Drawing.dll',
        '/r:System.Windows.Forms.dll',
        $bootSrc
    )
    & $csc @cscArgs
    if ($LASTEXITCODE -ne 0) { throw "Failed to compile .NET Runtime bootstrapper (exit $LASTEXITCODE)" }
}

$fi = Get-Item $setupExe
$hash = (Get-FileHash $setupExe -Algorithm SHA256).Hash
Write-Host ""
Write-Host "Installer ready:"
Write-Host "  Path:   $($fi.FullName)"
Write-Host "  Size:   $([Math]::Round($fi.Length / 1KB, 1)) KB ($($fi.Length) bytes)"
Write-Host "  SHA256: $hash"
