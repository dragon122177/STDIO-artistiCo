import tempfile,unittest,struct,zlib
from pathlib import Path
from types import SimpleNamespace as N
from PIL import Image
from core.catalog.game_catalog import discover_payloads,read_payloads,transform,decode_payloads
from core.imaging.pendulum_art import eligible,to_canonical,to_native

class CardDiscoveryTests(unittest.TestCase):
    def test_unknown_bundles_and_conflict(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d)
            payloads={"CARD_Indx":b"".join(struct.pack("<II",x,0) for x in (0,0,6,11)),
                      "CARD_Name":b"Alpha\0Beta\0",
                      "CARD_Prop":b"\0"*8+struct.pack("<HBBI",101,0,0,0)+struct.pack("<HBBI",102,0,0,0)}
            records={}
            def add(ref,name,value):
                path=root/ref[:2]/ref;path.parent.mkdir(exist_ok=True)
                path.write_bytes(b"UnityFS\0"+b"x"*100)
                records[ref]=N(objects=[N(type=N(name="TextAsset"),read=lambda:N(m_Name=name,m_Script=transform(zlib.compress(value),0x73)))])
            for i,(name,value) in enumerate(payloads.items()):add(f"ab12345{i}",name,value)
            loader=lambda path:records[path.name]
            found,refs=discover_payloads([root],loader)
            self.assertEqual(decode_payloads(found),{101:"Alpha",102:"Beta"})
            self.assertEqual(len(refs),3)
            self.assertEqual(read_payloads([root],loader=loader),found)
            with self.assertRaises(FileNotFoundError):read_payloads([root],{"indx":"aa123456"},loader)
            add("ab123459","CARD_Name",b"Other\0Name\0")
            with self.assertRaises(ValueError):discover_payloads([root],loader)

class PendulumTests(unittest.TestCase):
    def test_explicit_type_and_native_size(self):
        card={"cardType":"Effect Pendulum"};selection={"width":512,"height":1024}
        self.assertTrue(eligible(card,selection))
        self.assertFalse(eligible({"cardType":"Effect"},selection))
        self.assertFalse(eligible(card,{"width":704,"height":1024}))
        image=Image.new("RGBA",(512,1024),(20,40,60,128))
        canonical=to_canonical(image);native=to_native(canonical)
        self.assertEqual(canonical.size,(512,683));self.assertEqual(native.size,image.size)
        actual=native.getpixel((100,100));expected=image.getpixel((100,100))
        # RGBA resampling can round RGB due to premultiplication.
        self.assertEqual(actual[3],expected[3])
        self.assertTrue(all(abs(a-b)<=2 for a,b in zip(actual[:3],expected[:3])))
        opaque=Image.new("RGBA",image.size,(20,40,60,255))
        self.assertEqual(to_native(to_canonical(opaque)).getpixel((100,100)),opaque.getpixel((100,100)))
        self.assertEqual(image.size,(512,1024))
        with self.assertRaises(ValueError):to_native(image)
