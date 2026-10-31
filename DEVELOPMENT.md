# Developing Kakusho

How to build, run, and release Kakusho. For what the app does and how to use
it, see [README.md](README.md). Architecture notes and the gotchas found
along the way are in [CLAUDE.md](CLAUDE.md).

## Project layout

- `Kakusho.slnx` — solution file
- `src/Kakusho/` — WPF app (`net10.0-windows`)
- `test/Kakusho.Tests/` — xunit tests
- `scripts/` — local dev helpers (self-signing, deploy-and-run, autostart
  install); not part of the shipped product
- `packaging/` — Inno Setup installer script and winget manifests

## Build & run

Requires the .NET SDK (10.0+) with the Windows Desktop workload, so this must
be built and run on Windows itself (not inside WSL/Linux). If you're working
from WSL, the repo is reachable from Windows over its UNC path:

```powershell
dotnet build "\\wsl.localhost\<distro>\path\to\kakusho\Kakusho.slnx"
dotnet run --project "\\wsl.localhost\<distro>\path\to\kakusho\src\Kakusho\Kakusho.csproj"
```

Or, from a plain Windows checkout:

```powershell
cd path\to\kakusho
dotnet build Kakusho.slnx
dotnet run --project src\Kakusho\Kakusho.csproj
dotnet test test\Kakusho.Tests\Kakusho.Tests.csproj
```

The app has no main window — it starts directly in the system tray.

`scripts/deploy-and-run.ps1` does the whole loop used during development:
it stops every running Kakusho, mirrors `src`/`test`/`scripts` to
`C:\kakusho-local`, builds there, and launches the result. Building from a
local mirror rather than the UNC path is a Smart App Control workaround —
see `CLAUDE.md`.

### Smart App Control

If Windows Smart App Control blocks `Kakusho.exe` from launching (even a
signed build — the block can happen regardless, see `CLAUDE.md`), the fix
that has worked in practice is re-running the self-signing script once from
an **elevated** PowerShell window:

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
C:\kakusho-local\scripts\Sign-Kakusho.ps1
```

(adjust the path if your local build mirror isn't at `C:\kakusho-local`).
Then launch `Kakusho.exe` again. See the "Self-signing as a partial
workaround" section in `CLAUDE.md` for the one-time prerequisite setup and
more background.

## Autostart from a local build

The released installer already registers autostart, so this section is only
for running a build of your own.

Kakusho is a windowless tray app, but a process started from a shell is still
a child of that shell — launching it from Windows Terminal (or from WSL via
interop) means it dies when that terminal closes. To have it start at logon
and stay up on its own:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\Install-Kakusho.ps1
```

This copies the build output into `%LOCALAPPDATA%\Programs\Kakusho` and puts a
shortcut to it in the current user's Startup folder (no elevation needed —
both locations are per-user). It installs a *copy* rather than pointing the
shortcut at the build folder on purpose: a running instance locks
`Kakusho.exe`, which would break the next `dotnet build`. Pass
`-BuildOutput <dir>` if your build output isn't at the default
`C:\kakusho-local\src\Kakusho\bin\Debug\net10.0-windows`.

Re-run the same command to update the installed copy after a rebuild, or
`-Uninstall` to stop it, remove the shortcut, and delete the install folder.

Only one Kakusho runs per signed-in user: while the installed copy is
running, launching a dev build just shows "already running" and exits.
`deploy-and-run.ps1` stops every instance (the installed one included)
before it builds, so the build it launches is the one that owns the
hotkeys. To bring the installed copy back afterwards, quit the dev build
from its tray icon first, then run `Install-Kakusho.ps1` again (or sign out
and back in). While a dev build is running, the installed copy would just
see "already running" and exit.

## Releasing

Pushing a `vX.Y.Z` tag runs `.github/workflows/release.yml`: it publishes a
self-contained `win-x64` build, packages it with Inno Setup
(`packaging/Kakusho.iss`), and attaches the installer plus its SHA256 to a new
GitHub release. Version numbers come from the tag — nothing needs bumping in
the repo first. Tags that don't match `vX.Y.Z` (optionally with a
`-prerelease` suffix) fail the workflow.

```bash
git tag v0.3.0
git push origin v0.3.0
```

The installer is ~51MB because the build is self-contained (the .NET
runtime, WPF, and WinForms are bundled); see `CLAUDE.md` for why it isn't
framework-dependent.

`packaging/winget/` holds the manifests for publishing to
`winget install oooooooo.Kakusho`; see the README there for the submission
flow.
