# Real-install validation — VH Studio Art v0.1.54

## Stage 1: read-only diagnostics
1. Update to v0.1.54 or later after CI passes. Close Master Duel and other mod tools.
2. Connect the correct primary 0000 profile using Detect game or Connect resources. Import your local resource catalog if necessary.
3. In Cards select one to three live catalog entries (not saved package rows), preferably an ordinary card with an available texture. Click Validate game. Blank gate ID uses known IDs; if detection fails, use the current verified ID.
4. Save the JSON outside the game, application and private library directories. No test bundle is written. Without a selection the texture probes are skipped.
5. Inspect dependencies, frames, history, free space (informational only), gate read and in-memory edit/reverse, CARD decoding, native and 704×1024 texture reconstruction, and source hash recheck. A failed or skipped check is not a pass. Share the report only if desired; it excludes paths, names and images, but retains card/bundle IDs and versions. The game build and runtime behavior are not certified.

## Stage 2: one controlled real mod (manual)
- Do not proceed if relevant stage-1 probes fail, history is unresolved or backups are unavailable. Keep independent backups and understand that changing game assets may be unsupported by the game.
- Choose one ordinary card with verified identity and no shared registration conflict. Prepare Custom BG/Pick Up in Affinity, save a .vhproject and .overframes outside the install.
- With the game closed, prepare and explicitly confirm application. Inspect the recorded transaction and verify the registry status.
- Launch the game manually and check the card in the intended display context. Report visual errors, crashes, incorrect art or missing arrows. The diagnostic does not start or interact with the game.
- Close the game, restore the transaction or use individual restore when eligible, then verify the previous resource bytes and registry state. Do not bulk-install until this single-card cycle works.

This is a test protocol, not a claim that real-game tests have been performed. A reconstructed UnityFS bundle that reopens in UnityPy may still be incompatible with Master Duel.
