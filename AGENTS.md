# AGENTS.md

Development notes for coding agents working on Kakusho. For what the app
does and how to use it, see `README.md`; the human-facing build/run/release
guide is `DEVELOPMENT.md`. This file is about *building* it:
environment quirks, architecture, and hard-won gotchas from the initial
development session that aren't discoverable by reading the code alone.

## Environment: WSL source, Windows build

This repo's canonical, git-tracked copy lives here in WSL
(`/home/<user>/work/kakusho`). The app is WPF (`net10.0-windows`), so it can
only be **built, run, and tested on Windows** — never inside WSL/Linux itself.

`dotnet` (SDK, not just runtime) must be installed on the **Windows side**,
not in WSL. Check with:

```powershell
powershell.exe -NoProfile -Command 'dotnet --list-sdks'
```

If missing, install via `winget install --id Microsoft.DotNet.SDK.10 -e
--accept-package-agreements --accept-source-agreements` (run from
`powershell.exe`, not WSL).

### Why source isn't built from its WSL path directly

Building directly against the WSL path over UNC (`\\wsl.localhost\<distro>\...`)
works fine for `dotnet build`. But this session hit **Windows Smart App
Control** repeatedly blocking *execution* of the freshly-rebuilt, unsigned
binary — first only `dotnet test` (its xunit test host loads the test DLL via
reflection, which Smart App Control treats with more suspicion than a plain
EXE launch), then eventually the main `Kakusho.exe` itself, crashing with:

```
Application Error / .NET Runtime: "The process was terminated due to an
unhandled exception" — actually a Code Integrity block, not a real .NET crash.
```

Check via:

```powershell
powershell.exe -NoProfile -Command 'Get-MpComputerStatus | Select-Object SmartAppControlState'
powershell.exe -NoProfile -Command 'Get-WinEvent -FilterHashtable @{LogName="Microsoft-Windows-CodeIntegrity/Operational"} -MaxEvents 5'
```

**Workaround that has worked reliably**: mirror `src/` and `test/` to a local
Windows path (`C:\kakusho-local` in this session) before every build, and
build/run/test from *there* instead of the UNC path:

```powershell
robocopy "\\wsl.localhost\<distro>\path\to\kakusho\src" "C:\kakusho-local\src" /MIR /XD bin obj /NFL /NDL /NJH /NJS
robocopy "\\wsl.localhost\<distro>\path\to\kakusho\test" "C:\kakusho-local\test" /MIR /XD bin obj /NFL /NDL /NJH /NJS
```

`C:\kakusho-local` is a disposable build mirror, not tracked by git — don't
edit files there directly; always edit the WSL copy and re-sync. This isn't a
100% guarantee (local-path execution got blocked once too during this
session), but it's meaningfully more reliable than the UNC path. If Smart App
Control blocks something again, check its state/event log as above before
assuming it's a real bug — don't waste time debugging code that isn't broken.

**Relocating the build to yet another folder does not help.** This was
tested directly: copying the exact same freshly-built exe from
`C:\kakusho-local` to a brand-new folder under the user's own profile
(`C:\Users\<user>\kakusho-run`) still got blocked, identically. The block
appears to be tied to the *binary's hash/reputation* (a new, unsigned build
every time looks like a brand-new unknown file to Smart App Control),
not to where it sits on disk. Retrying the same launch a few times, or
waiting (a 90-second wait did not resolve it in this session — cloud
reputation lookups may take much longer than that, if they resolve it at
all), are the only things that have had any chance of working. Don't spend
time trying new destination folders as a workaround — it's already been
ruled out.

Turning Smart App Control off is possible (Windows Security → App & browser
control → Smart App Control settings → Off) but **irreversible without a
clean Windows reinstall** and reduces system-wide security — never do this
without the user explicitly asking for it.

### Self-signing as a partial workaround (automated on every build)

If the mirror-to-`C:\kakusho-local` workaround above isn't enough and
`Kakusho.exe` is still getting blocked, self-signing the exe with a locally
trusted (self-signed) code-signing certificate is worth trying — it resolved
the block in one session. There's no guarantee it will work every time: SAC's
decision leans heavily on Microsoft's own cloud reputation lookups, not just
local Authenticode trust, so this is a "worth trying," not a known fix.

`scripts/Sign-Kakusho.ps1` (git-tracked; mirrored to `C:\kakusho-local\scripts`
by the same robocopy step that mirrors `src`/`test` — see Standard commands
below) handles this and is wired into `Kakusho.csproj` as an
`AfterTargets="Build"` MSBuild target, so **every `dotnet build` signs the
output automatically** — no separate manual step once setup below is done.
`ContinueOnError="WarnAndContinue"` means a signing failure only warns, it
never breaks the build.

Signing itself needs no elevation, but registering the self-signed
certificate as trusted does — so there's a **one-time elevated setup**
required before the automatic signing can actually succeed:

1. Install the Windows SDK (for `signtool.exe`) and the Azure Artifact
   Signing Client Tools — the latter was needed alongside the SDK in the
   session that got this working:

   ```powershell
   winget install --id Microsoft.WindowsSDK.10.0.26100 -e --accept-package-agreements --accept-source-agreements
   winget install -e --id Microsoft.Azure.ArtifactSigningClientTools
   ```

   (`Microsoft.WindowsSDK.10.0.26100` — pick whatever's newest and
   non-preview from `winget search --id Microsoft.WindowsSDK` if that ID has
   moved on.)

