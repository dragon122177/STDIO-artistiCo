# Studio Art

Native Windows studio for image composition, illustration editing and visual asset processing.

## Project layout
- `src/VCVH.Core/`: catalog, game assets, backups, image processing, local AI.
- `src/VCVH.Desktop/`: WPF application, localized interface and resources.
- `tests/VCVH.Core.Tests/`: automated validation.
- `scripts/`: build, developer tools, animation workflows.
- `docs/`: technical documentation.
- `database.db`: master catalog shipped with the app.

The native edition is the sole active architecture. Original source attribution and license terms are retained below and in the accompanying notices.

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

## 0.5.27.0 — Standard mod integrity
Tools → Installed mod integrity checks tracked normal card art, profile icons, sleeves and card cases at installation selection/startup or on explicit request. New successful replacements save installed SHA-256 hashes and content-addressed source images locally under backups/installed-mods (or backups/accessories/installed-mods). Full accessory sets are tracked together, including all seven case textures. Legacy backups lack applied hashes and are reported as unverified; they are not automatically adopted. Changed hashes cannot establish whether Konami or another mod made the change. Unlink archives only groups whose tracked bundles are all missing or changed; partial/live/unverified groups are blocked. No game files or backups are written by Check or Unlink. Tracked restores reject changed resources and stale original backup hashes; untracked legacy restore behavior is unchanged. Saved sources can be reused manually with the current catalog; no automatic reapplication of old bundles. Over-frame gate recovery is unchanged. Native Windows validation required.

## 0.5.27.1 — Optional sleeve detail reinterpretation
In the sleeve replacement framing dialog, enable **Reinterpret pixels (gentle detail)** for a conservative second-level Haar detail enhancement (luma and RGB). Disabled by default; other accessories and frame-only editing are unchanged. Native-size output is processed after composition and normal resizing. The filter preserves dimensions and alpha byte-for-byte, skips blocks containing nonopaque pixels, and limits channel adjustments to two byte levels. Flat colors and partial edge blocks remain unchanged. Preview is approximate. The filtered PNG is saved by the existing source history, and the original input is never overwritten. Visual changes are subtle, not mathematically lossless RGB. Windows validation and in-game visual confirmation required.

## 0.5.27.2 — Independent image reinterpretation
Tools → Image reinterpretation → Upload image opens a local original/filtered preview with the same optional gentle Haar Y/RGB filter used for sleeves. No game path, model download or network service is needed. Preview scaling is display-only; saving exports a separate RGBA8 PNG at the original dimensions with lossless compression and exact decoded alpha. RGB changes are bounded to ±2 levels; nonopaque blocks remain untouched. The original and existing output files are never overwritten. Supports single-frame ordinary 8-bit PNG/JPEG/BMP/WebP, up to 32 megapixels; rejects 16-bit PNG and animated images rather than silently reducing precision or discarding frames. Existing SafeImage decoding does not preserve ICC profiles or metadata; the tool is not a metadata/bit-depth preserving archival converter. The Windows workflow validates the build and regression tests.

## 0.5.27.3 — Optional card case reinterpretation
The single-orientation card case framing dialog and the seven-texture import confirmation now offer the same disabled-by-default Reinterpret pixels (gentle detail) checkbox as sleeves. Each native texture is filtered once after existing framing, with unchanged alpha and dimensions, bounded RGB adjustment, verified PNG staging and existing rollback/backup behavior. Full-set thumbnails display original inputs. Original files are untouched; no filtering occurs when restoring or when the option is off. Native game validation is still required.

## 0.5.27.4 — Completed update storage maintenance
On normal startup, after the editor opens and while holding its exclusive session lock, reclaim known successful update staging folders in .vcvh-updates. Both candidate and installed PASS markers and the installer acknowledgement are required. Interrupted, failed, unrecognized or linked folders are left alone; a pending update journal blocks cleanup. Original game backups, saved artwork and layers, databases, model libraries and installed-mod history are not touched. No periodic artwork backups or preview snapshots are introduced. Previous successful updater runtime copies are no longer kept indefinitely.

