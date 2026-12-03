# VH Studio Art

Development preview **0.1.64** — VCVH artwork and Master Duel resource workflow.

## Start
- Windows: double-click `Start-VH-Studio-Art.bat`. It selects an installed 64-bit Python 3.13 or 3.12 with Tk, creates the local environment if needed, installs missing pinned dependencies and launches Studio.
- Run the same BAT with `--check` for installation diagnostics or `--ai` to install optional ONNX dependencies. A healthy environment is reused without reinstalling.
- Git clone required for the built-in updater; local data stays outside Git. See [repository migration](docs/REPOSITORY_MIGRATION.md) before changing the update origin.

## Workspace
On startup, Studio detects a local Steam installation or reuses valid saved resource roots. A single profile connects automatically; multiple profiles require selection. An empty catalog is populated in the background using read-only local bundle scanning. Existing catalogs are reused. If detection fails, Game > Connect resources accepts the installation folder or the 0000 bundle folder. Game-format compatibility remains experimental.

Use Cards / Overframes / Sleeves / Accessories / Animations / Standard in the library. The main actions are organized into Game, Catalog, Registration and Maintenance menus, with contextual Import, Export and Advanced menus. Custom Overframe keeps Affinity-prepared background and subject layers, 34 frames, Link arrows and editable .vhproject files. Export .overframes or ordinary ZIPs; live application and restoration use explicit previews and private verified backups.

## Validation
`python -m unittest discover -v` runs the automated suite. `python -m tests.smoke_gui` runs the graphical smoke checks with a display (Linux: xvfb-run -a). Use Validate game for read-only in-memory checks before a controlled real-card test. Actual Master Duel compatibility remains unverified.

## Documentation
- [Architecture and action-group organization](docs/ARCHITECTURE.md)
- [Feature status](FEATURE_COMPARISON.md)
- [Real-install validation](GAME_VALIDATION.md)
- [Historical development notes through v0.1.35](docs/DEVELOPMENT_HISTORY.md) (historical descriptions may be outdated).

Animation creation remains in VH Animation Studio; distribution remains in Installer VHVC. No inherited executables or private databases are published.

The Custom Overframe editor prioritizes prepared background and Pick Up PNGs, frame selection and Apply. Project/export, defaults, masks and materials are grouped into compact menus; composition behavior is unchanged.

Link markers now fit the inactive silhouettes in the shipped Link.png, with antialiased signed-distance rims, dark inset, shadow and graduated orange fill. Both Link styles use the canonical Link template. The marker layer is cached independently of frame materials and subject placement. Existing projects keep the same mask bits. Real-game rendering has not been certified.

Library ordering applies to the entire filtered collection before pagination, in both gallery and list views. Reset filters clears search, favorites, type, availability, modification and registration filters and restores name order.

Update settings: open Settings > Configure update source to choose a trusted GitHub repository. Changing the source disables automatic updates; incompatible history requires a fresh clone. Add locale JSON files named xx-XX.json in locales/; missing keys fall back to English. Restart to select a new language.

Registry menu: enable or disable up to 100 selected, verified card registrations in one backed-up transaction; ambiguous or unknown base IDs block batch enabling. Catalog coverage exports local candidate bundle IDs, including missing and ambiguous records, without altering the catalog.

Optional local AI: point-guided SAM 2.1 and Real-ESRGAN-compatible tiled ONNX subject upscale. See [model setup](docs/LOCAL_AI.md); weights are not bundled.

Model validation: use the before/after upscale review and the local model validation CLI described in docs/LOCAL_AI.md. CI includes a real synthetic ONNX Runtime graph, not pretrained model validation.

Catalog > Review alternative art candidates compares decoded RGBA pixel hashes and local thumbnails for one selected card. It never assigns alternate identities or changes game files.

Optional SAM 3 text segmentation and ViTMatte boundary refinement use trusted local Transformers model folders; see docs/LOCAL_AI.md. No weights bundled.

CARD data: known bundle IDs first, then read-only discovery of a complete consistent set when no explicit override is entered. Pendulum texture tools support explicit 512 × 683 PNG export and verified 512 × 1024 replacement ZIP conversion for catalog-confirmed Pendulum cards. Native export remains unchanged.

Fresh installation: Python 3.13 or 3.12 + Git, then Start-VH-Studio-Art.bat. The preflight report does not include local paths or access game assets.

## Repository

The official update source is `dragon122177/STDIO-artistiCo`. Clone this repository into a new folder, run the single launcher. If you previously saved a different update source, select this repository explicitly in Configure update source. Keep local projects, library and backups outside Git. Do not force-reset an unrelated checkout.

Card browsing: select a card for an asynchronous full-resolution illustration preview. Open the selected art directly in the composition editor, or inspect textures manually. Initial catalog scanning reports file counts and discovered illustration IDs; ambiguous identities are not published as verified cards. Dark workspace theme; applying still requires verified registration identity and a confirmed backup transaction.

Windows distribution: the CI release job builds a self-contained VH-Studio-Art.exe, validates its bundled resources and publishes a versioned GitHub Release only after the matrix passes. The executable checks versioned releases, validates the asset SHA-256 and runs a package smoke check before selecting a new executable. Source mode retains the Git updater. Release assets are not Authenticode-signed. Local library, preferences and backups are not included in updates. Initial catalog scans have an activity indicator, real inventory-based progress and cancellation.

Fast catalog startup: use the CRC32 of the observed logical illustration path to find local UnityFS candidates without decoding every bundle. Candidate artwork is validated lazily; registry verification is still required before writes. If no direct candidates are found, fall back to the full scanner. Catalog > Extract cards retains the exhaustive option for missing or ambiguous artwork.

Stability: Load cards is always available for retry when idle; manual full scans share the progress/cancel workflow. Exact matches from a full scan promote provisional records without altering saved IDs. Release acceptance uses the real compiled candidate executable in an isolated updater store, including a corrupted download and preservation of existing library data. It does not substitute for updating an older installed binary over the public network or actual game validation.

Preview hotfix: direct path candidates require the matching CRC32 route and exactly one matching Texture2D name, independent of the convenience container index for read-only preview. Registration still validates illustration container metadata, including a fallback to the serialized AssetBundle container. Preview errors can be copied locally; real Master Duel pixel decode has not yet been verified.

Reader acceptance v0.1.63: generated synthetic UnityFS bundles with stripped type trees, inline RGBA and streamed BC7 textures exercise inspect/decode in source and frozen package checks. BC7 can use an independent native decoder if primary conversion fails. No real Master Duel assets are distributed as fixtures. Actual game compatibility remains unverified.

Native reader v0.1.64: Windows releases bundle a self-contained .NET 8 resource reader using AssetsTools.NET 3.0.4 / Texture 3.0.2. Artwork preview and thumbnails prefer this read-only engine, with UnityPy fallback; write/registration operations are not migrated yet. The release gate validates the native decoder against generated RGBA and BC7 fixtures before and after packaging. See licenses for third-party attribution. No original application binary or source is redistributed by this change.
