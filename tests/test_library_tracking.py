import tempfile,unittest,zipfile
from pathlib import Path
from core.catalog.library_tracking import Favorites,modification_index,modification_status,card_type
from core.transactions.resource_transaction import apply_zip,restore,sha

class TrackingTests(unittest.TestCase):
    def test_favorites_survive_rename(self):
        with tempfile.TemporaryDirectory() as d:
            path=Path(d)/"favorites.json"
            row={"card":{"cardId":12,"bundle":"ab123456"},"name":"Old"}
            favorites=Favorites(path)
            favorites.update([row],True)
            self.assertTrue(Favorites(path).contains({**row,"name":"New"}))
            self.assertFalse(favorites.contains({"card":{"cardId":12,"bundle":"cd123456"}}))
            favorites.update([row],False)
            self.assertFalse(Favorites(path).contains(row))
    def test_modifications(self):
        with tempfile.TemporaryDirectory() as d:
            base=Path(d);root=base/"game"/"LocalData"/"p"/"0000";store=base/"backups"
            p=root/"ab"/"ab123456";p.parent.mkdir(parents=True);p.write_bytes(b"UnityFS\0old")
            z=base/"a.zip"
            with zipfile.ZipFile(z,"w") as a:a.writestr("ab/ab123456",b"UnityFS\0new")
            tx,_=apply_zip(z,root,store,sha(z))
            index,errors=modification_index(root,store)
            self.assertEqual(errors,0)
            row={"bundle":"ab123456","package":None}
            self.assertEqual(modification_status(row,index),"mod_verified")
            self.assertEqual(modification_status({"bundle":"ab123456, cd123456"},index),"mod_partial")
            self.assertEqual(modification_status({**row,"package":{"sha256":"x"}},index),"mod_imported")
            p.write_bytes(b"UnityFS\0other")
            self.assertEqual(modification_status(row,modification_index(root,store)[0]),"mod_conflict")
            p.write_bytes(b"UnityFS\0new")
            restore(root,store,tx)
            self.assertEqual(modification_status(row,modification_index(root,store)[0]),"mod_unknown")
    def test_type_matching(self):
        row={"card":{"cardId":12,"bundle":"ab123456"}}
        self.assertEqual(card_type(row,{(12,"ab123456"):"Fusion"}),"Fusion")
        self.assertEqual(card_type(row,{(12,"cd123456"):"Fusion"}),"")
