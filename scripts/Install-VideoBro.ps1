<#
.SYNOPSIS
    Installs Video Bro (.msixbundle / .msix) cleanly on ARM64 and x64 Windows without
    hitting PowerShell ExecutionPolicy blocks or deprecated Windows Developer License prompts.
#>
[CmdletBinding()]
param(
    [switch]$CheckOnly,
    [switch]$NoPause,
    [string]$InstallCertPath
)

$ErrorActionPreference = "Stop"

# Elevation helper: only installs the matching .cer into LocalMachine\TrustedPeople
if ($InstallCertPath) {
    if (-not (Test-Path -LiteralPath $InstallCertPath)) {
        Write-Error "Certificate file not found: $InstallCertPath"
        exit 1
    }

    & certutil.exe -addstore TrustedPeople $InstallCertPath
    exit $LASTEXITCODE
}

function Get-NativeOsArch {
    try {
        $sig = @"
[DllImport("kernel32.dll", SetLastError = true)]
public static extern bool IsWow64Process2(IntPtr process, out ushort processMachine, out ushort nativeMachine);
"@
        $k32 = Add-Type -MemberDefinition $sig -Name "VideoBroKernel32" -Namespace "Win32Check" -PassThru -ErrorAction Stop
        $procMachine = [uint16]0
        $nativeMachine = [uint16]0
        $ok = $k32::IsWow64Process2((Get-Process -Id $PID).Handle, [ref]$procMachine, [ref]$nativeMachine)
        if ($ok) {
            switch ($nativeMachine) {
                0xAA64 { return "arm64" }
                0x8664 { return "x64" }
                0x014C { return "x86" }
            }
        }
    }
    catch {
        # Fallback below
    }

    $arch = $env:PROCESSOR_ARCHITECTURE
    if ($env:PROCESSOR_ARCHITEW6432) {
        $arch = $env:PROCESSOR_ARCHITEW6432
    }

    if ($arch -eq "ARM64" -or $null -ne ${env:ProgramFiles(Arm)}) {
        return "arm64"
    }
    if ($arch -eq "AMD64" -or $null -ne ${env:ProgramFiles(x86)}) {
        return "x64"
    }

    return "x86"
}

function Resolve-PackageDirectory {
    $candidates = @(
        $PSScriptRoot,
        (Join-Path (Split-Path -Parent $PSScriptRoot) "AppPackages")
    )

    foreach ($root in $candidates) {
        if (-not (Test-Path -LiteralPath $root)) { continue }
        $bundle = Get-ChildItem -LiteralPath $root -Filter "*.msixbundle" -File -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($bundle) { return $bundle.DirectoryName }

        $subBundle = Get-ChildItem -LiteralPath $root -Filter "*.msixbundle" -File -Recurse -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 1
        if ($subBundle) { return $subBundle.DirectoryName }
    }

    throw "Could not find Video Bro .msixbundle next to this script or under AppPackages\."
}

function Find-MatchingCertificate([string]$Directory, [System.Security.Cryptography.X509Certificates.X509Certificate2]$SignerCert) {
    $certs = Get-ChildItem -LiteralPath $Directory -Filter "*.cer" -File -ErrorAction SilentlyContinue | Sort-Object Name
    foreach ($cer in $certs) {
        try {
            $loaded = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($cer.FullName)
            $thumb = $loaded.Thumbprint
            $loaded.Dispose()
            if ($thumb -ieq $SignerCert.Thumbprint) {
                return $cer.FullName
            }
        }
        catch {
            # Ignore unrelated files
        }
    }

    return $null
}

