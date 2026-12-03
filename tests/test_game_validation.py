import unittest,tempfile,struct,json
from pathlib import Path
from types import SimpleNamespace as N
from PIL import Image
from core.resources.game_validation import diagnostic
PREFIX=b"UnityFS\0"
def load(raw):
    if raw==PREFIX+b"card":
        obj=N(type=N(name="Texture2D"),path_id=9,read=lambda:N(m_Name="11",m_Width=512,m_Height=512,image=Image.new("RGBA",(512,512),"blue")))
        return N(objects=[obj])
    class Asset:
        m_Name="of_card_asset"
        def __init__(self):self.m_Script=raw[len(PREFIX):]
        def save(self):pass
    value=Asset()
    obj=N(type=N(name="TextAsset"),path_id=1,assets_file=N(name="CAB-gate"),read=lambda:value)
    return N(objects=[obj],file=N(save=lambda **_:PREFIX+value.m_Script))
class ValidationTests(unittest.TestCase):
    def test_memory_probes_and_privacy(self):
        with tempfile.TemporaryDirectory(prefix="private-path-") as d:
            root=Path(d)/"0000";store=Path(d)/"backups";frames=Path(d)/"frames"
            g=root/"22"/"22817d01";a=root/"ab"/"ab123456"
            for p in (g,a):p.parent.mkdir(parents=True,exist_ok=True)
            initial=PREFIX+struct.pack("<HH",21,22);g.write_bytes(initial);a.write_bytes(PREFIX+b"card")
            card={"cardId":1,"bundle":a.name,"name":"Private name","artId":None}
            calls=[]
            def rebuild(raw,selection,image,overframe=False):
                calls.append((image.size,overframe))
                return PREFIX+b"copy"
            report=diagnostic([root],store,frames,[card],load=load,rebuild=rebuild,read_cards=False)
            checks={r["check"]:r["status"] for r in report["checks"]}
            self.assertEqual(checks["registry_roundtrip"],"pass")
            self.assertEqual(checks["native_roundtrip"],"pass")
            self.assertEqual(checks["overframe_roundtrip"],"pass")
            self.assertEqual(checks["source_integrity"],"pass")
            self.assertEqual(calls,[((512,512),False),((704,1024),True)])
            self.assertEqual(g.read_bytes(),initial);self.assertEqual(a.read_bytes(),PREFIX+b"card")
            self.assertFalse(store.exists())
            text=json.dumps(report)
            self.assertNotIn("private-path-",text);self.assertNotIn("Private name",text)
            self.assertFalse(report["game_write_performed"])
    def test_missing_profile_and_sample_limit(self):
        with tempfile.TemporaryDirectory() as d:
            report=diagnostic([],Path(d)/"store",Path(d)/"frames")
            self.assertIn({"check":"profile","status":"skip","reason":"not_connected"},report["checks"])
            with self.assertRaises(ValueError):diagnostic([],Path(d)/"store",Path(d)/"frames",[{}]*4)
    def test_failure_does_not_expose_path(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d)/"0000";root.mkdir()
            report=diagnostic([root],Path(d)/"store",Path(d)/"frames",load=load,read_cards=False)
            self.assertEqual(next(r for r in report["checks"] if r["check"]=="registry_read")["status"],"fail")
            self.assertNotIn(str(root),json.dumps(report))