The updater now uses a single fixed work slot, `.vcvh-updates/current`, regardless of version. It reclaims verified completed legacy GUID slots, keeps interrupted or unknown folders for review, and refuses to overwrite an occupied current slot. Recovery accepts legacy GUID slots and the new fixed name. No successful version archives are retained by design.

## 0.5.27.5 — Responsive accessory editing
Crop/zoom previews render off the UI thread with a single in-flight job and latest-only results. Display uses frozen BGRA bitmaps instead of repeated PNG compression. Apply runs off the UI thread using original-resolution inputs; closing the editor is blocked only while saving. Rapid accessory selection is coalesced and cancelled, with one decoder at a time and original PNG export retained. Haar detail coefficients are computed once per 2x2 quadrant without changing its mathematical result. No changes to game backup/transaction behavior or output resolution. Performance needs real Windows interaction measurements.

## 0.5.28.0 — Wallpaper Editor validation candidate
Separate Wallpapers tab scans LocalData/0000 and StreamingAssets for per-wallpaper container paths, including TCG/OCG variants. Shared wallpaper/common is excluded. Inspect native layers, preview and extract; only isolated single-texture, single-serialized-file bundles are editable candidates. Prepare a replacement with the native crop tool and export one selected verified bundle in a drop-in 0000 ZIP. No direct installation or changes to data.unity3d, shared effects, existing background tools, or game files. Unknown/complex layouts are not writable. No complete layered composition, batch export or live video playback yet. Actual installed bundle coverage and in-game placement must be verified with a real installation. Container family evidence: https://github.com/daominah/yugioh_master_duel_card_art#wallpapers and https://nauder.dev/floowandereeze-and-modding-qt/features/wallpaper/ .

Wallpaper discovery now runs once on first opening for the selected installation, with a single replace-in-place metadata index per installation. Unchanged files (including non-wallpaper bundles) are reused; changed files are rescanned, unreadable entries retried and removed files omitted. Refresh and Full rescan are manual. Rapid selection cancels obsolete previews with one decoder at a time. Cached rows never authorize writes: export rechecks current bundle metadata. Game testing is required.

### Manual resource discovery
Accessories and Wallpapers now load saved local JSON metadata on first tab opening and reuse the in-memory catalog afterward. No game bundle enumeration or timestamp scan occurs on opening these tabs. Use Find new resources / Find wallpapers after a game patch; Full rescan forces a complete rebuild. No automatic first scan if the index is missing. Existing accessory v3 cache is reused. Installed-mod integrity still checks explicitly tracked modified bundles separately; no changes to original backup or restore safeguards.

## 0.5.28.1 — Visible version and wallpaper customization
The title bar, header and About page show the full installed four-part version, including the revision. The native wallpaper layer editor defaults to Fit with transparent margins, offers Cover/zoom/position and Stretch, and provides the same opt-in Haar pixel reinterpretation as sleeves, applied once at native size. ZIP export still operates on isolated verified texture copies, retaining game placement and existing animation; complex/shared bundles are inspection-only. Full animated layer composition remains unverified.

## 0.5.28.2 — Manual background refresh
The Background tab reads a single replace-in-place saved PNG/diagnostics cache per shared game file, not data.unity3d. An empty cache requires one explicit Refresh installed background. Later tab openings reuse the saved preview. Apply/Restore recheck the shared file stamp, texture identity and unrelated resources, and reuse the already verified candidate image instead of performing another full inspection after installation. Cached preview exports are labeled as saved. No changes to original background backups or other user files.

