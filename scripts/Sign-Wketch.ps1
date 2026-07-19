#Requires -RunAsAdministrator
<#
Self-signs C:\wketch-local\src\Wketch\bin\Debug\net10.0-windows\Wketch.exe with a locally
trusted code-signing certificate, to see whether Smart App Control treats a signed build
more leniently than an unsigned one.

Idempotent: safe to re-run after every rebuild. Steps 1-3 (SDK install, cert creation,
trust store registration) short-circuit once already done; only step 4 (signing) runs
every time.

NOTE: no guarantee this actually unblocks Smart App Control -- SAC's block decision is
largely driven by Microsoft's cloud reputation lookups, not local Authenticode trust
alone. This is worth trying, not a known fix. It did work in the session that produced
this script -- see CLAUDE.md's Smart App Control section for the full context.
#>

$ErrorActionPreference = 'Stop'
$certSubject = 'CN=Wketch Local Dev'
$exePath = 'C:\wketch-local\src\Wketch\bin\Debug\net10.0-windows\Wketch.exe'

Write-Host "== 1. Locating signtool.exe =="
function Find-SignTool {
    Get-ChildItem -Path 'C:\Program Files (x86)\Windows Kits\10\bin' -Recurse -Filter 'signtool.exe' -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\x64\\' } |
        Sort-Object FullName -Descending |
        Select-Object -First 1 -ExpandProperty FullName
}

$signtool = Find-SignTool
if (-not $signtool) {
    Write-Host "signtool.exe not found, installing Windows SDK (this can take a while)..."
    winget install --id Microsoft.WindowsSDK.10.0.26100 -e --accept-package-agreements --accept-source-agreements
    $signtool = Find-SignTool
}
if (-not $signtool) {
    throw "signtool.exe still not found after SDK install. Aborting."
}
Write-Host "Using signtool: $signtool"

Write-Host "== 2. Creating self-signed code-signing certificate (if needed) =="
$cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
    Where-Object { $_.Subject -eq $certSubject } |
    Select-Object -First 1

if ($cert) {
    Write-Host "Reusing existing certificate: $($cert.Thumbprint)"
} else {
    $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $certSubject `
        -KeyUsage DigitalSignature -FriendlyName 'Wketch Local Dev Signing' `
        -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddYears(5)
    Write-Host "Created certificate: $($cert.Thumbprint)"
}

Write-Host "== 3. Registering certificate into LocalMachine Root / TrustedPublisher =="
foreach ($storeName in 'Root', 'TrustedPublisher') {
    $store = [System.Security.Cryptography.X509Certificates.X509Store]::new($storeName, 'LocalMachine')
    $store.Open('ReadWrite')
    $already = $store.Certificates | Where-Object { $_.Thumbprint -eq $cert.Thumbprint }
    if ($already) {
        Write-Host "Already present in $storeName store."
    } else {
        $store.Add($cert)
        Write-Host "Added to $storeName store."
    }
    $store.Close()
}

Write-Host "== 4. Signing Wketch.exe =="
if (-not (Test-Path $exePath)) {
    throw "Executable not found at $exePath. Build the app first (see CLAUDE.md build steps)."
}

& $signtool sign /fd SHA256 /sha1 $cert.Thumbprint /s My /tr http://timestamp.digicert.com /td SHA256 $exePath
& $signtool verify /pa $exePath

Write-Host "== Done =="
Write-Host "Now try launching Wketch.exe and see if Smart App Control still blocks it."
