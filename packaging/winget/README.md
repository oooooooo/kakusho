# winget manifests

Templates for submitting Kakusho to
[microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs), which is
what makes `winget install oooooooo.Kakusho` work. The binaries themselves are
hosted on this repo's GitHub Releases; winget only stores these manifests and
the installer's SHA256.

## First submission

1. Push a `vX.Y.Z` tag so `.github/workflows/release.yml` builds the installer
   and cuts the release. Note the SHA256 it prints (also published as
   `SHA256SUMS.txt` on the release).
2. Copy the three YAML files somewhere and replace `__VERSION__`, `__SHA256__`
   and `__RELEASE_DATE__` (`YYYY-MM-DD`).
3. Validate and test-install locally:

   ```powershell
   winget validate --manifest <dir>
   winget install --manifest <dir>
   ```

   The install has to work unattended — winget-pkgs validation runs it in a
   sandbox with no user present.

4. Submit:

   ```powershell
   winget install wingetcreate
   wingetcreate submit <dir>
   ```

The PR gets automated validation plus a moderator review. Expect a SmartScreen
warning on the installer until it's signed with a certificate from a trusted CA
— a self-signed one (what `scripts/Sign-Kakusho.ps1` produces for local
development) is not trusted anywhere else and must not be used here.

## Subsequent versions

Once the package exists in winget-pkgs, don't hand-edit these templates —
`wingetcreate` regenerates the manifest from the previous version:

```powershell
wingetcreate update oooooooo.Kakusho --version X.Y.Z --urls <installer-url> --submit
```

This can be automated on every release with the
[winget-releaser](https://github.com/vedantmgoyal9/winget-releaser) action; it
needs a PAT with fork/push access to your winget-pkgs fork.