2. From an **elevated** PowerShell window, run the script once by hand. When
   run elevated, it creates the self-signed cert (`CN=Wketch Local Dev`) and
   registers it into the **`LocalMachine\Root`** and
   **`LocalMachine\TrustedPublisher`** stores — a real (if narrow) change to
   the machine's trust config that persists until the cert is removed:

   ```powershell
   Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
   C:\kakusho-local\scripts\Sign-Kakusho.ps1
   ```

After that one-time setup, every subsequent `dotnet build` (including the
non-elevated ones run via `powershell.exe` from WSL) signs the fresh exe
automatically as part of the build — no admin prompt, since the trust
registration is already done. If setup hasn't been run yet, the build still
succeeds; check its output for a warning from `SelfSignKakusho` telling you to
do the elevated run.

Launch and check as usual (see Standard commands below). If it's still
blocked, pull the Code Integrity event log again rather than assuming the
signing step itself failed — the script's `signtool verify /pa` step would
already have flagged a bad signature in the build output.

**If Smart App Control blocks launch even though the build's own signing
step reported success** (confirmed to happen — the exe was correctly signed
per the build log, `Start-Process` still failed with "blocked by policy"):
re-running the elevated one-time setup command again, from an elevated
PowerShell, has resolved the block in practice, even though the trust
registration was already in place from an earlier session:

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
C:\kakusho-local\scripts\Sign-Kakusho.ps1
```

This is the go-to first move when a launch gets blocked, before falling back
to "wait and retry" or deeper Code Integrity log digging.

### Standard commands (from WSL, via Bash tool)

Always stop any running instance first (an open process locks the exe/dll for
the next build):

```bash
powershell.exe -NoProfile -Command 'Stop-Process -Name Kakusho -Force -ErrorAction SilentlyContinue; robocopy "\\wsl.localhost\<distro>\...\src" "C:\kakusho-local\src" /MIR /XD bin obj /NFL /NDL /NJH /NJS; robocopy "\\wsl.localhost\<distro>\...\test" "C:\kakusho-local\test" /MIR /XD bin obj /NFL /NDL /NJH /NJS; robocopy "\\wsl.localhost\<distro>\...\scripts" "C:\kakusho-local\scripts" /MIR /NFL /NDL /NJH /NJS; robocopy "\\wsl.localhost\<distro>\..." "C:\kakusho-local" Kakusho.slnx /NFL /NDL /NJH /NJS; dotnet build "C:\kakusho-local\Kakusho.slnx"'

powershell.exe -NoProfile -Command 'dotnet test "C:\kakusho-local\test\Kakusho.Tests\Kakusho.Tests.csproj"'

