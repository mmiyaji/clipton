# Clipton

Clipton is a local-first clipboard manager for Windows. It keeps recent clipboard history, registered text snippets, and quick paste commands close to the keyboard while avoiding cloud sync and telemetry. The only network access is the optional Microsoft Store update check.

![Clipton overview with quick menu, clipboard history, and snippet editor screenshots](docs/images/clipton-readme-overview.png)

## Features

- WinUI resident app with a system tray icon.
- Global hotkey menu, default `Shift+Alt+V`, with preset fallback shortcuts when the default is unavailable.
- Clipboard history capture for text, RTF, HTML, images, and file drops.
- Keyboard-driven quick menu with folder navigation, search, plain-text paste, temporary mask reveal, and timestamp display.
- Default and rich quick menu styles, including thumbnail and image preview support.
- Paste history items in their original clipboard format when possible.
- Registered snippets with folder support.
- Register snippets directly from history.
- Microsoft Store update checks and installation from the About page. Automatic checks are on by default and can be turned off.
- Terms of use, privacy policy, and third-party licenses can be read in the app.
- Configurable hotkey, startup registration, light/dark/system theme, language, and saved history limit.
- Pause capture, clear history, sensitive-content masking, PIN lock, and encrypted local history.
- Local-only privacy posture: no cloud sync, telemetry, crash reporting, ads, or third-party data sharing. The Store package asks the Microsoft Store whether an update exists and sends no clipboard data.
- UI strings for English, Japanese, German, Spanish, French, Korean, and Simplified Chinese.
- Unit tests for history, hotkeys, settings, localization completeness, clipboard bridge behavior, encrypted persistence, and quick menu theme palettes.

## Run

```powershell
dotnet run --project src\Clipton.WinUI\Clipton.WinUI.csproj
```

The app starts in the tray. Double-click the tray icon to open the settings/history window.

## Test

```powershell
dotnet test Clipton.slnx
```

Coverage measurement is documented in [docs/COVERAGE.md](docs/COVERAGE.md).

## Local data

Settings, snippets, encrypted history, and thumbnails are stored under `%APPDATA%\Clipton` by default. The app can also be launched with `--data-dir <path>` for isolated validation runs.

- `settings.json`: hotkey, startup, language, and history size settings.
- `snippets.dat`: encrypted registered text snippets. Legacy `snippets.json` is migrated when found.
- `history\manifest.dat`: encrypted-history ordering and format metadata.
- `history\items\*.dat`: encrypted clipboard history payloads, one item per file.
- `thumbs\`: local image thumbnails used by the quick menu.
- `%LOCALAPPDATA%\Clipton\TempPaste`: temporary files used for paste and image preview operations.

Clipboard history is encrypted and persisted locally by default. Users can disable encrypted local history in the settings window. When enabled, history payloads are protected with Windows user-scoped DPAPI. Older single-file, segmented, and chunked history stores remain readable and are upgraded to the current itemized format.

See [docs/PERSISTENCE_PERFORMANCE.md](docs/PERSISTENCE_PERFORMANCE.md) for the persistence performance comparison.

## Privacy

Clipton reads clipboard content only to show recent clipboard history and paste selected items. The current version does not upload clipboard content, settings, snippets, or usage data to any server.

- Privacy policy: <https://mmiyaji.github.io/clipton/privacy/>
- Terms of use: <https://mmiyaji.github.io/clipton/terms/>

## Portable build

The default build relies on the Windows App SDK runtime that the Store package depends on. `-p:CliptonPortable=true` bundles the .NET runtime and the Windows App SDK instead, so the executable runs without a shared runtime:

```powershell
dotnet publish src\Clipton.WinUI -c Release -r win-x64 -p:CliptonPortable=true -p:Platform=x64 -o <output>
```

The Store package and development builds are unchanged. Third-party licenses are listed in [docs/THIRD_PARTY_NOTICES.en.md](docs/THIRD_PARTY_NOTICES.en.md) and shipped as `THIRD-PARTY-NOTICES.txt`.

To create the public portable ZIP from a fresh publish directory (without debug symbols or any user data), package the exact restored runtime licenses and notices too. This helper requires PowerShell 7 (`pwsh`):

```powershell
pwsh -File .\tools\ci\package-portable.ps1 -PublishDirectory <output> -OutputZip <release-folder>\Clipton-27.102.1-win-x64-portable.zip
```

The script records package versions and hashes in `licenses/LICENSES-MANIFEST.json`, rejects unreviewed dependencies, and writes `SHA256SUMS.txt`. The Windows SDK .NET projection package contains a license URL rather than a standalone license file; its exact NuGet metadata is included. The portable archive is unsigned.

## Versioning (CalVer)

New stable releases use `YY.MDD.N` (JST release calendar date, no leading zeroes); e.g. `27.102.1` means January 2, 2027, first release of the day. Increment `N` for another release on the same date. The Git tag is `v27.102.1`; the MSIX, file, and assembly version is `27.102.1.0`. Keep the fourth Store version component zero, and never replace a published tag or ZIP. Numeric ordering makes all new CalVer releases newer than the historic `1.0.x` releases. The legacy tags and downloads remain unchanged.

The current distribution has no separate beta update channel: Store updates are selected by Microsoft Store, and GitHub portable downloads are manual. Beta suffixes are not permitted in the stable version/Store package workflow; introduce a separate explicit channel before distributing beta builds. `tools/ci/verify-release-version.ps1` validates date, range, version parity, Store identity, previous version, and (for release builds with complete tags) tag history. `tests/ReleaseVersion.Tests.ps1` exercises leap days, numeric ordering and mismatches. See [release quality gate](docs/RELEASE_QUALITY_GATE.md).

## Store readiness

The current release candidate is `27.102.1`; the preceding GitHub release is `1.0.2`. The WinUI packaging project produces the Store upload bundle, and `tools\ci\verify-store-package.ps1` verifies package structure plus all seven shipped UI languages. Microsoft Store submission still requires final Partner Center metadata, clean-profile installation, and WACK validation.

- Store preparation checklist: [docs/STORE_PREP.md](docs/STORE_PREP.md)
- Store listing draft: [docs/STORE_LISTING.md](docs/STORE_LISTING.md)
- Store screenshots and trailer are generated into the untracked `artifacts/store/` folder; see [docs/STORE_ASSETS.md](docs/STORE_ASSETS.md)
