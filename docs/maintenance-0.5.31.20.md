# Maintenance 0.5.31.20

Tools / Performance has independent incremental index repair for cards, accessories and wallpapers. Missing, changed and invalid entries are retried; valid empty classifications are retained. Completely missing or unparsable indexes still require a family scan. No live game resource is edited by the repair buttons.

Temporary cleanup runs at normal startup or on request. Only exact known disposable preview PNG names older than seven days in the top-level portable temp directory are eligible. No recursive deletion, backups, rollback bundles, unknown files, model files, project recovery or update staging are included.

Deck Case Studio saves dirty sessions every two minutes and before close/open, using atomic directory promotion and keeping up to two completed snapshots per session. Manual save removes only known snapshots in the current session; other recovery sessions remain. Use Recover project to select a snapshot under projects/deck-cases/recovery. Failed autosave retains previous snapshots. This does not yet cover other editors. PNG encoding runs on the editor thread and can pause large projects.

Pin SQLitePCLRaw.lib.e_sqlite3 3.53.3 while retaining Microsoft.Data.Sqlite 8.0.11. Package health and tests require the loaded SQLite version >=3.50.2 (CVE-2025-6965). No database format migration or external install is required. ImageSharp and test-only dependency warnings remain outside this pass. No runtime native library is manually copied outside the program. Windows CI must validate the actual package.
