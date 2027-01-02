[CmdletBinding()]
param(
    [string]$Version = '1.0.11',
    [switch]$SelfContained,
    [switch]$FrameworkDependent,
    [string]$OutputName = 'UncheckyNG_Setup.msi',
    [switch]$NoRestore,
    [switch]$PublishOnly,
    [switch]$SkipPublish,
    [string]$SignThumbprint = '',
    [string]$SignPfxPath = '',
    [SecureString]$SignPfxPassword,
    [string]$TimestampUrl = 'http://timestamp.digicert.com'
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
$wixObjDir  = Join-Path $root 'obj\wix'
$isSelfContained = $SelfContained -or (-not $FrameworkDependent)
$scFlag = if ($isSelfContained) { 'true' } else { 'false' }

function Find-SignTool {
    $cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $kits = 'C:\Program Files (x86)\Windows Kits\10\bin'
    if (Test-Path $kits) {
        $found = Get-ChildItem $kits -Recurse -Filter 'signtool.exe' -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\' } |
            Sort-Object FullName -Descending |
            Select-Object -First 1
        if ($found) { return $found.FullName }
    }
    return $null
}

function Invoke-LocalCodeSign([string[]]$Files) {
    if ([string]::IsNullOrWhiteSpace($SignThumbprint) -and [string]::IsNullOrWhiteSpace($SignPfxPath)) {
        return
    }
    $st = Find-SignTool
    if (-not $st) { throw "signtool.exe not found (install Windows SDK Signing Tools)." }
    foreach ($f in $Files) {
        if (-not (Test-Path $f)) { continue }
        $signArgs = @('sign', '/fd', 'SHA256', '/tr', $TimestampUrl, '/td', 'SHA256')
        $bstr = [IntPtr]::Zero
        try {
            if (-not [string]::IsNullOrWhiteSpace($SignThumbprint)) {
                $signArgs += @('/sha1', $SignThumbprint)
            } else {
                $signArgs += @('/f', $SignPfxPath)
                if ($null -ne $SignPfxPassword -and $SignPfxPassword.Length -gt 0) {
                    $bstr = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($SignPfxPassword)
                    $plainPwd = [System.Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
                    $signArgs += @('/p', $plainPwd)
                }
            }
            $signArgs += $f
            & $st @signArgs
            if ($LASTEXITCODE -ne 0) { throw "signtool.exe failed on $f (exit $LASTEXITCODE)" }
        } finally {
            if ($bstr -ne [IntPtr]::Zero) {
                [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
            }
        }
    }
}

if (-not $SkipPublish) {
    Write-Host "=== 1/2 Publishing UncheckyNG.App (win-x64, standard multi-file, self-contained=$scFlag) ==="
    if (Test-Path $payloadDir) { Remove-Item -Recurse -Force $payloadDir }
    New-Item -ItemType Directory -Force -Path $payloadDir | Out-Null

    $appArgs = @(
        'publish', 'src\UncheckyNG.App\UncheckyNG.App.csproj',
        '-c', 'Release',
        '-r', 'win-x64',
        '--self-contained', $scFlag,
        '-p:PublishSingleFile=false',
        '-p:DebugType=none',
        '-p:DebugSymbols=false',
        "-p:Version=$Version",
        '-m:1', '-nr:false',
        '-o', $payloadDir
    ) + $extraArgs
    if ($isSelfContained) {
        $appArgs += '-p:SatelliteResourceLanguages=en'
    }
    & dotnet @appArgs
    if ($LASTEXITCODE -ne 0) { throw "Failed to publish UncheckyNG.App (exit $LASTEXITCODE)" }

    Get-ChildItem $payloadDir -Filter '*.pdb' -ErrorAction SilentlyContinue | Remove-Item -Force
    Copy-Item -Force (Join-Path $root 'rules.default.json') (Join-Path $payloadDir 'rules.default.json')
    Copy-Item -Force (Join-Path $root 'README.md') (Join-Path $payloadDir 'README.md')
    Copy-Item -Force (Join-Path $root 'README.ru.md') (Join-Path $payloadDir 'README.ru.md')
    if (Test-Path (Join-Path $root 'LICENSE')) {
        Copy-Item -Force (Join-Path $root 'LICENSE') (Join-Path $payloadDir 'LICENSE')
    }

    Invoke-LocalCodeSign @(
        (Join-Path $payloadDir 'UncheckyNG.exe'),
        (Join-Path $payloadDir 'UncheckyNG.dll'),
        (Join-Path $payloadDir 'UncheckyNG.Core.dll')
    )
}

if ($PublishOnly) {
    Write-Host "Payload published to $payloadDir (-PublishOnly)."
    exit 0
}

Write-Host "=== 2/2 Compiling native Windows Installer MSI (release\$OutputName) ==="
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null
New-Item -ItemType Directory -Force -Path $wixObjDir | Out-Null

$wixCmd = Get-Command wix -ErrorAction SilentlyContinue
if (-not $wixCmd) {
    throw "WiX Toolset v5 CLI (wix) was not found. Install it via: dotnet tool install --global wix --version 5.0.2 ; wix extension add -g WixToolset.UI.wixext/5.0.2"
}

$wxsPath    = Join-Path $root 'installer\UncheckyNG.wxs'
$iconPath   = Join-Path $root 'src\UncheckyNG.App\Assets\uncheckyng.ico'
$licenseRtf = Join-Path $root 'installer\License.rtf'
$setupMsi   = Join-Path $releaseDir $OutputName

& wix build $wxsPath `
    -arch x64 `
    -ext WixToolset.UI.wixext `
    -pdbtype none `
    -d "AppVersion=$Version" `
    -d "PayloadDir=$payloadDir" `
    -d "IconPath=$iconPath" `
    -d "LicenseRtfPath=$licenseRtf" `
    -intermediatefolder $wixObjDir `
    -o $setupMsi
if ($LASTEXITCODE -ne 0) { throw "wix build failed (exit $LASTEXITCODE)" }

Invoke-LocalCodeSign @($setupMsi)

$fi = Get-Item $setupMsi
$hash = (Get-FileHash $setupMsi -Algorithm SHA256).Hash
Write-Host ""
Write-Host "Installer ready:"
Write-Host "  Path:   $($fi.FullName)"
Write-Host "  Size:   $([Math]::Round($fi.Length / 1KB, 1)) KB ($($fi.Length) bytes)"
Write-Host "  SHA256: $hash"
