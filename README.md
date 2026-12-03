# VCVH Studio Art

Native Windows studio for Master Duel card art, Overframes and Cut-ins.

## Project layout
- `src/VCVH.Core/`: catalog, game assets, backups, image processing, local AI.
- `src/VCVH.Desktop/`: WPF application, localized interface and resources.
- `tests/VCVH.Core.Tests/`: automated validation.
- `scripts/`: build, developer tools, animation workflows.
- `docs/`: technical documentation.
- `database.db`: master catalog shipped with the app.

The previous Python edition is preserved in the `archive/python-0.1.64` branch. The native edition is now the sole active architecture. The previous migration is retained in `vcvh-native` for provenance.

## Build and test (Windows, .NET 8 SDK)

Configure the Six Labors license first using [these instructions](docs/build-license.md). End users do not need a build license.
```powershell
dotnet build VCVH.sln -c Release
dotnet test VCVH.sln -c Release --no-build
pwsh -File scripts/publish-release.ps1
```

## Install the validation build
Download the VCVH-Native-Windows artifact from a successful Native checks run, extract all contents to a new folder and run VCVH-Studio-Art.exe. Keep its catalog, frames, native DLLs, licenses and localization files beside it. No Python, Git or external .NET installation is required to run the self-contained Windows package.

Do not use the older Python release updater for this edition; native automatic updates are still pending. Keep the old installation and its user database/backups intact. Actual game compatibility must be validated before applying modifications.

## License and provenance
Adapted from the licensed upstream source at commit 39e79072951166c395d7cd166c530c0b84b552e3. See LICENSE and THIRD_PARTY_NOTICES.txt for original attribution and all third-party terms. ImageSharp 3.2.1 requires a valid build license; see [build license setup](docs/build-license.md) and DEPENDENCY_NOTICES.txt. The upstream third-party notice is preserved; the supplemental notice clarifies the current ImageSharp license.

## 0.5.3 startup reliability
The packaged EXE now has a read-only `--package-check <log>` mode: validates the catalog, class data and all 34 frames without opening the game or creating user.db. Missing resources are reported before the main window opens; startup exceptions are logged locally. The official ImageSharp build license is still required; personal use does not remove the compiler requirement.
