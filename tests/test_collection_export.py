import hashlib,tempfile,unittest,zipfile
from pathlib import Path
from core.transactions.collection_export import export_selected,plan,clean_name

class ExportTests(unittest.TestCase):
    def test_folder_zip_and_source(self):
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp);primary=root/"game"/"LocalData"/"profile"/"0000"
            a=primary/"ab"/"abcdef12";b=primary/"ac"/"ac000001"
            for p in (a,b):
                p.parent.mkdir(parents=True);p.write_bytes(b"UnityFS\0"+p.name.encode())
            rows=[{"name":"A","id":"1","bundle":a.name,"card":None,"package":None},
                  {"name":"B","id":"2","bundle":a.name+", "+b.name,"card":None,"package":None}]
            before={p:p.read_bytes() for p in (a,b)}
            z=root/"test.zip"
            self.assertEqual(export_selected(rows,primary,z,"Test"),2)
            with zipfile.ZipFile(z) as archive:
                self.assertEqual(archive.read("0000/ab/abcdef12"),before[a])
                self.assertEqual(archive.read("0000/ac/ac000001"),before[b])
                self.assertIn("abcdef12 A / B",archive.read("exported_cards.txt").decode())
                self.assertEqual(len(archive.namelist()),3)
            folder=root/"folder"
            self.assertEqual(export_selected(rows,primary,folder,"Test",False),2)
            self.assertEqual((folder/"0000/ab/abcdef12").read_bytes(),before[a])
            with self.assertRaises(FileExistsError):export_selected(rows,primary,z,"Test")
            with self.assertRaises(ValueError):export_selected(rows,primary,primary/"bad.zip","Test")
            with self.assertRaises(ValueError):export_selected(rows,primary,root/"game"/"bad.zip","Test")
            missing=root/"missing.zip";b.unlink()
            with self.assertRaises(FileNotFoundError):export_selected(rows,primary,missing,"Test")
            self.assertFalse(missing.exists())
            self.assertEqual(a.read_bytes(),before[a])
    def test_known_overframes_and_names(self):
        with self.assertRaises(ValueError):plan([{"bundle":"ab123456","card":{"artId":42}}])
        for name in ("../bad","CON","a/b","bad.",""):
            with self.assertRaises(ValueError):clean_name(name)
