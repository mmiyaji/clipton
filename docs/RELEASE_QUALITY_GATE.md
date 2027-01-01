# Clipton 27.102.1 release quality gate

This is a release candidate check, not authorization to upload or publish.

## Package and automated checks

- Use the JST calendar version `YY.MDD.N`, no leading zeroes, with `YY.MDD.N.0` numeric for MSIX and assembly/file versions. Same-day releases increment N. The current stable release lane does not accept beta suffixes.
- Before tagging, fetch all tags and run `pwsh -File tools/ci/verify-release-version.ps1 -CheckTagHistory`. The tag-build workflow additionally verifies the exact `vYY.MDD.N` tag. The manual Store-publish workflow must also be dispatched from the exact stable tag, not a branch. Historical SemVer tags remain intact; never move/overwrite a published tag or asset.
- Run `pwsh -File tests/ReleaseVersion.Tests.ps1` (no separate Pester installation needed).

- Build the x64 Store upload package with the packaging project. Run `tools/ci/verify-store-package.ps1` on the exact artifact. The app identity, publisher and version must match the manifest; the bundle must carry the x64 executable, the seven supported languages, only `runFullTrust`, and `CliptonStartup` disabled by default.
- Run `dotnet test Clipton.slnx -c Release` and retain the separate Core, WPF and WinUI counts.
- Record the build commit, package SHA-256, Windows build, architecture and signing source with the test evidence.

## Required signed in-place upgrade

1. Use a disposable Windows user profile or throwaway VM. Do not overwrite the development workstation's installed Store copy, run the app against real clipboard history, or grant a test certificate trust on the normal host. The current Store package and the candidate must have the same package family for a Store-path claim. A test-signed same-family pair can test that isolated pair but does not prove the Store delivery path.
2. In the old version, launch normally from its Start registration, without `--data-dir` or `CLIPTON_DATA_DIR`. Seed a synthetic text history marker, a synthetic rich clipboard item, a snippet and a recognizable non-default setting. Confirm restart and persistence with the old package, then record the package family/version and close it normally.
3. Install the newer signed package **over** the old one. Do not uninstall the old package or clear its data. Launch the newer package through the same normal registration. Check full package identity/version; all seeded items must be visible, settings must still apply, and new history must still save and reload. Inspect `CliptonStartup` along with the setting; if checking enabled state, enable it only inside the disposable profile.
4. Verify cross-app original-format paste and newest-query-wins during fast search on synthetic data. Keep screenshot evidence free of real clipboard contents.
5. Keep signed upgrade and WACK checks open separately until run. Unit DPAPI tests and an unsigned package pass do not substitute for either gate.


## Rich quick menu: image selection and paste

- Use an isolated Windows profile or test VM, two empty local receivers, and a synthetic image. From the first receiver, open the rich quick menu, select the image, and immediately press Enter; repeat after the preview is displayed. Include rapid repeated Enter, and force preview decoding to complete during the hide-to-paste interval in a diagnostic build. After the handoff, neither window may reactivate and the original receiver must receive the image exactly once. The second receiver must receive no Paste.
- Verify that reopening from a different receiver does not run an old deferred action against the new target. If the original target cannot be restored or no longer owns foreground immediately before key injection, no Paste should be sent to another window.
- On a 1080 px portrait display at 125% and 150% scaling, test the center and both horizontal edges. Check the actual work area, preview/menu clipping and overlap, keyboard focus, and restore behavior after dismissing the preview.
- Lifecycle unit tests do not verify Windows activation, physical monitor positioning, or the real Paste recipient. Do not run this check over a live clipboard or the installed Store profile.
