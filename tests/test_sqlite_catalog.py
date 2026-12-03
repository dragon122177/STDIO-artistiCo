import sqlite3,tempfile,unittest
from contextlib import closing
from pathlib import Path
from core.catalog.sqlite_catalog import inspect_catalog
from core.catalog.library import Library
class DatabaseCatalogTests(unittest.TestCase):
    def test_readonly_import(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);p=root/"catalog.db"
            with closing(sqlite3.connect(p)) as db, db:
                db.executescript("""CREATE TABLE card(id INTEGER,name TEXT,bundle TEXT,art_id INTEGER,overframe_base_id INTEGER,card_type TEXT);
                INSERT INTO card VALUES(123,'Test card','ab123456',NULL,NULL,'Effect');
                CREATE TABLE sleeve(id INTEGER,bundle TEXT);
                INSERT INTO sleeve VALUES(7,'ab123457');
                CREATE TABLE app_config(secret TEXT);
                INSERT INTO app_config VALUES('private-placeholder');""")
            old=p.read_bytes()
            lib=Library(root/"local")
            self.assertEqual(lib.import_database(p),2)
            self.assertIsNone(lib.rows("cards")[0]["card"]["artId"])
            self.assertEqual(lib.rows("cards")[0]["detail"],"identity_pending")
            self.assertEqual(lib.rows("sleeves")[0]["kind"],"sleeve")
            self.assertNotIn("private-placeholder",lib.index.read_text())
            self.assertEqual(p.read_bytes(),old)
            self.assertEqual(Library(lib.root).rows("cards")[0]["name"],"Test card")
    def test_reject_personal_database(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/"user.db"
            with closing(sqlite3.connect(p)) as db, db:db.execute("CREATE TABLE card_state(id INTEGER)")
            with self.assertRaises(ValueError):inspect_catalog(p)

    def test_registration_recovery(self):
        from core.catalog.sqlite_catalog import import_registration_ids
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/"state.db"
            with closing(sqlite3.connect(p)) as db, db:
                db.executescript("""CREATE TABLE card_state(id INTEGER,art_id INTEGER,overframe_base_id INTEGER,overframe_bundle TEXT);
                INSERT INTO card_state VALUES(1,10,20,'ab123456');
                INSERT INTO card_state VALUES(2,11,21,'ab000000');""")
            old=p.read_bytes()
            cards=[{"cardId":i,"bundle":"ab123456","artId":None,"overframeBaseId":None} for i in (1,2)]
            self.assertEqual(import_registration_ids(p,cards),{1:(10,20)})
            self.assertEqual(p.read_bytes(),old)
