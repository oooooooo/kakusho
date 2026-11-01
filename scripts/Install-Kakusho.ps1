<#
Installs Kakusho as an auto-starting tray app for the current user: copies the
build output to a stable per-user location and drops a shortcut into the
Startup folder, so Windows launches it at logon with no shell attached to it.

Why install a *copy* instead of pointing the Startup shortcut straight at the
build output: a running instance keeps Kakusho.exe/dll locked, so an
always-on instance running out of the build folder would make the next
`dotnet build` fail. Only one Kakusho runs per Windows session, though, so the
two still can't run side by side: deploy-and-run.ps1 stops the installed copy before it
builds. To bring it back, quit the dev build first and then re-run this
script -- this script only stops the installed copy, and while a dev build
is still running the freshly started installed copy exits as a duplicate.

Needs no elevation: both the install folder and the Startup folder are
per-user. (The exe's Authenticode signature from the build survives the copy
untouched, since it's embedded in the file itself.)

Usage:
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\Install-Kakusho.ps1
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\Install-Kakusho.ps1 -Uninstall
#>
[CmdletBinding()]
param(
    [string]$BuildOutput = "C:\kakusho-local\src\Kakusho\bin\Debug\net10.0-windows",
    [string]$InstallDir = "$env:LOCALAPPDATA\Programs\Kakusho",
    [switch]$Uninstall
)

$ErrorActionPreference = "Stop"

$startupDir = [Environment]::GetFolderPath("Startup")
$shortcutPath = Join-Path $startupDir "Kakusho.lnk"
$installedExe = Join-Path $InstallDir "Kakusho.exe"

# Only ever touch the *installed* instance -- a Kakusho started from the build
# output is someone's dev session and isn't ours to kill.
function Stop-InstalledKakusho {
    Get-Process Kakusho -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $installedExe } |
        Stop-Process -Force -PassThru |
        # Stop-Process returns before the process has exited, while it still
        # holds its exe/dll open; deleting or overwriting them right away fails.
        Wait-Process -Timeout 10 -ErrorAction SilentlyContinue
}

if ($Uninstall) {
    Write-Host "スタートアップ登録を解除しています..."
    Stop-InstalledKakusho
    if (Test-Path $shortcutPath) { Remove-Item $shortcutPath -Force }
    if (Test-Path $InstallDir) { Remove-Item $InstallDir -Recurse -Force }
    Write-Host "解除しました: $shortcutPath / $InstallDir"
    return
}

$sourceExe = Join-Path $BuildOutput "Kakusho.exe"
if (-not (Test-Path $sourceExe)) {
    throw "Build output not found: $sourceExe -- run scripts\deploy-and-run.ps1 (or dotnet build) first, or pass -BuildOutput."
}

Write-Host "1. 実行中のインストール済みインスタンスを停止..."
Stop-InstalledKakusho

# The app used to be called Wketch. Left in place, its Startup shortcut would
# launch it next to Kakusho at every sign-in, and the two would fight over the
# same global hotkeys.
$legacyDir = "$env:LOCALAPPDATA\Programs\Wketch"
$legacyShortcut = Join-Path $startupDir "Wketch.lnk"
$legacyExe = Join-Path $legacyDir "Wketch.exe"
if ((Test-Path $legacyDir) -or (Test-Path $legacyShortcut)) {
    Write-Host "   旧 Wketch のインストールを削除..."
    Get-Process Wketch -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $legacyExe } |
        Stop-Process -Force -PassThru |
        # Stop-Process returns before the process has exited, while it still
        # holds its exe/dll open; deleting or overwriting them right away fails.
        Wait-Process -Timeout 10 -ErrorAction SilentlyContinue
    if (Test-Path $legacyShortcut) { Remove-Item $legacyShortcut -Force }
    if (Test-Path $legacyDir) { Remove-Item $legacyDir -Recurse -Force }
}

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
$shortcut.Description = "Kakusho - screenshot & annotation tray app"
$shortcut.IconLocation = "$installedExe,0"
$shortcut.Save()

Write-Host "4. 起動して状態を確認..."
Start-Process $installedExe
Start-Sleep -Seconds 2
Get-Process Kakusho -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -eq $installedExe } |
    Select-Object Id, Path, Responding, HasExited
