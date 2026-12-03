"""Core module relocation and import regression checks."""
import ast,importlib,unittest
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
GROUPS={
    "catalog": [
        "animation_catalog",
        "card_types",
        "game_catalog",
        "legacy_migration",
        "library",
        "library_tracking",
        "sqlite_catalog"
    ],
    "resources": [
        "asset_reader",
        "bundle_writer",
        "game_discovery",
        "game_validation",
        "resource_availability",
        "thumbnails"
    ],
    "imaging": [
        "accessory_art",
        "art_stage",
        "compositor",
        "frame_preferences",
        "frames_library",
        "link_markers",
        "render_cache",
        "subject_mask"
    ],
    "overframes": [
        "direct_overframe",
        "gate_audit",
        "gate_control",
        "overframe_apply",
        "overframe_collection",
        "prepared_identity",
        "registration",
        "registry_sync"
    ],
    "transactions": [
        "animation_package",
        "collection_export",
        "individual_restore",
        "patch_recovery",
        "resource_transaction",
        "restore_selection"
    ]
}
FLAT={name for names in GROUPS.values() for name in names}

class CoreLayoutTests(unittest.TestCase):
    def test_canonical_imports(self):
        for group,names in GROUPS.items():
            for name in names:
                with self.subTest(module=name):
                    module=importlib.import_module(f"core.{group}.{name}")
                    self.assertEqual(Path(module.__file__).resolve(),ROOT/"core"/group/(name+".py"))
                    self.assertFalse((ROOT/(name+".py")).exists())

    def test_no_flat_core_imports(self):
        paths=list(ROOT.glob("*.py"))
        for folder in ("core","ui","tests"):
            paths.extend((ROOT/folder).rglob("*.py"))
        for path in paths:
            tree=ast.parse(path.read_text(encoding="utf-8"),filename=str(path))
            for node in ast.walk(tree):
                if isinstance(node,ast.Import):
                    for alias in node.names:
                        self.assertNotIn(alias.name.split(".")[0],FLAT,str(path))
                elif isinstance(node,ast.ImportFrom) and node.level==0:
                    self.assertNotIn((node.module or "").split(".")[0],FLAT,str(path))
