<#
.SYNOPSIS
    Builds a Release MSIX for PicZipVu, self-signs it, and sideloads it locally.
    See _MD_PicZipVu/배포방법.md for the manual steps this automates.

.NOTES
    Must be run from an elevated (Administrator) PowerShell session, because the
    signing certificate has to be registered into LocalMachine\Root.
    This is a human-only script, same as build.bat/verify.bat -- agents don't run it.
#>

[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$Platform = "x64",
    [switch]$SkipInstall
)

$ErrorActionPreference = "Stop"

function Assert-Admin {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw "Must run from an elevated (Administrator) PowerShell session (certificate needs LocalMachine\Root)."
    }
}

Assert-Admin

$root = $PSScriptRoot
$wapproj = Join-Path $root "PicZipVu.Package\PicZipVu.Package.wapproj"
$manifestPath = Join-Path $root "PicZipVu.Package\Package.appxmanifest"

if (-not (Test-Path $wapproj)) { throw "wapproj not found: $wapproj" }
if (-not (Test-Path $manifestPath)) { throw "Package.appxmanifest not found: $manifestPath" }

# ── 1. Read Publisher (Subject) from Package.appxmanifest -- must match the signing cert ──
[xml]$manifest = Get-Content $manifestPath
$publisher = $manifest.Package.Identity.Publisher
if ([string]::IsNullOrWhiteSpace($publisher)) { throw "Could not read Identity/Publisher from Package.appxmanifest." }
Write-Host "[1/5] Publisher: $publisher" -ForegroundColor Cyan

# ── 2. Locate MSBuild via vswhere ──
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) { throw "vswhere.exe not found: $vswhere" }
$vsInstallPath = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
if ([string]::IsNullOrWhiteSpace($vsInstallPath)) { throw "Could not find a Visual Studio install with MSBuild." }
$msbuild = Join-Path $vsInstallPath "MSBuild\Current\Bin\MSBuild.exe"
if (-not (Test-Path $msbuild)) { throw "MSBuild.exe not found: $msbuild" }
Write-Host "[2/5] MSBuild: $msbuild" -ForegroundColor Cyan

# ── 3. Build the .msix ──
Write-Host "[3/5] Building .wapproj ($Configuration|$Platform)..." -ForegroundColor Cyan
$buildStart = Get-Date
& $msbuild $wapproj `
    -p:Configuration=$Configuration -p:Platform=$Platform `
    -p:UapAppxPackageBuildMode=SideloadOnly `
    -p:RuntimeIdentifier=win-$Platform -p:SelfContained=false `
    -restore
if ($LASTEXITCODE -ne 0) { throw "wapproj build failed (exit code $LASTEXITCODE)." }

# Match by "newly written since this build started" rather than by folder-name substring:
# the WAP project only appends the Configuration name to the AppPackages subfolder when it
# is NOT the default (Release omits it, e.g. "..._x64_Test" vs Debug's "..._x64_Debug_Test"),
# so a Configuration-string match silently fails for Release.
$appPackagesRoot = Join-Path $root "PicZipVu.Package\AppPackages"
$msixCandidate = Get-ChildItem -Path $appPackagesRoot -Recurse -Filter "*.msix" -ErrorAction SilentlyContinue |
    Where-Object { $_.LastWriteTime -ge $buildStart } |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1
if (-not $msixCandidate) { throw "No .msix produced by this build under $appPackagesRoot." }
$msixPath = $msixCandidate.FullName
Write-Host "      Output: $msixPath" -ForegroundColor DarkGray

# ── 4. Prepare self-signed cert + sign ──
Write-Host "[4/5] Checking/creating signing certificate..." -ForegroundColor Cyan

$cert = Get-ChildItem "Cert:\CurrentUser\My" | Where-Object { $_.Subject -eq $publisher } | Select-Object -First 1
if (-not $cert) {
    Write-Host "      No existing cert - creating one for: $publisher" -ForegroundColor DarkGray
    $cert = New-SelfSignedCertificate -Type Custom -Subject $publisher `
        -KeyUsage DigitalSignature -CertStoreLocation "Cert:\CurrentUser\My" `
        -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")
}

$rootCert = Get-ChildItem "Cert:\LocalMachine\Root" | Where-Object { $_.Thumbprint -eq $cert.Thumbprint }
if (-not $rootCert) {
    Write-Host "      Registering cert into LocalMachine\Root..." -ForegroundColor DarkGray
    $cerPath = Join-Path $env:TEMP "PicZipVu-buildlocal.cer"
    Export-Certificate -Cert $cert -FilePath $cerPath | Out-Null
    certutil -addstore Root $cerPath | Out-Null
    Remove-Item $cerPath -Force
}

$signtoolCandidates = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Directory -ErrorAction SilentlyContinue |
    Sort-Object Name -Descending |
    ForEach-Object { Join-Path $_.FullName "x64\signtool.exe" } |
    Where-Object { Test-Path $_ }
$signtool = $signtoolCandidates | Select-Object -First 1
if (-not $signtool) { throw "signtool.exe not found under Windows Kits\10\bin." }

& $signtool sign /fd SHA256 /a /sha1 $cert.Thumbprint /s My $msixPath
if ($LASTEXITCODE -ne 0) { throw "signtool signing failed (exit code $LASTEXITCODE)." }
Write-Host "      Signed." -ForegroundColor DarkGray

# ── 5. Install ──
if ($SkipInstall) {
    Write-Host "[5/5] -SkipInstall given - skipping install." -ForegroundColor Yellow
} else {
    Write-Host "[5/5] Installing..." -ForegroundColor Cyan

    # Same Identity/Version but different content is rejected (0x80073CFB), and every rebuild
    # produces different content, so remove the installed copy first. This also deletes the
    # packaged app's LocalState data (see 배포방법.md). Same name pattern as remove.ps1.
    $installed = Get-AppxPackage -AllUsers -Name "*PicZipVu*"
    if ($installed) {
        Write-Host "      Removing existing: $($installed.PackageFullName -join ', ')" -ForegroundColor DarkGray
        $installed | Remove-AppxPackage -AllUsers
    }

    Add-AppxPackage -Path $msixPath
    Get-AppxPackage -Name "*PicZipVu*" | Select-Object Name, PackageFullName, InstallLocation | Format-List
}

Write-Host "Done: $msixPath" -ForegroundColor Green