## 0.5.28.3 — Unified manual resource synchronization
The always-visible Sync all game resources button and catalog refresh buttons share one coordinated sequential job: refresh card database, locate and sync the OF registration, incremental accessory and wallpaper catalogs, shared background, symbols, cut-in status and tracked mod integrity. Each step reports its own result; a failed step does not masquerade as success. No game mod restoration or installation is triggered. Dedicated repair/full-rescan tools remain available. Accessory and wallpaper indexes and the background preview are reused on tab opening. Symbol atlas is loaded by explicit sync rather than tab opening. The first sync can still be slow; card catalog and asset-family scans are separate passes, not a single physical traversal.

## 0.5.28.4 — Original-only standard mod backups
Standard card art and accessory integrity tracking stores metadata and hashes only. No copy of an applied image (including the latest) is created. The original game bundle backup remains untouched. Tools → Keep original backups only explicitly removes all verified generated image copies referenced by the old standard mod registry for this installation, including current and archived sources. Unknown or modified files, explicit projects and original backups are not deleted. Over-frame recovery snapshots and saved editable layers are separate existing features and are not cleaned by this action.

## 0.5.28.5 — Interactive card case safe area
The single-orientation Card Case framing editor includes raw texture, adjustable safe-area guide and approximate compact crop simulation. Place mode supports shrinking to 35%, enlarging to 150%, dragging, wheel zoom, normalized position sliders and transparent native margins. Original Stretch remains available. Overlay margins are user-adjustable, not measured game geometry; the overlay never enters the exported PNG. Native texture sizes and existing sprite geometry remain unchanged. Full-set import still expects prepared native textures. Original-only standard mod tracking from 0.5.28.4 applies to cards, sleeves, icons and cases; background retains its original backup and separate display cache. OF recovery snapshots remain separate. Wallpaper ZIP export does not create installed-mod history.

## 0.5.28.6 — Named wallpaper groups and static composition preview
Wallpapers are grouped by wallpaper index and separated into regional variants. Display names are looked up from the already saved local IDS_ITEM accessory index using item IDs 1130000 + wallpaper index, with localized/English fallback and numeric labels when unavailable. Expand a group and select a native texture to edit/export. Selecting a variant previews a uniquely identified foreground/background candidate pair at native relative size and common origin, or a contact sheet of up to 12 layers when ambiguous. Icons and extra layers are not automatically composited. Preview is approximate and does not reproduce Unity transforms, effects or motion. No game files or new applied artwork backups are written. Sync all resources first if local name metadata is missing.

## 0.5.28.7 — Native card case slot alignment
Single-orientation replacement now opens separate native-size editors for Small, Medium and Large as applicable, each with a verified original backup texture overlay (or explicitly unverified installed reference before first backup). Each slot has independent placement and optional native detail filtering. Original comparison and adjustable manual guide never export. All prepared textures must match their slot dimensions and are staged, pixel-verified and installed transactionally; cancelling any slot installs none. No permanent new artwork copies. The reference is a texture, not a decoded Unity sprite mesh or an exact in-game UI crop. Actual compact UI rendering still requires game validation.

## 0.5.28.8 — Incremental card index and background initialization
Global sync now stores a single installation-scoped card metadata index, including empty non-card bundle classifications, card art IDs and encrypted CARD_* metadata. After the first successful baseline, unchanged length/timestamp entries are reused; new or changed files are inspected and deleted paths removed. Known card-data read failures preserve the existing master catalog. The full Update DB repair remains available. Background loads its saved preview, initializes only that resource once if missing/corrupt, and global sync reuses an unchanged shared-file stamp. A dedicated Refresh background only button bypasses all other scanners. Directory enumeration/stat checks are still necessary; separate accessory/wallpaper indexes, OF checks and first-session card symbol atlas loading remain. No automatic game mods are restored. Local game performance requires measurement.

