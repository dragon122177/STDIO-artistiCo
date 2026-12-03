# VH Studio Art — feature status v0.1.61


| Function | VH Studio Art |
|---|---|
| Search catalog, favorites, type filters, Steam paths | Implemented; current catalog extraction experimental |
| Preview/extract/replace Texture2D | Implemented; native ZIP export, separate backed-up apply |
| Custom Overframe subject/background and 34 frames | Implemented; prepared-art workflow, tint, placement; in-editor identity resolution (v0.1.30) |
| Direct Apply from editor | v0.1.25, prepare then explicit confirm |
| Export/import .overframes | Implemented; new exports flattened; .vhproject stores own editable layers |
| Backup/restore and history | Implemented with overlap checks; v0.1.31 individual restoration of verified pre-overframe backup and selective gate cleanup |
| Reapply after game patch | Controlled batch recovery in v0.1.29; selected saved cards compared against live pixels/gate, explicit candidate selection and confirmation; unattended repair not implemented |
| Enable gate only, force disable, sync DB with gate, repair orphans | Partial; live audit and individual gate-only enable/disable/repair implemented; batch enable/disable since v0.1.45; v0.1.34 read-only live registry status/filter sync, no identity rewrite |
| Link markers from CARD_Prop and topmost arrow rendering | Implemented experimentally in v0.1.28; explicit local load/manual selection; v0.1.40 template-fitted geometry and SDF-style shading with smooth edges; game-rendered pixel parity not certified |
| CARD_Prop type backfill and full catalog extraction | v0.1.32 conservative type backfill and new extraction classification; full scan completeness, alternate art and description exceptions pending |
| Automatic cutout/SAM2/SAM3 and Real-ESRGAN | Optional U2-Net, SAM 2.1, SAM 3 text, ViTMatte and ONNX upscale; external local models required; real-model parity unverified |
| Continuous viewport thumbnails and database custom fields/sorting | v0.1.33 persistent paged visual grid, visible-first thumbnails, shared filters/selection; continuous unpaginated scrolling and full sorting pending |
| Summon animation/cutin | Outside scope; VH Animation Studio separately |

Existing synthetic tests and graphical checks do not establish live-game compatibility. Remaining priorities include real resource validation, alternate artwork identification and catalog completeness.

Validation preparation: v0.1.35 adds read-only local probes for dependencies, registry edit/reverse, source hash integrity, and selected texture reconstruction. Actual in-game validation remains pending; see [GAME_VALIDATION.md](GAME_VALIDATION.md).

Structural cleanup v0.1.36: grouped commands and split workspace layout from controller; tests and historical notes organized separately. No new engine features.

Controller decomposition v0.1.37: six action groups sharing the original Workspace state; no new engine features. Runtime version is centralized.

Core organization v0.1.38: 35 existing engine modules moved to five explicit Python packages; no changes to game formats or runtime data.

Editor organization v0.1.39: simplified Affinity-first layout, separate view construction, same composition functions. Optional mask tools remain available.

Link precision v0.1.40: replaced fixed triangles with largest dark component, convex hull fitting, outward tip and smooth signed-distance layers; tests use bundled Link.png and six CARD records. Visual navigation cleanup deferred.

Library v0.1.42: full filtered collection sorting before pagination, one-click filter reset; gallery and list use the same results.

Updater v0.1.43: one repository identity defines the accepted origins; unrelated or unverifiable history is rejected with fresh-clone guidance. No forced reset or automatic remote change.

Updater v0.1.44: explicit configurable GitHub update source, confirmation and automatic-update reset. Locale discovery uses JSON files and English fallback. SAM2, Real-ESRGAN, full catalog and bulk gate repair remain separate work; no borrowed binaries or external databases.

Registry and catalog v0.1.45: explicit batch enable/disable with per-card verification, one gate transaction and stale-resource guards. Read-only catalog coverage JSON exposes multiple candidate bundles without claiming alternate-art identity.

Local AI v0.1.46: optional SAM 2.1 point-guided masks and Real-ESRGAN-compatible x2/x4 tiled ONNX upscale with alpha preservation, progress, cancellation and confirmation. Real weights not tested; SAM 3 remains pending.

Validation v0.1.47: visual before/after review, cancellation after inference, privacy-preserving local smoke CLI and a synthetic ONNX Runtime integration test.

Validation hotfix v0.1.48: quote CI dependency installation command and verify alpha bytes against the expected resized channel.

Art review v0.1.49: selected-card candidate comparison with exact pixel grouping, current bundle indicator, bounded thumbnails and stale-source checks. No inferred ownership or automatic registration.

Local AI v0.1.50: text-guided segmentation, per-instance connected accessory inclusion, bounded trimap edge refinement, local-only safetensors loading and editable masks. Model weights and game output not validated.

Catalog and Pendulum v0.1.51: bounded automatic CARD bundle discovery with same-root consistency and conflict refusal; explicit canonical Pendulum conversion, preserving native export and backed-up application workflow.

Hotfix v0.1.52: correct NUL byte literals in discovery and regression fixtures.

Installation v0.1.53: RGBA resampling regression fix, optional AI tests skip without numpy, read-only preflight, explicit Python 3.12 venv and base/AI checks on both OSes.

Migration v0.1.54: application snapshot, new default updater origin, existing tests and frame assets retained. Local model weights and actual game behavior remain unverified.

Launcher v0.1.55: one Windows BAT, Python 3.13/3.12 detection, isolated dependency repair, optional --check and --ai, no automatic deletion of existing environments. CI matrix expanded to both Python versions.

Validation hotfix v0.1.56: normalize the temporary root in the bootstrap regression test to handle Windows 8.3 path aliases; verify equivalent paths resolve to the same environment. No launcher or dependency changes.

Startup and settings v0.1.57: move language and Git controls to Settings; automatic Steam profile discovery, safe selection on ambiguity, saved-root reuse and read-only initial catalog population in a worker. Existing catalogs are reused; live game extraction remains unverified.

Browsing v0.1.58: dark workspace, selected-card preview, direct composition entry, visible local catalog scan progress and automatic identity-resolution entry on Apply. Live game scan and apply remain unverified; automatic subject cutout/apply workflow is not yet integrated.

Distribution v0.1.59: visible check button, determinate catalog inventory progress and cancellation, frozen Windows package and hash-checked release updates. Live game scan, packaged execution and update path require validation; no signed distribution yet.

Catalog v0.1.60: direct CRC32 path lookup using local card names and known illustration paths, with lazy container/texture verification, explicit unmapped/ambiguous counts and exhaustive fallback. Real game performance and coverage remain unverified.

Stability v0.1.61: shared scan progress, explicit retry, verified-candidate promotion, isolated real-executable updater acceptance before release. Live-game and public-network update validation still pending.
