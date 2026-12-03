import tempfile, unittest, zipfile, json, io
from pathlib import Path
from core.catalog.library import *
from core.imaging.compositor import available,Image

@unittest.skipUnless(available(),"Pillow required")
class LibraryTests(unittest.TestCase):
    def test_import_export_and_layers(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);source=root/"a.overframes"
            c={"cardId":123,"name":"Example","bundle":"ab123456","artId":123,"overframeBaseId":123}
            im=Image.new("RGBA",(704,1024),(1,2,3,255))
            write_overframe(source,c,im)
            manifest=read_overframes(source)
            card=manifest["cards"][0]
            card["hasEditLayer"]=True;card["editLayer"]={"version":1,"subjectPng":"cards/123/subject.png"}
            raw=io.BytesIO();im.save(raw,format="PNG")
            with zipfile.ZipFile(source,"w") as z:
                z.writestr("manifest.json",json.dumps(manifest))
                z.writestr(card["appliedPng"],raw.getvalue())
                z.writestr(card["editLayer"]["subjectPng"],raw.getvalue())
            lib=Library(root/"library")
            self.assertEqual(lib.import_package(source,"overframes"),1)
            self.assertEqual(lib.import_package(source,"overframes"),0)
            row=Library(lib.root).rows("cards")[0]
            self.assertEqual(row["name"],"Example")
            out=root/"one.overframes"
            selected_overframe(lib.package_path(row["package"]),123,out)
            self.assertTrue(read_overframes(out)["cards"][0]["hasEditLayer"])
            self.assertEqual(load_applied(out,123).getpixel((0,0)),(1,2,3,255))
            with self.assertRaises(FileExistsError):selected_overframe(source,123,out)
    def test_catalog_and_zip(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);lib=Library(root/"library")
            p=root/"cards.csv";p.write_text("cardId,name,bundle,artId,overframeBaseId\n12,Test,ab123456,12,12\n",encoding="utf-8")
            self.assertEqual(lib.import_catalog(p),1)
            self.assertEqual(lib.rows("cards")[0]["id"],"12")
            z=root/"sleeves.zip"
            with zipfile.ZipFile(z,"w") as f:f.writestr("wrapper/ab/ab123456",b"UnityFS\0test")
            self.assertEqual(lib.import_package(z,"sleeves"),1)
            self.assertEqual(lib.rows("sleeves")[0]["bundle"],"1")
            bad=root/"bad.zip"
            with zipfile.ZipFile(bad,"w") as f:f.writestr("../ab/ab123456",b"UnityFS\0")
            with self.assertRaises(ValueError):lib.import_package(bad,"accessories")
            self.assertEqual(lib.rows("accessories"),[])
