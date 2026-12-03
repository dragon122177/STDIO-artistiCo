import unittest,tempfile,sqlite3,io
from contextlib import closing
from pathlib import Path
from PIL import Image
from core.catalog.library import Library
from core.catalog.library_tracking import Favorites
from core.catalog.legacy_migration import import_history,reopen
def blob(mode,size,color):
    stream=io.BytesIO();Image.new(mode,size,color).save(stream,format="PNG");return stream.getvalue()
class MigrationTests(unittest.TestCase):
    def test_history_and_layers(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d);source=p/"user.db"
            with closing(sqlite3.connect(source)) as db, db:
                db.execute("CREATE TABLE card_state(id INTEGER PRIMARY KEY,favorite INTEGER,has_backup INTEGER,is_overframe INTEGER,art_id INTEGER,overframe_base_id INTEGER,overframe_bundle TEXT)")
                db.execute("CREATE TABLE of_edit_layer(card_id INTEGER PRIMARY KEY,version INTEGER,frame_style TEXT,subject_scale REAL,subject_offset_x INTEGER,subject_offset_y INTEGER,background_scale REAL,background_offset_x INTEGER,background_offset_y INTEGER,subject_png BLOB,subject_mask_png BLOB,background_png BLOB)")
                db.execute("INSERT INTO card_state VALUES(1,1,1,1,11,12,'ab123456')")
                db.execute("INSERT INTO card_state VALUES(2,0,1,1,21,22,'ffffffff')")
                db.execute("INSERT INTO of_edit_layer VALUES(1,1,'Effect',1,0,57,1,0,0,?,?,?)",(blob("RGBA",(20,30),"red"),blob("L",(20,30),128),blob("RGBA",(20,30),"blue")))
            before=source.read_bytes()
            lib=Library(p/"lib")
            lib.state["cards"]=[{"cardId":i,"name":str(i),"bundle":r,"artId":None,"overframeBaseId":None} for i,r in ((1,"ab123456"),(2,"cd123456"))]
            favorites=Favorites(lib.root/"favorites.json")
            backup=p/"old"/"bundles"/"cards"/"ab123456";backup.parent.mkdir(parents=True);backup.write_bytes(b"UnityFS\0old")
            report=import_history(lib,source,favorites,p/"old")
            self.assertEqual((report["matched"],report["editable"],report["conflicts"],report["backup_candidates"]),(1,1,1,1))
            row=lib.rows("cards")[0]
            self.assertTrue(favorites.contains(row))
            card,stage=reopen(lib,row)
            self.assertEqual(card["artId"],11)
            self.assertEqual(stage["mask"].getpixel((0,0)),128)
            self.assertEqual(stage["subject_pos"].y,57)
            self.assertEqual(source.read_bytes(),before)
            self.assertFalse((lib.root/"transactions").exists())
