import tempfile,unittest
from pathlib import Path
from core.resources.game_discovery import game_paths,profile_candidates,is_game_install,saved_resource_roots
from core.resources.resource_availability import scan_refs,row_status
from core.catalog.library import Library
from unittest.mock import patch

class DiscoveryTests(unittest.TestCase):
    def test_secondary_library_and_profile(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);steam=root/"steam";secondary=root/"library with spaces"
            (steam/"steamapps").mkdir(parents=True)
            (steam/"steamapps/libraryfolders.vdf").write_text('"libraryfolders"\n{\n"1"\n{\n"path" "'+str(secondary).replace("\\","\\\\")+'"\n}\n}',encoding="utf-8")
            game=secondary/"steamapps/common/Yu-Gi-Oh! Master Duel"
            (game/"masterduel_Data").mkdir(parents=True)
            (game/"masterduel_Data/data.unity3d").write_bytes(b"fixture")
            for player in ("00000000","ab123456","cd123456"):
                (game/"LocalData"/player/"0000"/"ab").mkdir(parents=True)
            profiles=profile_candidates(game_paths([steam]))
            self.assertEqual(len(profiles),2)
            self.assertEqual({p["primary"].parent.name for p in profiles},{"ab123456","cd123456"})
    def test_saved_roots_and_alternative_install_marker(self):
        with tempfile.TemporaryDirectory() as d:
            game=Path(d).resolve()/"game"
            (game/"masterduel_Data").mkdir(parents=True)
            (game/"masterduel.exe").touch()
            primary=game/"LocalData"/"ab123456"/"0000"
            (primary/"ab").mkdir(parents=True)
            fallback=game/"masterduel_Data"/"StreamingAssets"/"AssetBundle"
            fallback.mkdir(parents=True)
            self.assertTrue(is_game_install(game))
            self.assertEqual(profile_candidates([game])[0]["primary"],primary)
            self.assertIsNone(profile_candidates([game])[0]["fallback"])
            self.assertEqual(saved_resource_roots([primary,fallback]),[primary])
            self.assertEqual(saved_resource_roots([fallback,primary]),[])
            (fallback/"ab").mkdir()
            self.assertEqual(saved_resource_roots([primary,fallback]),[primary,fallback])
    def test_availability(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);a=root/"local";b=root/"fallback"
            for parent,ref in ((a,"ab123456"),(b,"cd123456")):
                p=parent/ref[:2]/ref;p.parent.mkdir(parents=True);p.write_bytes(b"UnityFS\0test")
            rows=[{"bundle":"ab123456","package":None},{"bundle":"cd123456","package":None},{"bundle":"ef123456","package":None}]
            index=scan_refs(rows,[a,b])
            self.assertEqual([row_status(r,index) for r in rows],["resource_local","resource_fallback","resource_missing"])
    def test_refresh_retains_matching_ids(self):
        with tempfile.TemporaryDirectory() as d:
            base=Path(d);source=base/"database.db";source.touch()
            lib=Library(base/"lib")
            record={"cardId":1,"bundle":"ab123456","name":"A","artId":11,"overframeBaseId":12}
            with patch("core.catalog.library.inspect_catalog",return_value={"cards":[record],"resources":[]}):lib.import_database(source)
            incoming={"cardId":1,"bundle":"ab123456","name":"Updated","artId":None,"overframeBaseId":None}
            with patch("core.catalog.library.inspect_catalog",return_value={"cards":[incoming],"resources":[]}):lib.refresh_database()
            self.assertEqual(lib.state["database_catalog"]["cards"][0]["artId"],11)
            self.assertEqual(lib.state["database_catalog"]["cards"][0]["name"],"Updated")
            with patch("core.catalog.library.inspect_catalog",return_value={"cards":[{**incoming,"bundle":"cd123456","artId":None,"overframeBaseId":None}],"resources":[]}):lib.refresh_database()
            self.assertIsNone(lib.state["database_catalog"]["cards"][0]["artId"])