## 0.5.28.9 — Unified scanning and personal appearance
Global sync enumerates the asset roots once, checks each file stamp once, and opens each changed bundle at most once for the required card/accessory/wallpaper classifiers. Existing index schemas and paths remain reusable, and standalone full-rescan repair buttons remain available. Shared/OF/symbol/cut-in/integrity steps are separate and each sync step reports local elapsed time. Card metadata and master catalog validation remain required; unchanged classifications are reused, unreadable prior entries are retained for retry. Thumbnail cache bounded to 384 entries; accessory/wallpaper search coalesces typing. Top-level Change app background and Options reset customize only Studio Art: one locally saved static PNG, bounded to 2560×1440, dimmed behind opaque readable panels. No extra versioned backups or telemetry. Real-world speed and rendering require local validation.

## 0.5.29.0 — Smart performance
True access-order LRU (384 thumbnail entries), native card texture decoding directly into memory with existing pendulum normalization and OF foil preview behavior; no thumbnail PNG disk roundtrip. Viewport loads cancel obsolete scroll requests and do not touch off-screen cache hits. Incremental catalog writes stage validated rows and transactionally update/delete only changed master records; user.db untouched. Global scan can be cancelled before its index commit, after which finalization runs to completion. Tools performance monitor reports process RAM, managed heap, cache metrics and last sync timing on demand, with a clear-cache button. No telemetry. Full-resolution exports unchanged. Actual latency and memory improvements not yet measured on the user's installation; progressive full-size preview and cross-editor priority scheduling are future work.

## 0.5.29.1 — Card icon atlas compatibility
Fractional Unity texture rectangle coordinates are converted by rounding both edges, with strict bounds and finite-value checks. Invalid individual rectangles no longer prevent valid icons from loading; skipped count and first 20 diagnostics are shown in the status tooltip. Entirely invalid or unsupported atlas layouts remain errors. Read-only; no game asset changes. Actual atlas validation requires the game installation.

## 0.5.29.2 — Direct wallpaper editing
Apply an isolated native wallpaper texture directly to its resolved active bundle, using the existing transaction, pixel verification and hash-only installed-mod registry. A single original bundle backup per installation/resource is retained in the wallpaper backup root; restore is guarded against displaced mods. ZIP export remains a separate optional action. Explicit native PNG extraction saves the currently installed texture in `extracted/wallpapers/<id>/<region>/<bundle>-<texture>.png` beside the app, with confirmation before overwriting; no automatic artwork copies. Complex/shared bundles remain read-only and layers are edited individually. Actual game appearance requires local testing. First backup captures the pre-edit bundle, not necessarily vanilla if it was modified outside Studio Art.

## 0.5.29.3 — Wallpapers in the existing mod ZIP queue
The Wallpapers tab Add to ZIP action queues one editable layer, or all editable layers of a selected region after confirmation (read-only layers are excluded and counted). Entries are keyed by wallpaper ID, region and bundle, so foreground/background/thumbnail/icon textures do not replace one another. Standard Mod pack/unpack exports the current installed bundles after identity, dimensions and isolation checks; README and the existing with/without manifest modes are unchanged. No new copies are stored when queuing. Complex/shared textures and effects are not included. Single-layer customized ZIP export remains optional.

## 0.5.29.4 — Import standard mod ZIP
Mod pack/unpack now imports the standard 0000/<prefix>/<bundle> ZIP with or without a v1 manifest. With manifest, verify SHA-256 and manifest identities; without it, resolve known resources from the local card/accessory/wallpaper catalogs. Reject unknown paths/bundles, duplicates, incomplete accessories, over-frames and oversized payloads. Stage each replacement by decoding its native texture into a copy of the current game bundle and verify the pixels; review resource list and confirm before installing. Original bundle backup retained once, temporary data removed on success, rollback attempted on file-write failure. Hash-only tracking is recorded after the game-file transaction; independent registry failures are reported. Existing untracked modifications cannot be guaranteed vanilla. No executable or foreign serialized object import. Actual game round-trip testing pending.

