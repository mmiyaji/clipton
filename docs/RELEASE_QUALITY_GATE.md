# Clipton 1.0.2 release quality gate

This is a release candidate check, not authorization to upload or publish.

## Package and automated checks

- Build the x64 Store upload package with the packaging project. Run `tools/ci/verify-store-package.ps1` on the exact artifact. The app identity, publisher and version must match the manifest; the bundle must carry the x64 executable, the seven supported languages, only `runFullTrust`, and `CliptonStartup` disabled by default.
- Run `dotnet test Clipton.slnx -c Release` and retain the separate Core, WPF and WinUI counts.
- Record the build commit, package SHA-256, Windows build, architecture and signing source with the test evidence.

## Required signed in-place upgrade

1. Use a disposable Windows user profile or throwaway VM. Do not overwrite the development workstation's installed Store copy, run the app against real clipboard history, or grant a test certificate trust on the normal host. The current Store package and the candidate must have the same package family for a Store-path claim. A test-signed same-family pair can test that isolated pair but does not prove the Store delivery path.
2. In the old version, launch normally from its Start registration, without `--data-dir` or `CLIPTON_DATA_DIR`. Seed a synthetic text history marker, a synthetic rich clipboard item, a snippet and a recognizable non-default setting. Confirm restart and persistence with the old package, then record the package family/version and close it normally.
3. Install the newer signed package **over** the old one. Do not uninstall the old package or clear its data. Launch the newer package through the same normal registration. Check full package identity/version; all seeded items must be visible, settings must still apply, and new history must still save and reload. Inspect `CliptonStartup` along with the setting; if checking enabled state, enable it only inside the disposable profile.
4. Verify cross-app original-format paste and newest-query-wins during fast search on synthetic data. Keep screenshot evidence free of real clipboard contents.
5. Keep signed upgrade and WACK checks open separately until run. Unit DPAPI tests and an unsigned package pass do not substitute for either gate.