powershell.exe -NoProfile -Command 'Start-Process "C:\kakusho-local\src\Kakusho\bin\Debug\net10.0-windows\Kakusho.exe"; Start-Sleep -Seconds 2; Get-Process Kakusho -ErrorAction SilentlyContinue | Select-Object Id, Responding, HasExited'
```

Use single-quotes for the outer bash command and double-quotes inside the
PowerShell string when a UNC path is involved — bash's own quoting will eat a
leading `\\` otherwise and silently produce a broken single-backslash path.

**Confirm the exact `\\wsl.localhost\<distro>` name before running robocopy**
— don't guess it (e.g. assuming plain `Ubuntu` when the distro is actually
`Ubuntu-22.04`). Get it from WSL with `wslpath -w /home/<user>/work/kakusho`.
A wrong distro name doesn't fail fast: robocopy treats the UNC path as
"temporarily inaccessible" and silently retries for 30 seconds *per attempt,
indefinitely*, burning several minutes before anyone notices nothing is
actually happening.

Verifying the app actually *works* (not just "builds") generally requires the
user's own hands — mouse-drag interactions, click-through behavior, and
Windows-security-policy-dependent behavior can't be driven headlessly from
here. Don't screenshot the user's live desktop to "verify" a change; it can
capture unrelated sensitive content in frame. Prefer: build clean + tests
green + process launches and stays running, then ask the user to check the
actual interactive behavior.

## Project layout

- `Kakusho.slnx` — solution (the `.slnx` XML format, not classic `.sln` — this
  is what `dotnet new sln` produces by default on the SDK version used here)
- `src/Kakusho/` — the WPF app
- `test/Kakusho.Tests/` — xunit tests, deliberately `net10.0-windows` (not
  plain `net10.0`) — a project targeting plain `net10.0` cannot
  `ProjectReference` a `net10.0-windows` project; the TFMs must match/nest
- `scripts/` — local dev helpers (self-signing, deploy-and-run, autostart
  install); not part of the shipped product
- `packaging/` — redistributable installer (`Kakusho.iss`), built by
  `.github/workflows/release.yml`, plus winget manifest templates that are
  filled in and submitted by hand (see `packaging/winget/README.md`)

## Packaging & release

`git push` a `vX.Y.Z` tag → the release workflow publishes a self-contained
`win-x64` build, wraps it with Inno Setup, and attaches the installer +
SHA256 to a GitHub release. The version is derived from the tag alone
(`-p:Version=`), so a release doesn't depend on the `<Version>` in
`Kakusho.csproj`. Local builds do use it, and the Settings title shows it, so
set it to the new version before tagging.

Things that took a round of debugging to get right, and will again if changed:

- **`SelfSignKakusho` is skipped when `CI=true`.** The `CN=Wketch Local Dev`
  cert is only trusted on the machine that made it. GitHub's runners *do*
  ship the Windows SDK, so without that condition the target would happily
  find `signtool.exe` and stamp a locally-self-signed, publicly-untrusted
  signature onto the released binary — worse than shipping it unsigned.
- **Self-contained publish (~171MB expanded, ~51MB installer).** WPF can't be
  trimmed, so this is the whole cost of not requiring the .NET Desktop
  Runtime on the user's machine. Switching to framework-dependent would cut
  it to a few MB but needs either a runtime bootstrapper in the installer or
  a winget `PackageDependencies` entry, both of which fail in ways that look
  like "the tray icon just never appears".
- **The build and the release are separate jobs on purpose.** The `build`
  job (Windows) only has `contents: read` and hands the installer to the
  `release` job (Ubuntu, `contents: write`) as an artifact, so the
  third-party tooling the build runs never holds a token that can create
  releases or move tags. Every action is pinned to a full commit SHA with
  the release noted in a trailing comment; bump the SHA and the comment
  together.
- **`ISCC.exe` is not on PATH and its location varies** — `C:\Program Files
  (x86)\Inno Setup 6\` when installed machine-wide (chocolatey, GitHub
  runners) but `%LOCALAPPDATA%\Programs\Inno Setup 6\` when installed by
  `winget install JRSoftware.InnoSetup`. The workflow probes both.
- **The Inno `AppId` GUID is the package's permanent identity.** winget's
  `ProductCode` is `{that-guid}_is1` (Inno's uninstall registry key name),
  which is how `winget list`/`winget upgrade` recognise an installed copy.
  Changing the GUID orphans every existing install.
- **`AppVerName` is set explicitly** because Inno otherwise builds the
  "Apps & features" display name from the *installer's* language, giving
  `Kakusho バージョン 0.1.0` on a Japanese system.
- Verify installer changes end-to-end locally rather than by pushing a tag:
  `ISCC.exe /DAppVersion=x.y.z packaging\Kakusho.iss`, then
  `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR=<scratch> /TASKS=` to install
  into a scratch folder without the startup task, and `unins000.exe
  /VERYSILENT` to roll it back. This is *not* isolated from a real install on
  the same Windows account: the fixed `AppId` makes it the same "Apps &
  features" entry, and the Start menu shortcut is always (re)created, so do
  it in a disposable Windows account or VM if a real install must survive.
  `winget validate --manifest <dir>` checks the manifests offline
  (placeholders substituted) with no network round-trip and no PR. Wait for
  Setup with `$p = Start-Process ... -PassThru; $p.WaitForExit()`, not
  `Start-Process -Wait`: `-Wait` also waits for descendants, and Setup's
  relaunch of Kakusho never exits.
- **Setup and the uninstaller stop a running Kakusho themselves** (`[Code]`
  in `Kakusho.iss`). Restart Manager can't be relied on for a tray app with
  no visible window, so `StopKakusho` signals the named event
  `Local\Kakusho-Exit-<AppId GUID>`, which `App` waits on and answers with a
  clean `Shutdown()` (the tray icon disappears properly); if the instance is
  still running after 5 s, it falls back to `taskkill /F /IM Kakusho.exe`.
  "Running" is detected via the single-instance mutex, so the names in
  `Kakusho.iss` and `App.xaml.cs` must stay in sync. v0.2.0 and v0.3.0 have
  the mutex but not the event, so upgrading from them always takes the
  `taskkill` path. A *silent* upgrade (`winget upgrade`) relaunches Kakusho
  afterwards if it was running before (`ShouldRelaunchAfterSilentUpgrade`);
  an interactive one leaves that to the usual "Launch Kakusho" checkbox.
  The uninstaller stops it at `usUninstall`, after the user has confirmed.
  The install log (`/LOG=...`) records which path was taken.

## App icon

`icon.svg` (repo root) is the source asset: blue corner brackets (the capture
frame) with a slim white pencil laid across the diagonal, on a 32×32 grid.
It was designed for the 16px tray size first — only two elements, with the
bracket strokes 1.75px wide at 16px (the pencil's grey outline is thinner) —
because the previous 2×2 grid of detailed tool tiles
was unreadable in the tray. Keep it that simple if it ever changes. The
pencil's grey outline is what keeps a white body visible on a light taskbar;
dropping it makes the pencil vanish there, leaving only the eraser and tip.

`icon.png` (1024px) and `src/Kakusho/icon.ico` are both rendered from
`icon.svg`. The `.ico` holds 256/128/64/48/32/24/20/16 — 20 and 24 are the
tray sizes at 125%/150% display scaling, and rendering each size straight
from the vector beats letting Windows downscale a larger frame. One way to
regenerate them (any SVG rasterizer works; this uses `cairosvg` in a
throwaway venv):

```python
import io, cairosvg
from PIL import Image
data = open("icon.svg", "rb").read()
render = lambda px: Image.open(io.BytesIO(cairosvg.svg2png(
    bytestring=data, output_width=px, output_height=px))).convert("RGBA")