## 0.5.30.0 — Personal Theme Studio
Options > Personal Theme Studio customizes the twelve existing navigation tabs individually: normal/hover/selected static images, backdrop, button and icon dimensions, image offsets and fit, text layout/label/size, border and color. Choose sidebar or top tabs, adjust the application palette and background dim, save up to 32 named themes. PNG assets are optimized and deduplicated by SHA-256 in %LOCALAPPDATA%/VCVH/Appearance/theme-assets; presets are stored in themes.json and survive app updates. No timers or animated images. Classic appearance remains available. Existing editor action buttons retain their original layout and receive the shared colors. Theme ZIP exchange is not included in this release. Real desktop appearance and resource measurements require local testing.

## 0.5.30.1 — Automatic Pop-Out
Optional per-navigation-button 3D Pop-Out Card Effect checkbox. With a normal image configured, render the transparent PNG in a foreground canvas outside the frame, lift it automatically, reserve normal and hover bounds, and enlarge by 8% and lift by 6 device-independent pixels on hover. Existing image size, positioning, fit and hover/selected image choices remain available. Without a normal image, keep the standard fallback glyph. Saved themes retain this option; old themes default to disabled. Static 2D layers only; no continuous animation or game changes. Extremely large combinations may need navigation scrolling; local visual testing required.

## 0.5.30.2 — Neon Idol visual base
A built-in customizable, character-free Neon Idol theme: purple/pink/cyan palette, compact sidebar, native gradient and vector decoration, Idol/Circuit/Star/Clean frame choices per navigation button, static hover accent and optional custom header image. First theme-enabled launch activates the starter only if no theme library exists; saved themes and explicit classic choices are preserved. Find Neon Idol base in Personal Theme Studio to load it explicitly. All artwork remains optional and user-owned. No timers, shaders, blur or permanent animation. Package health check instantiates the real button template; full visual acceptance and performance measurement remain local.

## 0.5.30.3 — Color Harmony & Palette Presets
Dedicated palette dialog with automatic harmony checkbox, base color, complementary/split-complementary/analogous/triadic/monochrome modes, deterministic dark UI generation and contrast adjustment, manual RGB/hex control and swatch preview. Up to 64 separate color-only presets; full themes remain independent and retain art, geometry and individual color overrides. Clear individual overrides to inherit global colors. Palette and theme edits persist when Save & apply is committed. Contrast target applies to generated shared text/surfaces, not arbitrary user images or overrides. No background work.

## 0.5.30.4 — Theme layout safety hotfix (includes Color Harmony)
Fix the 0.5.30.2 full-height decorative header regression: bounded noninteractive header geometry, explicit auto/auto/star/auto main grid, always-accessible theme/classic controls and status updater. Starter is opt-in; existing saved themes and palettes retained. Failed theme layout falls back to classic and clears active selection without deleting presets. Packaged STA check measures the actual main window content at 1400×800 and 1100×620 in sidebar and top-tab configurations, selects Card Art and Options, checks header/navigation/content/update bounds, and verifies classic recovery without running startup game scans. Local display/DPI acceptance still required. Supersedes the unpublished 0.5.30.3 branch.

## 0.5.30.5 — Theme JSON recovery
Recover legacy boolean values encoded as strings or 0/1, salvage valid themes/palettes independently, preserve exact original settings in a content-hashed recovery copy before atomic repair, and start in classic mode. Invalid presets remain in the recovery copy. No game assets or theme image files are changed. Tests cover Sidebar conversion, malformed JSON, and partial recovery.

## 0.5.30.6 — Fast verified releases
Windows PR CI still restores/audits, builds, tests, packages and checks the actual executable. The verified release ZIP is compressed once and uploaded with provenance (source tree, version, repository, run, SHA-256). For a two-parent main merge, the publisher may reuse only a successful same-repository PR artifact from the exact second-parent head and matching merged source tree/version/hash. Missing, expired, changed or untrusted artifacts fall back to full validation. No cross-branch compiled object cache. NuGet dependency fingerprint ignores application version-only bumps; previous cache can seed the new key. Artifact compression is disabled because the payload is already a ZIP. Actual time savings depend on runner queues, cache and artifact availability. No application behavior changes.

