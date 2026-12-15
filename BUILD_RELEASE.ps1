<#
.SYNOPSIS
    Builds, tests, packages, optionally Authenticode-signs, and hashes
    Extreme Ultra Deep Cleaner PRO (Portable + Windows MSI Installer).

.DESCRIPTION
    Executes a clean Release build, runs the full xUnit automated test suite,
    publishes a self-contained single-file win-x64 Portable executable without
    development artifacts, compiles the WiX v5 Windows Installer (.msi),
    supports optional Authenticode code signing, organizes EXPORT/, and
    generates SHA256SUMS.txt.

.EXAMPLE
    .\BUILD_RELEASE.ps1
    Builds unsigned Release Portable ZIP and MSI installer into EXPORT\.

.EXAMPLE
    .\BUILD_RELEASE.ps1 -CertificatePath .\cert.pfx -CertificatePassword "secret"
    Builds and Authenticode-signs both the executable and MSI installer.
#>
[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$Version = "2.0.0",
    [switch]$SkipTests,
    [string]$CertificatePath = "",
    [string]$CertificatePassword = "",
    [string]$CertificateThumbprint = "",
    [string]$TimestampServer = "http://timestamp.digicert.com"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$RepoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$AppProject = Join-Path $RepoRoot "ExtremeUltraDeepCleaner\ExtremeUltraDeepCleaner.csproj"
$TestProject = Join-Path $RepoRoot "ExtremeUltraDeepCleaner.Tests\ExtremeUltraDeepCleaner.Tests.csproj"
$InstallerProject = Join-Path $RepoRoot "Installer\ExtremeUltraDeepCleaner.Installer.wixproj"
$PublishStage = Join-Path $RepoRoot "ExtremeUltraDeepCleaner\bin\$Configuration\net10.0-windows\win-x64\publish_release"
$ExportDir = Join-Path $RepoRoot "EXPORT"
$PortableDir = Join-Path $ExportDir "Portable"
$InstallerOutDir = Join-Path $ExportDir "Installer"

function Invoke-CheckedCommand {
    param(
        [string]$Description,
        [scriptblock]$Command
    )
    Write-Host ""
    Write-Host "==> $Description" -ForegroundColor Cyan
    & $Command
    if ($LASTEXITCODE -ne 0) {
        throw "Step failed ($Description) with exit code $LASTEXITCODE."
    }
}

function Invoke-AuthenticodeSign {
    param([string]$FilePath)

    if ([string]::IsNullOrWhiteSpace($CertificatePath) -and [string]::IsNullOrWhiteSpace($CertificateThumbprint)) {
        return $false
    }

    $signtool = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($null -ne $signtool) {
        $argsList = @("sign", "/fd", "SHA256", "/td", "SHA256", "/tr", $TimestampServer)
        if (-not [string]::IsNullOrWhiteSpace($CertificatePath)) {
            $argsList += @("/f", $CertificatePath)
            if (-not [string]::IsNullOrWhiteSpace($CertificatePassword)) {
                $argsList += @("/p", $CertificatePassword)
            }
        } else {
            $argsList += @("/sha1", $CertificateThumbprint)
        }
        $argsList += $FilePath

        & $signtool.Source @argsList
        if ($LASTEXITCODE -ne 0) {
            throw "signtool.exe signing failed for $FilePath (exit code $LASTEXITCODE)."
        }

        & $signtool.Source verify /pa /v $FilePath
        if ($LASTEXITCODE -ne 0) {
            throw "signtool.exe verification failed for $FilePath (exit code $LASTEXITCODE)."
        }
        return $true
    }

    # Fallback: PowerShell Set-AuthenticodeSignature when signtool.exe is absent
    $cert = $null
    if (-not [string]::IsNullOrWhiteSpace($CertificatePath)) {
        $secPwd = ConvertTo-SecureString -String $CertificatePassword -AsPlainText -Force
        $cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($CertificatePath, $secPwd)
    } else {
        $cert = Get-ChildItem -Path Cert:\CurrentUser\My, Cert:\LocalMachine\My -ErrorAction SilentlyContinue |
            Where-Object { $_.Thumbprint -eq $CertificateThumbprint } |
            Select-Object -First 1
    }

    if ($null -eq $cert) {
        throw "Could not load signing certificate from provided path or thumbprint."
    }

    $sig = Set-AuthenticodeSignature -FilePath $FilePath -Certificate $cert -HashAlgorithm SHA256 -TimestampServer $TimestampServer
    if ($sig.Status -ne "Valid") {
        throw "Authenticode signing status for $FilePath was '$($sig.Status)': $($sig.StatusMessage)"
    }
    return $true
}

Write-Host "============================================================" -ForegroundColor Green
Write-Host " Extreme Ultra Deep Cleaner PRO v$Version - Release Builder" -ForegroundColor Green
Write-Host "============================================================" -ForegroundColor Green

# 1. Clean & Build + Automated Test Suite
if (-not $SkipTests) {
    Invoke-CheckedCommand "Building solution and test project ($Configuration)" {
        dotnet build $TestProject -c $Configuration --nologo
    }
    Invoke-CheckedCommand "Running automated xUnit test suite ($Configuration)" {
        dotnet test $TestProject -c $Configuration --no-build --verbosity minimal --nologo
    }
}

# 2. Publish clean self-contained single-file win-x64 Portable EXE (no PDB/dev files)
if (Test-Path $PublishStage) {
    Remove-Item -Path $PublishStage -Recurse -Force
}

Invoke-CheckedCommand "Publishing self-contained single-file win-x64 executable" {
    dotnet publish $AppProject `
        -c $Configuration `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:PublishReadyToRun=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -o $PublishStage `
        --nologo
}

$PublishedExe = Join-Path $PublishStage "ExtremeUltraDeepCleaner.exe"
if (-not (Test-Path $PublishedExe)) {
    throw "Expected published executable not found at $PublishedExe"
}

# Verify no stray dev artifacts (.pdb, .xml, .manifest, .deps.json) exist in portable stage
$StrayFiles = Get-ChildItem -Path $PublishStage -File | Where-Object { $_.Name -ne "ExtremeUltraDeepCleaner.exe" }
if ($StrayFiles) {
    Write-Host "Removing stray non-portable build files:" -ForegroundColor Yellow
    foreach ($f in $StrayFiles) {
        Write-Host "  - $($f.Name)"
        Remove-Item -Path $f.FullName -Force
    }
}

# Optional Authenticode sign EXE BEFORE zipping and MSI packaging
$IsSigned = $false
if (Invoke-AuthenticodeSign -FilePath $PublishedExe) {
    $IsSigned = $true
    Write-Host "Signed executable: $PublishedExe" -ForegroundColor Green
} else {
    Write-Host "NOTE: No signing certificate supplied. Release binaries will be UNSIGNED." -ForegroundColor Yellow
}

# 3. Compile WiX v5 Windows Installer (.msi)
$MsiBuilt = $false
$BuiltMsiPath = ""
if (Test-Path $InstallerProject) {
    Invoke-CheckedCommand "Building WiX v5 Windows Installer (.msi)" {
        dotnet build $InstallerProject -c $Configuration -p:PublishDir="$PublishStage" --nologo
    }

    $MsiCandidate = Get-ChildItem -Path (Join-Path $RepoRoot "Installer\bin") -Recurse -Filter "*.msi" -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1

    if ($null -eq $MsiCandidate) {
        throw "WiX installer build succeeded but no .msi file was produced."
    }

    $BuiltMsiPath = $MsiCandidate.FullName
    if ($IsSigned) {
        [void](Invoke-AuthenticodeSign -FilePath $BuiltMsiPath)
        Write-Host "Signed installer: $BuiltMsiPath" -ForegroundColor Green
    }
    $MsiBuilt = $true
}

# 4. Organize clean EXPORT/ directory
Write-Host ""
Write-Host "==> Organizing clean EXPORT directory" -ForegroundColor Cyan
if (Test-Path $ExportDir) {
    Remove-Item -Path $ExportDir -Recurse -Force
}
New-Item -ItemType Directory -Path $PortableDir -Force | Out-Null
New-Item -ItemType Directory -Path $InstallerOutDir -Force | Out-Null

# Copy Portable EXE
$ExportPortableExe = Join-Path $PortableDir "ExtremeUltraDeepCleaner.exe"
Copy-Item -Path $PublishedExe -Destination $ExportPortableExe -Force

# Portable README
$SigningNotice = if ($IsSigned) { "Signed with Authenticode certificate." } else { "UNSIGNED RELEASE - Verify SHA-256 checksum from SHA256SUMS.txt before running." }
$PortableReadme = @"
Extreme Ultra Deep Cleaner PRO v$Version (Portable, Windows x64)
================================================================

Requirements:
  - Windows 10 (1809+) or Windows 11 (64-bit / x64)
  - No separate .NET runtime installation required (self-contained .NET 10 LTS)

Quick Start:
  1. Extract ExtremeUltraDeepCleaner.exe to any folder.
  2. Double-click ExtremeUltraDeepCleaner.exe to launch (runs as Standard User by default).
  3. Click "Run as Admin" in the title bar whenever you want to run system-wide
     Administrator cleaning tasks (Windows Temp, Prefetch, Windows Update Cache,
     Delivery Optimization, DNS Flush, Disposable System Logs).
  4. Review scan results before clicking CLEAN SELECTED.

Signature Status:
  $SigningNotice

Configuration & Logs:
  Settings, cleaning history, and rotated logs are stored in:
  %APPDATA%\ExtremeUltraDeepCleaner\
"@
Set-Content -Path (Join-Path $PortableDir "README.txt") -Value $PortableReadme -Encoding UTF8

# Create Portable ZIP
$PortableZipName = "ExtremeUltraDeepCleaner-v$Version-win-x64-portable.zip"
$ExportPortableZip = Join-Path $ExportDir $PortableZipName
Compress-Archive -Path (Join-Path $PortableDir "*") -DestinationPath $ExportPortableZip -CompressionLevel Optimal -Force

# Copy Installer MSI
$ExportMsiPath = ""
if ($MsiBuilt) {
    $ExportMsiPath = Join-Path $InstallerOutDir "ExtremeUltraDeepCleaner-v$Version-win-x64-Setup.msi"
    Copy-Item -Path $BuiltMsiPath -Destination $ExportMsiPath -Force
}

# 5. Generate SHA-256 Checksums
Write-Host ""
Write-Host "==> Generating SHA-256 checksums" -ForegroundColor Cyan
$ArtifactList = @(
    @{ Path = $ExportPortableExe; Label = "Portable/ExtremeUltraDeepCleaner.exe" },
    @{ Path = $ExportPortableZip; Label = $PortableZipName }
)
if ($MsiBuilt -and (Test-Path $ExportMsiPath)) {
    $ArtifactList += @{ Path = $ExportMsiPath; Label = "Installer/ExtremeUltraDeepCleaner-v$Version-win-x64-Setup.msi" }
}

$HashLines = @()
$HashLines += "# SHA-256 Checksums - Extreme Ultra Deep Cleaner PRO v$Version"
$HashLines += "# Signature Status: $(if ($IsSigned) { 'SIGNED' } else { 'UNSIGNED' })"
$HashLines += "# Verify with PowerShell: Get-FileHash <file> -Algorithm SHA256"
$HashLines += ""
foreach ($item in $ArtifactList) {
    $hash = (Get-FileHash -Path $item.Path -Algorithm SHA256).Hash.ToLowerInvariant()
    $HashLines += "$hash  $($item.Label)"
}

$ExportShaFile = Join-Path $ExportDir "SHA256SUMS.txt"
$RootShaFile = Join-Path $RepoRoot "SHA256SUMS.txt"
Set-Content -Path $ExportShaFile -Value $HashLines -Encoding UTF8
Set-Content -Path $RootShaFile -Value $HashLines -Encoding UTF8

# 6. Write EXPORT/RELEASE_INFO.txt
$ExeVer = (Get-Item $ExportPortableExe).VersionInfo
$ExeSizeMB = [Math]::Round((Get-Item $ExportPortableExe).Length / 1MB, 2)
$ZipSizeMB = [Math]::Round((Get-Item $ExportPortableZip).Length / 1MB, 2)
$MsiSizeText = if ($MsiBuilt) { "$([Math]::Round((Get-Item $ExportMsiPath).Length / 1MB, 2)) MB" } else { "Not Built" }

$ReleaseInfo = @"
Extreme Ultra Deep Cleaner PRO - Release Package Summary
========================================================
Product Name:     $($ExeVer.ProductName)
Publisher:        $($ExeVer.CompanyName)
File Version:     $($ExeVer.FileVersion)
Product Version:  $($ExeVer.ProductVersion)
Target Framework: .NET 10.0 LTS (net10.0-windows, Self-Contained, win-x64)
Build Config:     $Configuration
Signature Status: $(if ($IsSigned) { 'Authenticode Signed' } else { 'UNSIGNED (No signing certificate provided)' })
Build Timestamp:  $(Get-Date -Format "yyyy-MM-dd HH:mm:ss zzz")

Artifacts:
  - Portable EXE:   Portable\ExtremeUltraDeepCleaner.exe ($ExeSizeMB MB)
  - Portable ZIP:   $PortableZipName ($ZipSizeMB MB)
  - MSI Installer:  Installer\ExtremeUltraDeepCleaner-v$Version-win-x64-Setup.msi ($MsiSizeText)
  - Checksums:      SHA256SUMS.txt
"@
Set-Content -Path (Join-Path $ExportDir "RELEASE_INFO.txt") -Value $ReleaseInfo -Encoding UTF8

Write-Host ""
Write-Host "============================================================" -ForegroundColor Green
Write-Host " RELEASE BUILD COMPLETE" -ForegroundColor Green
Write-Host "============================================================" -ForegroundColor Green
Write-Host $ReleaseInfo