render(1024).save("icon.png")
sizes = [256, 128, 64, 48, 32, 24, 20, 16]
imgs = [render(s) for s in sizes]
imgs[0].save("src/Kakusho/icon.ico", format="ICO",
             sizes=[(s, s) for s in sizes], append_images=imgs[1:])
```

The pencil's length and offset are computed, not eyeballed: the gap between
the eraser's corners and the top-right bracket must equal the gap between
the lead tip and the bottom-left bracket. Centering the pencil's *length*
isn't enough — the flat eraser end reaches the bracket arms with its corners
while the pointed tip doesn't, so a length-centered pencil still looks
pushed into the top-right corner.

The icon is wired up via
`<ApplicationIcon>icon.ico</ApplicationIcon>` in `Kakusho.csproj`, plus
`<Resource Include="icon.ico" />` so `Icon="icon.ico"` also works from XAML
(set on `EditorWindow`/`SettingsWindow` — the two windows that actually show
up in the taskbar/Alt-Tab; `SelectionOverlayWindow`/`CountdownWindow` have
`ShowInTaskbar="False"` so it doesn't matter for them). The tray `NotifyIcon`
reuses the same embedded icon at runtime instead of a separate copy (see
`TrayIconFactory` below).

## Architecture

- **`App.xaml.cs`** — tray-resident entry point. `ShutdownMode =
  OnExplicitShutdown` (no main window; the app must not exit when a
  capture/editor window closes). Installs a `DispatcherUnhandledException`
  handler as a last line of defense — see the DialogResult gotcha below for
  why this exists. Refuses to start a second instance via a per-session
  named mutex (`Local\Kakusho-SingleInstance-<AppId GUID>`): a second copy
  can't register the hotkeys the first one owns, so it would only add an
  inert tray icon. This is also why `deploy-and-run.ps1` stops *every*
  Kakusho, the installed resident copy included.
- **`Strings`** — every user-visible string as an English/Japanese pair,
  picked once at startup from `CultureInfo.CurrentUICulture` (Japanese if
  the Windows display language is Japanese, English otherwise;
  `KAKUSHO_UI_LANGUAGE=en|ja` overrides it for testing). XAML uses
  `{x:Static local:Strings.Name}`. Deliberately not `.resx`: the SDK's
  command-line build doesn't generate the strongly typed resource class
  (only Visual Studio's designer does). `StringsTests` reflects over every
  member to check no English string contains Japanese and none is empty in
  either language, so new entries are covered automatically. Never put UI
  text inline in code or XAML.
- **`HotkeyManager`** — thin wrapper around `RegisterHotKey`/`UnregisterHotKey`
  via a message-only `HwndSource`. `Register` returns a nullable id (null =
  registration failed, most commonly because another app already owns that
  combination). Every registration adds
  `MOD_NOREPEAT` so holding the combination down doesn't auto-repeat
  captures.
- **`HotkeyCoordinator`** — owns the two user-configurable hotkeys
  (capture-now / capture-delayed), persisted via `AppSettings`. `TryApply`
  changes both bindings in one step — unregister the changed ones, register
  the new ones, and on any failure unregister what it just registered and
  re-register the old bindings — so a failed change never silently leaves a
  shortcut dead, and swapping the two combinations works (one at a time, the
  first change would collide with the other's still-registered binding).
  `IsAvailable` probes a combination by registering and immediately
  releasing it, so `SettingsWindow` can flag a combination another app owns
  as soon as it's pressed.
- **`AppSettings`** / **`HotkeyBinding`** — JSON settings at
  `%APPDATA%\Kakusho\settings.json`, including `SaveFolder` (defaults to the
  user's Documents folder). `LoadFrom`/`SaveTo` take an explicit path (the
  parameterless `Load`/`Save` just call those with the real path) so tests
  can round-trip through a temp file instead of the user's real config.
  `LoadFrom` replaces explicit JSON `null`s and a relative `SaveFolder` with
  defaults — a null hotkey binding used to throw in `App.OnStartup` before
  the tray icon existed, leaving an invisible resident process. A
  single `AppSettings` instance is loaded once in `App.OnStartup` and shared
  between `HotkeyCoordinator` and `CaptureController` so a `SaveFolder`
  change from `SettingsWindow` is picked up by the next capture immediately.
- **`TrayIconFactory`** — builds the `NotifyIcon` + context menu. The two
  capture items carry the *current* hotkey as a suffix (e.g.
  `Capture now (Ctrl+Shift+S)` / `今すぐキャプチャ (Ctrl+Shift+S)`); that
  suffix is rebuilt from `HotkeyCoordinator.Settings` on the menu's
  `Opening` event
  (not on settings-window close, since the editor's gear button opens a
  settings window the tray knows nothing about). Double-clicking the icon
  starts an immediate capture. The tray icon itself is
  `Icon.ExtractAssociatedIcon` on the
  running exe's own path, reusing the icon embedded via `<ApplicationIcon>`
  (see "App icon" above) rather than keeping a second copy of it anywhere.
- **`SettingsWindow`** — a standard OK/Cancel dialog. Clicking a shortcut
  box and pressing a combination only stages it. It must include Ctrl, Alt,
  or Win (`HotkeyBinding.HasRequiredModifier`): a bare key, or Shift plus a
  letter, would swallow ordinary typing system-wide. `AppSettings.LoadFrom`
  applies the same rule to a hand-edited `settings.json`; the save folder from Browse... is staged the same way. OK
  calls `HotkeyCoordinator.TryApply`, then writes `SaveFolder` and saves
  `settings.json`; Cancel, `Esc`, or the title-bar close button discards
  edits not yet applied. If OK applies the settings but writing
  `settings.json` fails, the dialog stays open with an error and the new
  settings stay in effect for this session even if Cancel is then pressed.
  Shown with `Show()`, so OK/Cancel call `Close()` instead of
  setting `DialogResult` (see the DialogResult gotcha below). The shortcut
  boxes let Tab/Shift+Tab/Enter/Esc through unhandled so focus navigation and
  `IsDefault`/`IsCancel` still work while a box has focus.
- **`CaptureController`** — orchestrates one capture: grab the foreground
  window's title (for the suggested filename — must run *before* any Kakusho
  window steals foreground/title), snapshot the whole virtual screen, show
  `SelectionOverlayWindow`, react to its completion event. Passes
  `AppSettings.SaveFolder` through to the new `EditorWindow` so it knows
  where to auto-save. An `_inProgress` flag ignores further capture requests
  until the overlay reports completion or cancellation — otherwise a second
  hotkey press would snapshot the first overlay's dimming and stack another
  overlay on top. Every exit path must clear it (the handler resets it in a
  `finally`), or all later captures are silently ignored.
- **`ScreenCapture`** — `GetSystemMetrics` for virtual screen bounds,
  GDI+ `CopyFromScreen` for the actual pixels.
- **`ActiveWindowInfo`** — `GetForegroundWindow` + `GetWindowText`, sanitized
  for use as a filename.
- **`SelectionOverlayWindow`** — full-screen borderless window: shows the
  pre-captured snapshot as its own background (so drag-selecting doesn't need
  a live screen feed), dims everything outside the drag rect via a
  `CombinedGeometry` clip ("spotlight" effect). Shown via `Show()`, **never**
  `ShowDialog()` — see the DialogResult gotcha below. Fires a
  `SelectionCompleted` event once (guarded by a `_completed` flag) instead of
  returning a `DialogResult`. Normal completion (selection or `Esc`) goes
  through `CaptureCompletionSequencer` (hide, wait for a real repaint, notify,
  then close — close runs in a `finally` so a throwing handler can't leave
  the hidden overlay alive) so the border/dim never leaks into the capture
  taken right afterward — see the repaint-race gotcha below. Closing by any
  other route (e.g. Alt+F4) goes through `OnClosed`, which stops the
  countdown and reports a cancellation directly, so `CaptureController` still
  frees the full-screen snapshot and clears its in-progress flag.
- **`CountdownWindow`** — for the delayed-capture path. A small, separate,
  click-through, real-`AllowsTransparency` window showing just the countdown
  number. See the "`WS_EX_TRANSPARENT` (click-through) does not fix Z-order" gotcha
  below for why this
  exists instead of keeping the big overlay up.
- **`EditorWindow`** — the annotation editor. Tools: Select (rubber-band
  marquee, also supports Shift+click to toggle items in/out of a
  multi-selection), Rectangle, Ellipse, Arrow, Freehand, Text, numbered Stamp,
  Mosaic. Every annotation is a live, movable/resizable WPF overlay (never
  baked into the captured `Bitmap`) with its own payload record for
  cut/copy/paste; the final image is only produced by rendering the whole
  visual tree via `RenderTargetBitmap` at save/copy time. Rectangle/Ellipse/
  Arrow/Freehand share a selectable stroke thickness (`_currentThickness`,
  three swatch presets) alongside the existing color swatch row — same
  "restyle the current selection immediately" pattern as color, via
  `RethicknessSelectedAnnotations`/`ApplyThickness` mirroring
  `RecolorSelectedAnnotations`/`RecolorAnnotation`. A third swatch row selects
  `StrokeStyle` (Solid/Dotted/Dashed, via `RestyleSelectedAnnotations`/
  `ApplyLineStyle`/`ApplyStrokeStyle`) applying to Rectangle/Ellipse/Freehand
  — Arrow's shaft/head render as one filled `Path` geometry rather than a
  stroked shape, so `StrokeDashArray` has nothing to attach to without a much
  bigger rework of `ArrowGeometry`; Arrow is left solid-only, the same way
  Mosaic opts out of color. **Freehand** is built on `FreehandGeometry.cs` (a
  WPF-free pure-math class mirroring `ArrowGeometry.cs`'s pattern for the
  same UI-thread-free-unit-testing reason): raw MouseMove points are thinned
  via `Simplify` (drops points closer than `FreehandSimplifyDistance` to the
  last kept point) then turned into a sequence of quadratic Bezier segments
  via `Smooth` — each segment's control point is an actual traced point and
  its start/end are midpoints of adjacent traced points, so by the convex-hull
  property of quadratic Beziers each segment stays inside the triangle formed
  by its start, control, and end points — i.e. within 3 consecutive
  *simplified* points (verified directly in `FreehandGeometryTests.cs` via
  barycentric point-in-triangle checks, not just asserted by inspection).
  Unlike Arrow, a freehand stroke's `Path.Data`
  never depends on thickness (it's baked once from the traced points), so it
  follows the Text/Stamp `Viewbox{Stretch=Fill}` pattern instead of Arrow's
  rebuild-on-every-change pattern — recolor/rethickness/restyle are plain
  property sets, and resizing just proportionally scales the whole traced
  shape with no custom `onResizeDrag`/snapshot overrides needed. Numbered-stamp
  labels use
  an explicit `FontFamily("Segoe UI Semibold")` rather than a bare `Bold`
  weight on the default font, which read as too playful/rounded for a
  business screenshot annotation. A numbered stamp's number is derived from
  `1 + max(existing stamp numbers on
  canvas)` at placement time rather than a separate mutable counter — that
  makes numbering self-correcting across undo/redo/delete for free, with no
  extra state to keep in sync with the undo stack. Undo/redo is a pair of
  `Stack<(Action Undo, Action Redo)>` — every add/delete/move/resize/recolor
  pushes both a reversal closure and a matching reapply closure onto the undo
  stack (any new action clears the redo stack); `Undo()`/`Redo()` pop from one
  stack, invoke, and push the same pair onto the other, so repeated undo/redo
  toggles freely without losing history. Resize undo/redo in particular is
  generalized as a `captureResizeSnapshot`/`restoreResizeSnapshot` pair on
  `AddAnnotation` (captured once at drag-start and once at drag-end) rather
  than a resize-specific reversal, since a plain "undo closure" can't also
  serve as "redo" — arrows snapshot their end `Point` instead of a `Size`
  since their shaft/head thickness must not scale with the bounding box. On
  construction it computes one `_autoSaveFilePath` (under the configured
  `SaveFolder`, named from the foreground-window title + a capture-time
  timestamp) that stays fixed for the window's lifetime; every
  `RefreshClipboard()` call re-encodes the current composite to that same
  path, so the on-disk file always reflects the latest edit without ever
  needing an explicit save action, and without littering a new file per edit.
  `Ctrl+S`/the toolbar save icon (`OverwriteSave`) re-writes that same path on
  demand — mostly redundant with the auto-save, but gives the user an
  explicit "saved" moment — while `Ctrl+E` (`SaveToFile`) is "Save As": it
  always prompts for a destination. A `Menu` above the toolbar (File/Edit)
  exposes these plus Open... (open an existing image file into a new
  `EditorWindow`, reusing `_saveFolder`) and Close (`Close()` — just this
  window, not the tray-resident app). The gear button at the end of the
  toolbar (`OnSettingsClick`) opens the same `SettingsWindow` the tray menu
  does, via `((App)Application.Current).HotkeyCoordinator`.
  On `SubmenuOpened`, `OnEditMenuOpened` greys out Undo/Redo when the
  matching history stack is empty, Cut/Copy/Delete when no annotation is
  selected, and Paste when this editor window's own annotation clipboard
  (`_annotationClipboard`, not the system clipboard) is empty — the same
  state the keyboard shortcuts already no-op on, rather than duplicating
  that logic as separate guards.
- **`ImageUtils`** — `Bitmap` → `BitmapSource` (stamped at 96 DPI so 1 DIP ==
  1 pixel regardless of system scaling), PNG encoding, and clipboard-setting
  (sets the `"PNG"` format for apps that look for it, standard `CF_DIB`/
  `Bitmap` for everything else, and — when `EditorWindow` passes its
  `_autoSaveFilePath` — a `CF_HDROP` file-drop entry pointing at that same
  auto-saved file, for apps that only paste images by file path, e.g.
  terminal image-paste bridges like Claude Code's CLI). `TryWritePng` writes
  to `<path>.tmp` and moves it into place, so a failed write never leaves a
  truncated PNG, and returns the error message; `SetClipboard` passes that
  back so `EditorWindow` can show its `SaveErrorBar` (the README promises
  there's no need to save, so a failed auto-save must not be silent). The
  bar hides again on the next successful save. When another program keeps the
  clipboard open for more than about 1 s, `SetClipboard` reports
  `Copied: false` and `CopyErrorBar` offers a button to copy again. It doesn't
  retry by itself: that could overwrite something the user copied meanwhile.
- **`ArrowGeometry`** — pure point math (no WPF types) for the arrow shape,
  kept free of UI dependencies specifically so it's unit-testable. Shaft
  thickness is independent of arrow length by construction (resizing an
  arrow must not also change its stroke width); the head follows the
  selected thickness too, except that on a short arrow its length and width
  shrink together to keep the head within `MaxHeadLengthFraction` (60%) of
  the arrow's length. `StableBounds` derives the
  container box only from start/end + a fixed padding — deliberately *not*
  the tight bounding box of the actual geometry points, because that box's
  extremes flip between the shaft's and head's own corners as the arrow
  shortens, which visibly jumped the container mid-resize.
- **`PasteCascade`** — increments an offset per consecutive paste of the same
  clipboard payload so repeated Ctrl+V fans out instead of stacking every copy
  on the same spot; resets when a new item is copied/cut.

## Gotchas that will bite again if forgotten

- **WPF + WinForms in the same project** (`UseWPF` + `UseWindowsForms`, needed
  for `NotifyIcon`/`ColorDialog`/`SaveFileDialog`) causes type-name collisions
  once `ImplicitUsings` pulls in both namespaces' global usings:
  `Application`, `Color`, `Pen`, `KeyEventArgs`, `MouseEventArgs`,
  `SaveFileDialog`, `Clipboard`, `PixelFormat`, etc. all exist in both. Fix
  used here: `<ImplicitUsings>disable</ImplicitUsings>` and explicit
  `using X = Namespace.X;` aliases in every file. Don't re-enable
  ImplicitUsings without re-auditing every file that touches both namespaces.
- **GDI+ vs WPF stroke conventions differ.** GDI+'s `Graphics.DrawRectangle`
  centers the pen on the path (straddles the given rect's edges, extending
  `thickness/2` both in and out). WPF's `Shapes.Rectangle` insets its
  geometry so the *entire* stroke stays within the declared Width/Height. Only
  matters if you mix GDI+ drawing with a WPF preview of the same shape and
  expect them to line up pixel-for-pixel.
- **`Path.Stretch="Fill"` recomputes the bounding box from the geometry
  itself** and remaps *that* onto whatever Width/Height you assigned — if the
  assigned size doesn't exactly match the geometry's own tight bounds (e.g.
  from a heuristic padding guess), the shape silently distorts. When you need
  pixel-exact rendering, compute the geometry in already-correct local
  coordinates and use `Stretch="None"` instead of relying on Fill to "do the
  math for you."
- **An element with no explicit Width/Height (auto-sized to content) always
  reports `.Width`/`.Height` as `NaN`.** Use `.ActualWidth`/`.ActualHeight`
  (post-layout) for any bounds/hit-testing math on such elements — this
  caused rubber-band multi-select to silently select nothing for a while,
  since `Rect.IntersectsWith` against a NaN-sized rect is always false.
- **`Window.DialogResult` can only be set on a window currently shown via
  `ShowDialog()`, and this state can get invalidated by external focus
  changes** (e.g. the user clicking into another top-level window via a
  click-through style). Setting it afterward throws `InvalidOperationException`
  — and if that's not caught anywhere, it crashes the **entire process**, not
  just the offending window (confirmed via Windows Event Viewer's ".NET
  Runtime" provider, which shows the real managed stack trace even when the
  visible symptom looks like a generic crash). Any window that might coexist
  with — or hand off interaction to — another top-level window should use
  `Show()` + a completion event instead of `ShowDialog()`/`DialogResult`.
- **`WS_EX_TRANSPARENT` (click-through) does not fix Z-order.** A topmost,
  click-through window can still visually sit in front of popups the app
  underneath opens (e.g. a Chrome dropdown) — hit-testing and rendering order
  are separate concerns, and fixing one doesn't fix the other. If the user
  needs to fully interact with another app while a Kakusho window is "active"
  (e.g. during the delayed-capture countdown), hide the interfering window
  outright rather than trying to make a full-screen overlay click-through.
- **`WS_EX_LAYERED` is unnecessary for plain click-through** and can behave
  inconsistently if added to a window that isn't otherwise using
  `AllowsTransparency`/per-pixel alpha. `WS_EX_TRANSPARENT` alone is what
  makes Windows return `HTTRANSPARENT` from hit-tests. If you actually need
  real transparency, use WPF's own `AllowsTransparency="True"` on a small,
  dedicated window (as `CountdownWindow` does) rather than hand-rolling
  layered-window flags on a window that wasn't designed for it.
- **`Get-WinEvent` (Application log, providers `.NET Runtime` and
  `Application Error`) is the way to get a real managed stack trace** when a
  WPF app terminates unexpectedly with no visible error — invaluable for
  diagnosing crashes that happen during interactive testing the assistant
  can't directly observe.
- **Closing a window does not mean the screen has been repainted without it.**
  `SelectionOverlayWindow.Complete` used to call `Close()` and then
  synchronously invoke `SelectionCompleted`, whose handler
  (`CaptureController`) immediately did `ScreenCapture.CaptureRegion` via
  GDI+ `CopyFromScreen`. `CopyFromScreen` reads the desktop compositor's
  *last presented* frame, and DWM recomposites asynchronously (on its own
  vsync-driven schedule) — so the capture could win the race and still see
  the overlay's dashed selection border baked into the screenshot. Fixed by
  `CaptureCompletionSequencer`: `Hide()` first, then wait a short real delay
  (a `DispatcherTimer`, ~150ms) before notifying, giving the compositor time
  to actually produce a frame without the overlay. Any code path that hides
  a window and immediately screen-captures needs this same
  hide-then-wait-then-capture ordering, not just hide-then-capture.
- **Never let the auto-save decide whether the clipboard gets filled.**
  `ImageUtils.SetClipboard` used to `File.WriteAllBytes` the auto-save copy
  *before* calling `Clipboard.SetDataObject`, so any write failure — a
  user-configured `SaveFolder` on a detached drive, a deleted folder, a
  window title long enough to blow past `MAX_PATH` — threw before anything
  reached the clipboard. The user-visible symptom is indistinguishable from
  "the app did nothing": Ctrl+V pastes whatever was there before. The write
  now goes through `ImageUtils.TryWritePng` and only contributes the CF_HDROP
  entry when it actually succeeded, and `CaptureFilePath.Build` truncates the
  title-derived name to keep the path within 250 characters (it can't when
  the folder plus timestamp suffix alone exceed that). `Build` also appends
  `_2`, `_3`, … when a path is taken — `EditorWindow` counts both existing
  files and paths reserved by still-open editors, since a new editor only
  writes its file on `Loaded` — so two same-second captures of one window
  don't keep overwriting each other.

- **`Clipboard.SetDataObject(data, copy: true)` can deadlock with a clipboard
  watcher for about a second, then throw `CLIPBRD_E_CANT_OPEN`.** See
  `ImageUtils.TryCopy`, which stores the data itself and keeps answering the
  watcher while it waits.

- **`RenderTargetBitmap.Render` does not run layout.** It draws whatever
  the visual tree looked like at the last layout pass. `EditorWindow`
  renders the composite in the same event that just added or changed an
  annotation, so for a while the newest edit was simply missing from the
  clipboard and the auto-saved file — a fresh mosaic looked applied on
  screen while the pasted image still showed the original pixels. Fixed by
  calling `ImageContainer.UpdateLayout()` first. The same render also
  temporarily sets every resize handle and selection outline to `Hidden`
  (not `Collapsed`, which would change each annotation's layout), since
  they share the visual tree with the annotations and were otherwise baked
  into every output image.
- **An unsized element inside a `ScrollViewer` stretches to the viewport.**
  `ImageContainer` had no explicit size, so it took the editor window's
  width, and `RenderComposite` (which renders it at its laid-out size)
  padded every capture narrower than the window: a 40×30 capture saved as
  1075×30. `ImageContainer.Width/Height` are now pinned to the bitmap, and
  `EditorWindowAutoSaveTests` checks the saved PNG's dimensions.

## How a capture reaches a terminal app (WSL / Claude Code)

Worth knowing before "fixing" a paste problem on the Kakusho side, because
most of this chain isn't Kakusho's:

- WSLg bridges the Windows clipboard to Wayland, but it normalizes **every**
  clipboard image down to a single `image/bmp` type — verify with
  `wl-paste --list-types` from WSL. It does this regardless of what the
  Windows side offered (the "PNG" format, CF_DIB, 24bpp vs 32bpp all come out
  as one 32bpp BI_BITFIELDS BMP), so putting richer formats on the clipboard
  buys nothing for WSL consumers.
- CF_HDROP does **not** survive that bridge either: a file-drop-only clipboard
  looks completely empty to `wl-paste` (no `text/plain`, no `text/uri-list`).
  The CF_HDROP entry is still useful for native Windows apps, just not for
  anything reading the clipboard from inside WSL.
- Claude Code's CLI reads images with
  `wl-paste --type image/png || wl-paste --type image/bmp` (with a
  `powershell.exe … Clipboard::GetImage` fallback when it detects WSL) and
  converts a leading `BM` magic to PNG itself, so the BMP-only view is fine.
- Debug this end-to-end by running those exact `wl-paste` commands from WSL
  against a live clipboard rather than reasoning about clipboard formats —
  the Windows-side view and the WSL-side view differ enough that only the
  latter tells you what a terminal app will actually see.

## Testing conventions

Pure/testable logic is deliberately extracted into small classes that can be
unit tested without a UI thread or an actual Win32 window: `ArrowGeometry`,
`FreehandGeometry`, `PasteCascade`, and `CaptureFilePath` are WPF-free, and
`AppSettings`/`HotkeyBinding` only touch WPF for `KeyInterop` when formatting
a binding for display. When
adding new geometry/state-machine-like logic, prefer this pattern over
burying the logic inside a `Window`'s code-behind where it can only be
exercised by driving the real UI.

The same trick works for *ordering/timing* logic, not just math:
`CaptureCompletionSequencer` takes the actual hide/schedule/notify/close
steps as injected delegates (`Action`, `Action<T>`, `Action<Action,
TimeSpan>`), so a test can assert the call order and the requested delay
using plain fakes, with no `Window`, `Dispatcher`, or STA thread involved.
Prefer that over reaching for a real window: it stays the cheapest and least
flaky way to cover orchestration.

When something genuinely can't be faked, `test/Kakusho.Tests/Sta.cs` runs a
body on a dedicated STA thread (there's no xunit-wide STA harness; tests opt
in individually). Three things currently need it:

- `ImageUtilsClipboardTests` — OLE clipboard calls only work from an STA
  apartment. These tests **replace whatever the user has copied**, which is
  the price of verifying the one thing that matters: that an outside app can
  read back what Kakusho put there (asserted through
  `System.Windows.Forms.Clipboard.GetImage`, i.e. the exact call PowerShell's
  `Get-Clipboard -Format Image` makes).
- `EditorWindowAutoSaveTests` — constructs a real `EditorWindow`, `Show()`s
  it, and pumps its dispatcher to `DispatcherPriority.ApplicationIdle` so the
  `Loaded` handler (which is what auto-saves and fills the clipboard) has
  actually run before asserting. A window does briefly flash on screen.
- `EditorWindowCopyErrorTests` — the same, with another thread holding the
  clipboard open (`SharedClipboard.WhileHeldByAnother`).

Test classes that touch the clipboard join `SharedClipboard.Collection`, and
access it through `SharedClipboard.RetryWhileBusy` or `ReadWhenFree`, unless
the test is about a busy clipboard itself:
clipboard watchers such as WSLg's `msrdc.exe` open it after every change, and
a read at that moment returns null or, if it lasts past a second, throws.

This needs `<UseWPF>`/`<UseWindowsForms>` in `Kakusho.Tests.csproj`; note the
test project keeps `ImplicitUsings` *enabled*, so new test files touching both
namespaces need the same explicit aliasing discipline the app project gets
from having them disabled.
