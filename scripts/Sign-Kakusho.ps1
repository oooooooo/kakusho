<#
Self-signs a Kakusho.exe build with a locally trusted code-signing certificate,
to see whether Smart App Control treats a signed build more leniently than an
unsigned one (see CLAUDE.md's "Self-signing as a partial workaround" section
for the full background -- there's no guarantee this unblocks SAC, since its
decision leans heavily on cloud reputation, not just local Authenticode
trust).

Two modes, auto-detected from whether the current process is elevated:

  - Elevated (run manually, once, from an admin PowerShell): does the full
    one-time setup -- installs the Windows SDK (for signtool.exe) if missing,
    creates the self-signed cert if missing, and registers it into the
    LocalMachine Root/TrustedPublisher stores if not already there -- then
    signs.
  - Non-elevated (this is how Kakusho.csproj's AfterTargets="Build" hook
    invokes it on every build): skips anything that would need elevation. If
    the one-time setup hasn't been done yet, it fails with a clear message
    instead of a confusing access-denied error, and does NOT fail the build
    (the csproj target is ContinueOnError).

Idempotent either way -- safe to run after every build.
#>

param(
    [string]$ExePath = 'C:\kakusho-local\src\Kakusho\bin\Debug\net10.0-windows\Kakusho.exe'
)

$ErrorActionPreference = 'Stop'
# Still named after the app's old name (Wketch) on purpose: this cert is already
# trusted in LocalMachine\Root/TrustedPublisher on the dev machine, and a new
# subject would mean redoing the one-time elevated setup for no benefit.
$certSubject = 'CN=Wketch Local Dev'

$isElevated = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).
    IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

function Find-SignTool {
    Get-ChildItem -Path 'C:\Program Files (x86)\Windows Kits\10\bin' -Recurse -Filter 'signtool.exe' -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\x64\\' } |
        Sort-Object FullName -Descending |
        Select-Object -First 1 -ExpandProperty FullName
}

Write-Host "== 1. Locating signtool.exe =="
$signtool = Find-SignTool
if (-not $signtool) {
    if (-not $isElevated) {
        throw "signtool.exe not found, and this isn't running elevated so it can't install the Windows SDK. Run 'C:\kakusho-local\scripts\Sign-Kakusho.ps1' once from an admin PowerShell to complete one-time setup (see CLAUDE.md)."
    }
    Write-Host "signtool.exe not found, installing Windows SDK (this can take a while)..."
    winget install --id Microsoft.WindowsSDK.10.0.26100 -e --accept-package-agreements --accept-source-agreements
    $signtool = Find-SignTool
}
if (-not $signtool) {
    throw "signtool.exe still not found after SDK install. Aborting."
}
Write-Host "Using signtool: $signtool"

Write-Host "== 2. Locating/creating self-signed code-signing certificate =="
$cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
    Where-Object { $_.Subject -eq $certSubject } |
    Select-Object -First 1

if ($cert) {
    Write-Host "Reusing existing certificate: $($cert.Thumbprint)"
} else {
    # Creating a CurrentUser\My cert doesn't require elevation.
    $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $certSubject `
        -KeyUsage DigitalSignature -FriendlyName 'Wketch Local Dev Signing' `
        -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddYears(5)
    Write-Host "Created certificate: $($cert.Thumbprint)"
}

Write-Host "== 3. Checking LocalMachine Root / TrustedPublisher registration =="
foreach ($storeName in 'Root', 'TrustedPublisher') {
    $store = [System.Security.Cryptography.X509Certificates.X509Store]::new($storeName, 'LocalMachine')
    $store.Open('ReadOnly')
    $already = $store.Certificates | Where-Object { $_.Thumbprint -eq $cert.Thumbprint }
    $store.Close()

    if ($already) {
        Write-Host "Already present in $storeName store."
        continue
    }

    if (-not $isElevated) {
        throw "Certificate isn't registered in LocalMachine\$storeName yet, and this isn't running elevated. Run 'C:\kakusho-local\scripts\Sign-Kakusho.ps1' once from an admin PowerShell to complete one-time setup (see CLAUDE.md)."
    }

    $writeStore = [System.Security.Cryptography.X509Certificates.X509Store]::new($storeName, 'LocalMachine')
    $writeStore.Open('ReadWrite')
    $writeStore.Add($cert)
    $writeStore.Close()
    Write-Host "Added to $storeName store."
}

Write-Host "== 4. Signing $ExePath =="
if (-not (Test-Path $ExePath)) {
    throw "Executable not found at $ExePath. Build the app first."
}

# Native commands don't trip $ErrorActionPreference; without these checks a
# failed sign/verify would still end with "Done" and look like success.
& $signtool sign /fd SHA256 /sha1 $cert.Thumbprint /s My /tr http://timestamp.digicert.com /td SHA256 $ExePath
if ($LASTEXITCODE -ne 0) { throw "signtool sign failed with exit code $LASTEXITCODE" }
& $signtool verify /pa $ExePath
if ($LASTEXITCODE -ne 0) { throw "signtool verify failed with exit code $LASTEXITCODE" }

Write-Host "== Done =="
