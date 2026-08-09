<#
Installs Wketch as an auto-starting tray app for the current user: copies the
build output to a stable per-user location and drops a shortcut into the
Startup folder, so Windows launches it at logon with no shell attached to it.

Why install a *copy* instead of pointing the Startup shortcut straight at the
build output: a running instance keeps Wketch.exe/dll locked, so an
always-on instance running out of the build folder makes the next
`dotnet build` fail -- and deploy-and-run.ps1 starts by killing every Wketch
process, which would take the always-on instance down on every build. Keeping
the installed copy separate lets the dev loop and the resident app coexist.

Needs no elevation: both the install folder and the Startup folder are
per-user. (The exe's Authenticode signature from the build survives the copy
untouched, since it's embedded in the file itself.)

Usage:
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\Install-Wketch.ps1
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\Install-Wketch.ps1 -Uninstall
#>
[CmdletBinding()]
param(
    [string]$BuildOutput = "C:\wketch-local\src\Wketch\bin\Debug\net10.0-windows",
    [string]$InstallDir = "$env:LOCALAPPDATA\Programs\Wketch",
    [switch]$Uninstall
)

$ErrorActionPreference = "Stop"

$startupDir = [Environment]::GetFolderPath("Startup")
$shortcutPath = Join-Path $startupDir "Wketch.lnk"
$installedExe = Join-Path $InstallDir "Wketch.exe"

# Only ever touch the *installed* instance -- a Wketch started from the build
# output is someone's dev session and isn't ours to kill.
function Stop-InstalledWketch {
    Get-Process Wketch -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $installedExe } |
        Stop-Process -Force
}

if ($Uninstall) {
    Write-Host "スタートアップ登録を解除しています..."
    Stop-InstalledWketch
    if (Test-Path $shortcutPath) { Remove-Item $shortcutPath -Force }
    if (Test-Path $InstallDir) { Remove-Item $InstallDir -Recurse -Force }
    Write-Host "解除しました: $shortcutPath / $InstallDir"
    return
}

$sourceExe = Join-Path $BuildOutput "Wketch.exe"
if (-not (Test-Path $sourceExe)) {
    throw "Build output not found: $sourceExe -- run scripts\deploy-and-run.ps1 (or dotnet build) first, or pass -BuildOutput."
}

Write-Host "1. 実行中のインストール済みインスタンスを停止..."
Stop-InstalledWketch

Write-Host "2. $InstallDir へコピー..."
robocopy $BuildOutput $InstallDir /MIR /NFL /NDL /NJH /NJS /R:1 /W:1 | Out-Null
# robocopy uses 0-7 for success-ish outcomes (files copied, extras removed);
# 8 and up are real failures, and $ErrorActionPreference doesn't catch those
# for native commands.
if ($LASTEXITCODE -ge 8) {
    throw "robocopy failed with exit code $LASTEXITCODE"
}

Write-Host "3. スタートアップにショートカットを作成..."
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $installedExe
$shortcut.WorkingDirectory = $InstallDir
$shortcut.Description = "Wketch - screenshot & annotation tray app"
$shortcut.IconLocation = "$installedExe,0"
$shortcut.Save()

Write-Host "4. 起動して状態を確認..."
Start-Process $installedExe
Start-Sleep -Seconds 2
Get-Process Wketch -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -eq $installedExe } |
    Select-Object Id, Path, Responding, HasExited