## 0.5.30.7 — Stage Pop visual preset
Optional Stage Pop preset with original angular multilayer vector frames, static neon strokes, gradients, vector icons, selected and hover artwork; previous Neon Idol and Technical bases remain available. User artwork and palette presets remain supported. Theme editor uses a screen-bounded two-column layout and separate global color section, with draft colors visible locally. Existing themes are not overwritten. No animation loops, blur or external graphics dependencies. Main layout smoke check exercises the Stage preset; desktop appearance and actual resource usage still require local acceptance.

## 0.5.30.8 — Stage Pop coordinated chrome
Stage Pop now uses palette roles rather than fixed button accent overrides; header equalizer, ribbon/stars, layered panel/rail borders and gradient surfaces, and decorated action buttons recolor with the saved palette. The optional Stage chrome flag is independent of old themes, and manual button color overrides still take priority. Theme Studio previews shared chrome locally and displays frame thumbnails. Native frozen vector drawings and brushes, no loops or blur. Existing classic/technical/Neon themes retained. Angular frame radius is fixed by its silhouette; width, height and primary stroke remain adjustable. Actual visual acceptance and performance measurements remain local. Supersedes unpublished 0.5.30.7.

## 0.5.30.9 — Stage frame collection
Three additional palette-driven native vector frame variants: Stage Ribbon, Stage Circuit and Stage Crown, with thumbnail selection and apply-frame-only to every navigation button without changing images, sizes or manual colors. Header artwork width and height are saved per theme. Theme Studio has a decorated palette-driven masthead and direct Colors access. Existing themes and layouts remain available. No background animation. Packaged layout check exercises the additional frames; local visual and performance acceptance remains required.

## 0.5.31.0 — Living Icons & image placement
Optional normal and hover PNG sequences (2–24 static PNG files, zero-padded filename order, same source canvas per sequence; use matching canvases for both states). Imports resize to at most 256×256 without trimming sequence canvases, deduplicate PNGs, and keep alpha. Single active sequence per window, intermittent idle bursts, hover priority, 4–10/4–15 FPS, optional hover loop, pause inactive/minimized/outside navigation viewport; two decoded sequences cached (up to 12 MiB RGBA pixels, plus overhead and in-flight decode). No per-icon timers. Optional short click feedback. Static icons auto-trim transparent margins on import unless disabled, optimize to 512 px, with zoom, drag preview, center/reset, original fit and offsets. Existing themes remain valid; full theme presets retain animations. GIF/video/spritesheet import not included. Actual animation playback, DPI and CPU/GPU/RAM measurement require Windows acceptance; automated core checks cover alpha bounds and settings. No game resource changes.

## 0.5.31.1 — Español & Living Icons guide
Adds es-MX to the existing locale discovery and Spanish translations for every key in the current English catalog and Theme Studio controls. Hardcoded controls and raw diagnostics outside the catalog may still display English. Offline Living Icons guide is accessible from Options, About and Theme Studio, with static PNG sizing, centered import, frame ordering, FPS, hover loop, cache limits and theme saving. Existing presets are unchanged. Package check verifies the Spanish catalog and guide are included.

## 0.5.31.2 — Theme image reinterpretation
Optional per-import reinterpretation for all Theme Studio image slots and both PNG sequences, using the existing SleeveDetailFilter (bounded Y/RGB Haar detail, transparent blocks unchanged). A saved global default and explicit whole-theme reinterpret-and-save action process each unique stored raster once, including active classic background copied into the theme rather than overwritten. Existing dimensions and alpha are preserved during the filter; normal import normalization remains a separate step. Original files are retained, PNG output verified, and theme references committed only after success through the existing apply/save transaction. Vector chrome and palette are unchanged. Repeated runs apply the filter again; enter a new theme name to keep the old preset. Guide and English/Spanish labels included.

