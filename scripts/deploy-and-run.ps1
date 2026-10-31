<#
Mirrors the WSL-tracked src/test/scripts to the local Windows build path,
builds (which self-signs Kakusho.exe via the AfterTargets="Build" hook in
Kakusho.csproj -- see scripts/Sign-Kakusho.ps1 and CLAUDE.md's "Self-signing as
a partial workaround" section), then launches the result and reports whether
it's actually running.

Run from an ordinary (non-admin) PowerShell -- no elevation needed here as
long as the one-time elevated setup (see CLAUDE.md) has already been done on
this machine.

Note: $ErrorActionPreference = "Stop" does NOT make PowerShell treat a
non-zero exit code from a native command (robocopy, dotnet) as a terminating
error -- that only applies to cmdlet errors. robocopy's own non-zero exit
codes in the 0-7 range are normal ("files copied"), so that's fine as-is. But
`dotnet build` failing needs an explicit $LASTEXITCODE check below --
otherwise this script would silently launch a stale, previously-built exe
and report a false success.
#>

$ErrorActionPreference = "Stop"

$distro = "Ubuntu-22.04"
$repoRoot = "\\wsl.localhost\$distro\home\oooooooo\work\kakusho"
$localRoot = "C:\kakusho-local"
$exePath = "$localRoot\src\Kakusho\bin\Debug\net10.0-windows\Kakusho.exe"

Write-Host "1. プロセスの終了と同期を開始..."
# Every instance, including the resident one Install-Kakusho.ps1 put under
# %LOCALAPPDATA%: whichever process registered the global hotkeys first keeps
# them, so leaving the resident copy running would make the hotkey launch the
# old build instead of the one about to be tested.
Get-Process Kakusho -ErrorAction SilentlyContinue |
    Stop-Process -Force -PassThru |
    Wait-Process -Timeout 10 -ErrorAction SilentlyContinue

# robocopy exit codes 0-7 mean success; 8+ means the mirror is incomplete, and
# building it anyway would launch a stale exe while reporting success.
function Sync-Folder {
    robocopy @args /NFL /NDL /NJH /NJS /R:1 /W:1
    if ($LASTEXITCODE -ge 8) { throw "robocopy $($args[0]) failed with exit code $LASTEXITCODE" }
}

Sync-Folder "$repoRoot\src" "$localRoot\src" /MIR /XD bin obj
Sync-Folder "$repoRoot\test" "$localRoot\test" /MIR /XD bin obj
Sync-Folder "$repoRoot\scripts" "$localRoot\scripts" /MIR
# The solution file sits at the repo root, outside the mirrored folders above.
Sync-Folder "$repoRoot" "$localRoot" Kakusho.slnx

Write-Host "2. ビルドと署名を実行中..."
# dotnet build (内部的に Sign-Kakusho.ps1 が AfterTargets="Build" で走る)
dotnet build "$localRoot\Kakusho.slnx"
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed with exit code $LASTEXITCODE"
}

Write-Host "3. アプリを起動してステータスを確認..."
Start-Process $exePath
Start-Sleep -Seconds 2

Get-Process Kakusho -ErrorAction SilentlyContinue | Select-Object Id, Responding, HasExited
