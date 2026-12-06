# Deck Case Studio 3D — validation candidate

Open Accessories → Deck Case Studio 3D. No Blender, external renderer, AI model, game scan or new package is needed. Select an existing complete card case first if you want a seven-file native set.

1. Pick a surface and load an image, choose its background color, Fit/Cover/Stretch, zoom and offsets. Add optional editable white text and position it vertically. Each of the eleven surfaces is independent. Artwork is mapped in a fixed, non-repeating UV space across each face and its chamfers. Interior artwork appears once on the inside lid panel; the collar, rims, interior walls and floor use the Interior base color. The surface artwork preview is the actual composition.
2. Adjust width, height, depth, lid height and the camera yaw/elevation. The three views use the same geometry and materials: Normal and Open show the left side, Reverse shows the right, and Open rotates the lid around its rear hinge. Each view fits the projected geometry with a shared framing multiplier. Rendering uses native WPF geometry and white ambient light without specular highlights.
3. Save project to a new folder containing local source PNGs and JSON settings. Open that folder to edit again. The renderer never overwrites source images.
4. Export three square transparent PNGs (512–4096 px) or separate composed surface PNGs. When a complete native case is selected, export seven catalog-named PNGs and cardcase_info.json. The existing Replace full set workflow can validate these files; the Studio itself never installs anything or writes game bundles.

## Validation limits

The shell now has chamfered corners and cap edges, a sloped side seam, a hollow hinged lid, and a raised inner collar with a lowered front opening. These are visual approximations of the reference case, not an extracted native mesh. Cameras and sprite alignment are adjustable approximations, not measured game geometry. Native Small and Medium use the same orientation-specific framing even when both are 256 px; compare each to original exported reference textures and use the existing per-slot crop tools before installing. There are no automatic in-game compatibility claims.

The first candidate supports one imported image plus an editable base color and text overlay per surface, not arbitrary multi-layer composition, free orbit, custom fonts, multiple images, undo/redo or drag-on-canvas editing yet. Face placement controls remain editable in the project. A native WPF render smoke check exercises Normal, Reverse and Open at 256 px, checks nonempty alpha and verifies the resulting frames differ. Full visual fidelity, camera calibration, Windows display and memory/latency measurements require actual testing. Image inputs are bounded to 16 MP each and 48 MP combined; use trusted local images only under the existing SafeImage policy.

No automatic artwork backups, game writes or periodic jobs are introduced. Exports are staged in a new folder and published only when complete.
