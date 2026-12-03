# Repository migration

The updater trusts a user-selected GitHub repository and fast-forward history. A repository move or new initial commit requires an explicit transition; it is not an ordinary update.

## Before moving

- Back up the current checkout, local artwork, projects, catalogs, settings and verified game-resource backups separately. Do not publish personal data, credentials, game installation folders or private backups.
- Review the source snapshot and rights to redistribute its code, frame images and dependencies. Retain applicable notices and keep any permissions or agreements in private records.
- Inspect the new repository's visibility, branch protection, default branch, workflows, tags and releases. A new repository does not erase copies or caches of an old one.

## Prepare the destination

- Set the default `REPOSITORY` in the destination source snapshot for new users. Existing users can choose Configure update source in the header and confirm the trusted GitHub owner/repository; automatic updates are disabled on every change. Only GitHub repository URLs are accepted.
- Review all repository-specific URLs and rerun `python -m unittest discover -v` and `python -m tests.smoke_gui` with a display. Verify the Windows launch scripts and dependencies.
- Publish only the reviewed source tree. Verify the new main commit and its CI before using it as the update origin.

## Switch installations

- For a new history, clone the destination into a separate empty directory, install dependencies, start Studio and verify the local data and game profile explicitly. Do not force-reset an existing clone to unrelated history.
- Retain the old checkout until projects, library records and backups have been validated. Never overwrite existing game assets during the migration check.
- Automatic update remains fast-forward only. A failed ancestry check stops without merging the candidate.

The official destination is https://github.com/dragon122177/STDIO-artistiCo. A new history still requires a fresh clone; source configuration does not bypass ancestry checks. Actual in-game rendering remains unverified.

## Fresh-install acceptance checklist

1. Fresh clone, Python 3.12 with Tk and Git. Run Instalar-Editor.bat; do not copy a venv from another folder.
2. Run Diagnosticar-Instalacion.bat or `python preflight.py --json`. READY verifies pinned packages, startup imports, 34 frames and translation keys, not actual model or game compatibility.
3. Run Start-VH-Studio-Art.bat and confirm the version. Explicitly select the new trusted update source if an old local setting persists. Check existing library and backup locations.
4. Open/export/reopen a synthetic Custom Overframe project, then follow GAME_VALIDATION.md before touching live resources. Keep the prior checkout until the new install passes.
