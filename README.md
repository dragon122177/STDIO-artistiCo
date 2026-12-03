# VCVH Studio Art

Native Windows studio for image composition, illustration editing and visual asset processing.

## Project layout
- `src/VCVH.Core/`: catalog, game assets, backups, image processing, local AI.
- `src/VCVH.Desktop/`: WPF application, localized interface and resources.
- `tests/VCVH.Core.Tests/`: automated validation.
- `scripts/`: build, developer tools, animation workflows.
- `docs/`: technical documentation.
- `database.db`: master catalog shipped with the app.

The previous Python edition is preserved in the `archive/python-0.1.64` branch. The native edition is now the sole active architecture. The previous migration is retained in `vcvh-native` for provenance.

## Build and test (Windows, .NET 8 SDK)

```powershell
dotnet build VCVH.sln -c Release
dotnet test VCVH.sln -c Release --no-build
pwsh -File scripts/publish-release.ps1
```

## Install the validation build
Download the VCVH-Native-Windows artifact from a successful Native checks run, extract all contents to a new folder and run VCVH-Studio-Art.exe. Keep its catalog, frames, native DLLs, licenses and localization files beside it. No Python, Git or external .NET installation is required to run the self-contained Windows package.

Version 0.5.6 introduces a native GitHub release updater. The previous Python updater is not compatible. Keep the old installation and its user database/backups intact. Actual game compatibility must be validated before applying modifications.

## License and provenance
Adapted from the licensed upstream source at commit 39e79072951166c395d7cd166c530c0b84b552e3. See LICENSE and THIRD_PARTY_NOTICES.txt for original attribution and all third-party terms. The original ImageSharp 3.1.12 dependency is restored for local noncommercial validation. See [dependency policy](docs/build-license.md) and DEPENDENCY_NOTICES.txt for licensing and known security limitations. The upstream third-party notice is preserved; the supplemental notice clarifies the current ImageSharp license.

## 0.5.3 startup reliability
The packaged EXE now has a read-only `--package-check <log>` mode: validates the catalog, class data and all 34 frames without opening the game or creating user.db. Missing resources are reported before the main window opens; startup exceptions are logged locally. The same package health check remains enabled in 0.5.4.

## 0.5.4 compatibility baseline
Versions independently confirmed in the supplied original Windows executable: ImageSharp 3.1.12, AssetsTools.NET 3.0.4 and AssetsTools.NET.Texture 3.0.2. Restore the original baseline without changing the decoder libraries. ImageSharp 3.1.12 has known security advisories, so this is a trusted-local-input validation build only. NuGet audit stays enabled, and its warnings are not suppressed. Do not open untrusted image files or distribute this validation build. Upgrade to a maintained library before wider use.

## Updates
Use **Check for updates** in the status bar. The app checks quietly at startup and asks before installation. Native releases use the `native-v` tag prefix and a verified ZIP asset. Existing catalogs, frames, locales, backups and user data are retained. The first installation requires the full ZIP. Interrupted installations retain the recovery journal and backup. This candidate requires Windows build and live update validation before use.
