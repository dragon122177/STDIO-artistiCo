import tempfile, unittest, zipfile
from pathlib import Path
from unittest.mock import patch
from core.resources.bundle_writer import snapshot,digest,export_copy,build_copy
from core.imaging.compositor import Image,available

@unittest.skipUnless(available(),"Pillow required")
class BundleWriterTests(unittest.TestCase):
    def test_export_and_protection(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);source=root/"ab123456";source.write_bytes(b"UnityFS\0base")
            png=root/"art.png";Image.new("RGBA",(4,4),"red").save(png)
            out=root/"export.zip";selection={"width":4,"height":4}
            sha=digest(snapshot(source))
            with patch("core.resources.bundle_writer.build_copy",return_value=b"UnityFS\0modified"):
                export_copy(source,selection,png,out,sha)
                with zipfile.ZipFile(out) as z:self.assertEqual(z.read("ab/ab123456"),b"UnityFS\0modified")
                with self.assertRaises(FileExistsError):export_copy(source,selection,png,out,sha)
                with self.assertRaises(ValueError):export_copy(source,selection,png,root/"blocked.zip",sha,[root])
                with self.assertRaises(ValueError):export_copy(source,selection,png,root/"wrong.zip","bad")
                with self.assertRaises(ValueError):export_copy(source,{"width":8,"height":8},png,root/"wrongsize.zip",sha)
            self.assertEqual(source.read_bytes(),b"UnityFS\0base")
