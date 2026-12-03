# Architecture — v0.1.42

VH Studio Art uses a Python/Tkinter workflow with separate Core, UI and tests. This document describes its structure and does not certify game compatibility.

| Group | Responsibility |
|---|---|
| Game | Detection, connection, availability, validation |
| Catalog | Database, extraction, type refresh, legacy metadata |
| Registration | Sync, audit, enable/disable, individual restore |
| Maintenance | History scan, rollback, patch recovery |
| Contextual actions | Import/export, preview, edit, category-specific tools |

Repository layout: studio.py remains the entry point; workspace.py is the controller; ui/workspace_layout.py constructs the workspace. tests/ contains all unit tests and GUI smoke tests. docs/ retains history and architecture. Existing core modules, frames, locales, launch scripts, private settings and archive formats remain in their original locations. Further modularization of core services and controller methods should be incremental, after testing; do not move user files or change formats during refactors.

Testing baseline: v0.1.35 CI passed Windows and Linux; v0.1.36 adds no game modification engine changes. Test both locales and narrow window layouts. Actual game asset tests must be performed using GAME_VALIDATION.md. Existing graphical checks are not a visual inspection of every menu or real game test.

## Workspace action groups

`Workspace` owns all mutable application state. Six focused modules in `ui/` provide its methods: `catalog_actions`, `resource_actions`, `overframe_actions`, `package_actions`, `library_view`, and `workspace_jobs`. `workspace_layout` constructs widgets and binds the same public methods. Only the job group owns dispatch/lifecycle methods; no second worker, library, selection or registry state is introduced. Core engine modules and persistent formats remain in place. `version.py` centralizes the window/header and validation-report version. CI discovers tests recursively; the existing two-language smoke test still exercises the composed controller. Real game validation remains pending. This refactor moves existing method bodies without changing their implementation.

## Core packages (v0.1.38)

35 existing modules now live in five packages:

- `core/catalog/`: library, catalog parsing, type classification, legacy migration, favorites/history index and animation catalog.
- `core/resources/`: bundle inspection/writing, game discovery, validation, availability, thumbnails.
- `core/imaging/`: composition, placement, frames, Link markers, mask and render cache.
- `core/overframes/`: registration, direct apply, audit, control, identity resolution and collection.
- `core/transactions/`: protected resource transactions, ZIP metadata, collection export, selective restore and patch recovery.

Imports use explicit package paths, including mock targets. No sys.path manipulation or compatibility aliases. `studio.py`, `catalog.py` (the original diagnostic entry module), `updater.py`, launch scripts, frames and locales remain in place for existing updater compatibility. Runtime data, archive schemas and algorithms are unchanged. The previous architecture sections describe historical changes, not current paths. UI modules still at the root will be addressed separately. Tests check canonical module paths and reject old flat Core imports. CI and actual game validation remain distinct.

## Editor layout (v0.1.39)

Our Affinity-first layout retains the separate subject/background/finish tabs and existing placement engine. The main toolbar exposes Apply and project/export menus; the quick row exposes Select Custom BG, Select Pick Up and Choose frame, with alignment/clear/identity under Advanced. Frame defaults and Link arrows are in Finish; optional masks and material controls are grouped. `ui/editor_layout.py` constructs the widgets; `editor.py` owns the state and actions. No change to image algorithms, archive schemas or live writes. GUI smoke invokes the actual quick-pick buttons and checks tab selection and project/package round-trip. Actual display ergonomics and game rendering remain unverified.

## Link precision (v0.1.40)

`core/imaging/link_geometry.py` fits triangles from the standard bundled Link template using calibrated crop regions and dark connected components. The renderer uses signed distances and Pillow alpha composition, a bounded per-direction tile cache, and the existing topmost composition path. The gradient frame uses the same canonical template. Mask values and project format are unchanged. No silent fixed-triangle fallback when the template is missing or invalid. Live-game compatibility and pixel parity remain unverified.

## Marker cache isolation (v0.1.41)

The final marker overlay is independent of frame tint, opacity, lore and subject position. Cache identity depends on the direction mask and canonical template file stamp. Turning off Link markers or changing to a non-Link frame drops the marker entry. Existing image and project formats are unchanged. The README focuses on the current application workflow. Tests check pixel parity and marker cache invalidation.

## Library navigation (v0.1.42)

`core/catalog/library_order.py` provides deterministic name and ID sorting of the full filtered result set before pagination. `ui/library_view.py` owns a shared sort/reset action used by gallery and list. Reset changes view state only; no catalog or game file is written.