## 0.5.31.3 — Local restoration evaluation
Standalone image tool adds ordinary edge-aware noise reduction and conservative contour protection alongside legacy Detail, before/after preview and clean-reference PSNR/SSIM/alpha comparison. No AI model, no resampling, no changes to other editors. Evaluate on owned clean reference art before extending to imports. English/Spanish controls. PNG output verified by existing writer.

## 0.5.31.4 — Restoration comparison
Adds an optional side-by-side original/restored view with a shared fit-to-pane scale, Spanish/English labels, and screen-bounded window sizing. Regression checks protect clean flat backgrounds and intentional gradients as well as the existing ordinary-noise and alpha tests. The restoration algorithm is unchanged; evaluation concerns visual fidelity, not provenance signals. No other editor or theme changes.

## 0.5.31.26 — VFrame final-only Overframe packages

New export defaults to .vframe, a bounded versioned non-ZIP binary container storing final 704 x 1024 PNG data once per card, explicit card/bundle/art/base IDs, compact UTF-8 title and SHA-256 per canvas. No layers, original backups, duplicated thumbnail or intermediate imagery are exported. Existing local projects and backups are not altered. Old .overframes ZIP imports remain supported. New imports verify canvas digests and the local catalog destination before applying. No additional image compression, encryption or secrecy is claimed; the public source is readable and PNG compression and removal of layers reduce overhead, with real savings dependent on source. Windows CI and real game round trip pending.

## 0.5.31.27 — Visible VFrame export

The Overframe export button explicitly displays (.vframe); import displays (.vframe / .overframes). The format help is sourced from the current executable in English, Spanish and Thai so a stale local YAML cannot advertise editable layers. Standard ZIP export is unchanged. No format or patch changes. 0.5.31.26 Native checks passed (48667026542) and its release was published; new Windows CI pending.

## 0.5.31.28 — Dual Overframe export

Separate visible export controls retain .vframe as the primary final-only format and restore explicit legacy .overframes ZIP export with its original optional editable layers. Each button uses a fixed extension and rejects accidental format switching. Legacy export uses the version-one manifest and atomic output replacement; existing import compatibility and standard ZIP export remain unchanged. Synthetic tests cover both extensions and legacy manifest/layer packaging. Windows CI and real export acceptance pending.

## 0.5.31.29 — Overframe import crash guard

Protect the complete import click path (native picker, package verification, card selection and application) with an operation-local error boundary and diagnostic log. Use a fixed valid file-dialog filter for both .vframe and .overframes, verify packages off the WPF dispatcher, prevent concurrent import clicks, and restore the busy state on failure. No package format, game patching or backup behavior changes. Windows interactive reproduction still required.

## 0.5.31.30 — Windows update replacement reliability

Retry transient atomic rename failures for up to three seconds, report the exact source/destination and native error code, preserve the original exception if rollback also fails, and launch the staged installer with its own working directory to avoid loading old runtime libraries from the installation directory. Add Windows-only locked-file success and permanent-denial rollback regression tests. No administrator elevation, security bypass, user data or package format changes. A prior failed staging slot must be preserved until its journal state is checked.

## 0.5.31.31 — VFrame in the shared mod ZIP queue

The VFrame selection dialog offers independent export or Add to ZIP. Final Overframes share the standard queue, custom description and notes. ZIP export generates one verified final-only Overframes.vframe, stores it without additional compression, and writes one consolidated README. The optional manifest includes the VFrame digest and cards. Duplicate targets and incomplete exports are rejected. Standard-only exports are unchanged; mixed archives currently require extracting the VFrame and importing it separately, with installation instructions in README. No changes to the VFrame binary format or image quality.
