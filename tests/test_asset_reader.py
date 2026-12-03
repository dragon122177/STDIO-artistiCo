import tempfile,unittest
from pathlib import Path
from types import SimpleNamespace as N
from core.resources.asset_reader import locate,inspect,decode
from core.imaging.compositor import Image,available
class AssetReaderTests(unittest.TestCase):
    def test_priority(self):
        with tempfile.TemporaryDirectory() as d:
            a,b=Path(d)/"local",Path(d)/"base"
            for root in (a,b):
                (root/"ab").mkdir(parents=True)
                (root/"ab"/"abcdef12").write_bytes(b"UnityFS\0fixture")
            self.assertEqual(locate("abcdef12",[a,b]),(a/"ab"/"abcdef12").resolve())
            (a/"ab"/"abcdef12").unlink()
            self.assertEqual(locate("abcdef12",[a,b]),(b/"ab"/"abcdef12").resolve())
            with self.assertRaises(ValueError):locate("../bad",[a])
    @unittest.skipUnless(available(),"Pillow required")
    def test_explicit_selection(self):
        image=Image.new("RGBA",(4,5),"red")
        obj=N(type=N(name="Texture2D"),path_id=123,read=lambda:N(m_Name="sample",m_Width=4,m_Height=5,image=image))
        loader=lambda _:N(objects=[N(type=N(name="TextAsset")),obj])
        record=inspect("unused",loader)[0]
        self.assertEqual(record["index"],1)
        self.assertEqual(decode("unused",record,loader).size,(4,5))
        with self.assertRaises(ValueError):decode("unused",{**record,"path_id":"other"},loader)
