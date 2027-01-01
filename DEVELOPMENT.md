# Developing Kakusho

How to build, run, and release Kakusho. Architecture notes and known gotchas
are in [AGENTS.md](AGENTS.md).

## Layout

- `src/Kakusho/` — the WPF app (`net10.0-windows`)
- `test/Kakusho.Tests/` — xunit tests
- `scripts/` — dev helpers (deploy-and-run, self-signing, autostart install)
- `packaging/` — Inno Setup script and winget manifest templates

## Build, test, run

Needs Windows and the .NET 10 SDK; WPF can't be built or run under WSL.

```powershell
dotnet build Kakusho.slnx
dotnet test test\Kakusho.Tests\Kakusho.Tests.csproj
dotnet run --project src\Kakusho\Kakusho.csproj
```

When the checkout lives in WSL, run `scripts\deploy-and-run.ps1` from
Windows instead. It stops every running Kakusho, mirrors the source to
`C:\kakusho-local`, builds there, and launches the result (set `$distro` and
`$repoRoot` at the top of the script to your checkout). Building from a
local copy avoids Smart App Control blocking the fresh binary; if it still
blocks the launch, run `C:\kakusho-local\scripts\Sign-Kakusho.ps1` once from
an elevated PowerShell (details in `AGENTS.md`).

## UI language

The UI follows the Windows display language: Japanese on a Japanese Windows,
English otherwise. Set `KAKUSHO_UI_LANGUAGE` to `en` or `ja` to check the
other one:

```powershell
$env:KAKUSHO_UI_LANGUAGE = "en"
Start-Process "C:\kakusho-local\src\Kakusho\bin\Debug\net10.0-windows\Kakusho.exe"
```

Add UI text to `src/Kakusho/Strings.cs` as an English/Japanese pair, never
inline.

## Autostart from a local build

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\Install-Kakusho.ps1
```

This copies the build to `%LOCALAPPDATA%\Programs\Kakusho` and starts it at
sign-in. Re-run it to update the copy, or add `-Uninstall` to remove it.
Pass `-BuildOutput <dir>` if the build isn't under `C:\kakusho-local`.

Only one Kakusho runs at a time, and `deploy-and-run.ps1` stops the installed
copy too. To bring it back, exit the dev build from its tray icon, then
re-run `Install-Kakusho.ps1`.

## Release

Set `<Version>` in `src/Kakusho/Kakusho.csproj` to the new version, so local
builds show it in the Settings title, commit and push that, then tag it:

```bash
git tag v0.4.0
git push origin v0.4.0
```

The tag triggers `.github/workflows/release.yml`, which builds the installer
and attaches it with its SHA256 to a GitHub release. The released
version comes from the tag alone. Only tags starting with `v`
trigger it, and those must be shaped like `vX.Y.Z` (optionally `-suffix`) or
the workflow fails. A suffixed tag (e.g. `v1.0.0-beta.1`) is still published
as a normal release, not a pre-release.

To publish to winget, see `packaging/winget/README.md`.
