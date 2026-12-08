# Stability pass 0.5.31.18

- Retry interrupted downloads before installer handoff by moving the previous staging folder into an interrupted-* directory. Never automatically discard unknown files, ready/previous markers or pending journals. Interrupted installation rollback still requires explicit recovery with Studio closed. Four-part version validation now checks the revision too.
- Gate synchronization no longer removes or writes entries to the live game resource; unresolved art IDs are reported. Existing user database synchronization remains. Explicit apply/restore operations retain their separate behavior.
- Coalesce Deck Case geometry and lighting slider events at 55 ms, stop the timer and release preview references on close. This limits preview rebuilding, not a mesh-cache rewrite; no geometry, artwork or export changes.
- Log unexpected runtime exceptions locally without swallowing them; remove three compiler warning sources. Existing bounded thumbnail cache and per-project image budget remain in place.
- Tests cover retry without destroying partial data and rejection of unknown content or pending transactions.

ImageSharp 3.1.12 remains a known security risk. The official 3.2.1 upgrade requires a valid Six Labors build license; this repository does not establish that such a key is configured. Do not bypass licensing, suppress vulnerability warnings or distribute this as a fully secured build. Use trusted local PNG/JPEG/BMP/WebP only; SafeImage's restricted decoders and metadata policy are mitigations, not a complete fix. Request an eligible license at https://licensing.sixlabors.com/ and configure CI before upgrading both direct references. Long-session memory and real-game integration still require Windows testing.