$exitCode = 0
try {
    $osArch = Get-NativeOsArch
    $pkgDir = Resolve-PackageDirectory
    $bundle = Get-ChildItem -LiteralPath $pkgDir -Filter "*.msixbundle" -File | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $bundle) {
        $bundle = Get-ChildItem -LiteralPath $pkgDir -Filter "*_${osArch}.msix" -File | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    }
    if (-not $bundle) {
        throw "No .msixbundle or matching _$osArch.msix found in $pkgDir"
    }

    Write-Host "Video Bro Installer" -ForegroundColor Cyan
    Write-Host "  OS Architecture : $osArch"
    Write-Host "  Package         : $($bundle.FullName)"

    $sig = Get-AuthenticodeSignature -LiteralPath $bundle.FullName
    if (-not $sig.SignerCertificate) {
        throw "Package has no digital signature: $($bundle.FullName)"
    }

    $certPath = Find-MatchingCertificate -Directory $pkgDir -SignerCert $sig.SignerCertificate
    Write-Host "  Cert Thumbprint : $($sig.SignerCertificate.Thumbprint)"
    Write-Host "  Cert Trusted    : $($sig.Status -eq 'Valid')"

    $depRoot = Join-Path $pkgDir "Dependencies"
    $depPaths = @()
    if (Test-Path -LiteralPath $depRoot) {
        $depPaths += Get-ChildItem -LiteralPath $depRoot -File -ErrorAction SilentlyContinue |
            Where-Object { $_.Extension -in ".appx", ".msix" } |
            Select-Object -ExpandProperty FullName

        $archDepDir = Join-Path $depRoot $osArch
        if (Test-Path -LiteralPath $archDepDir) {
            $depPaths += Get-ChildItem -LiteralPath $archDepDir -File -ErrorAction SilentlyContinue |
                Where-Object { $_.Extension -in ".appx", ".msix" } |
                Select-Object -ExpandProperty FullName
        }
    }

    Write-Host "  Dependencies    : $($depPaths.Count) file(s)"
    foreach ($d in $depPaths) {
        Write-Host "    - $d"
    }

    if ($CheckOnly) {
        Write-Host "`nCheckOnly completed successfully." -ForegroundColor Green
        exit 0
    }

    # Trust certificate if not yet trusted
    if ($sig.Status -ne "Valid") {
        if (-not $certPath) {
            throw "Signing certificate is not trusted and matching .cer ($($sig.SignerCertificate.Thumbprint)) was not found in $pkgDir"
        }

        Write-Host "`nTrusting signing certificate ($certPath)..." -ForegroundColor Yellow
        $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
            [Security.Principal.WindowsBuiltInRole]::Administrator)

        if ($isAdmin) {
            & certutil.exe -addstore TrustedPeople $certPath
            if ($LASTEXITCODE -ne 0) {
                throw "certutil.exe failed with exit code $LASTEXITCODE"
            }
        }
        else {
            $psExe = (Get-Process -Id $PID).Path
            $elevArgs = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -InstallCertPath `"$certPath`""
            $proc = Start-Process -FilePath $psExe -Verb RunAs -ArgumentList $elevArgs -Wait -PassThru
            if ($proc.ExitCode -ne 0) {
                throw "Administrator certificate install was cancelled or failed (exit code $($proc.ExitCode))."
            }
        }

        $sigAfter = Get-AuthenticodeSignature -LiteralPath $bundle.FullName
        if ($sigAfter.Status -ne "Valid") {
            throw "Certificate was added, but signature status is still '$($sigAfter.Status)': $($sigAfter.StatusMessage)"
        }
        Write-Host "Certificate trusted successfully." -ForegroundColor Green
    }

    Write-Host "`nInstalling Video Bro..." -ForegroundColor Cyan
    $installed = $false
    try {
        if ($depPaths.Count -gt 0) {
            Add-AppxPackage -Path $bundle.FullName -DependencyPath $depPaths -ForceApplicationShutdown -ErrorAction Stop
        }
        else {
            Add-AppxPackage -Path $bundle.FullName -ForceApplicationShutdown -ErrorAction Stop
        }
        $installed = $true
    }
    catch {
        # Retry without DependencyPath if Windows already has a newer framework package (0x80073D06)
        $msg = $_.Exception.Message
        if ($depPaths.Count -gt 0 -and ($msg -match "0x80073D06" -or $msg -match "higher version")) {
            Write-Warning "Retrying without bundled dependencies because newer framework packages are already installed..."
            Add-AppxPackage -Path $bundle.FullName -ForceApplicationShutdown -ErrorAction Stop
            $installed = $true
        }
        else {
            throw
        }
    }

    if ($installed) {
        $app = Get-AppxPackage "*VideoBro*" | Select-Object -First 1
        Write-Host "`nVideo Bro installed successfully!" -ForegroundColor Green
        if ($app) {
            Write-Host "  Name    : $($app.Name)"
            Write-Host "  Version : $($app.Version) ($($app.Architecture))"
        }
        Write-Host "You can now launch 'Video Bro' from the Start menu." -ForegroundColor Cyan
    }
}
catch {
    $exitCode = 1
    Write-Host "`nInstallation failed:" -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Red
}
finally {
    if (-not $NoPause -and -not $CheckOnly) {
        Write-Host ""
        Read-Host "Press Enter to close" | Out-Null
    }
}

exit $exitCode
