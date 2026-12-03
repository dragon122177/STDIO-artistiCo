import tempfile,unittest
from pathlib import Path
from PIL import Image
from core.catalog.library import Library,read_overframes,load_applied
from core.overframes.direct_overframe import retain_and_prepare,prepare_saved
class DirectTests(unittest.TestCase):
    def test_retain_and_reapply(self):
        with tempfile.TemporaryDirectory() as d:
            lib=Library(Path(d)/"library")
            card={"cardId":1,"artId":11,"overframeBaseId":12,"bundle":"ab123456","name":"A"}
            image=Image.new("RGBA",(704,1024),"red")
            def prepare(path,root,gate):
                self.assertEqual(read_overframes(path)["cards"][0]["cardId"],1)
                self.assertEqual(load_applied(path,1).tobytes(),image.tobytes())
                self.assertEqual(gate,"22817d01")
                return {"ready":True}
            self.assertEqual(retain_and_prepare(lib,card,image,Path(d),"22817d01",prepare),{"ready":True})
            row=lib.rows("overframes")[0]
            self.assertTrue(lib.package_path(row["package"]).exists())
            self.assertEqual(prepare_saved(lib,row,Path(d),"22817d01",prepare),{"ready":True})
            lib.package_path(row["package"]).write_bytes(b"damaged")
            with self.assertRaises(ValueError):prepare_saved(lib,row,Path(d),prepare_fn=prepare)
    def test_failed_prepare_keeps_art(self):
        with tempfile.TemporaryDirectory() as d:
            lib=Library(Path(d)/"library")
            card={"cardId":1,"artId":11,"overframeBaseId":12,"bundle":"ab123456","name":"A"}
            def fail(*args):raise ValueError("Gate conflict")
            with self.assertRaises(ValueError):retain_and_prepare(lib,card,Image.new("RGBA",(704,1024),"blue"),Path(d),prepare_fn=fail)
            self.assertEqual(len(lib.rows("overframes")),1)
            self.assertFalse((lib.root/"transactions").exists())
