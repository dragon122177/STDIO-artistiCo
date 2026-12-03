import tempfile,unittest,struct
from pathlib import Path
from types import SimpleNamespace as N
from PIL import Image
from core.catalog.library import Library,write_overframe
from core.transactions.patch_recovery import classify,disabled_in_history,scan,prepare_recovery,apply_recovery
from core.transactions.resource_transaction import sha,restore
PREFIX=b"UnityFS\0"
class PatchTests(unittest.TestCase):
    def test_classify(self):
        saved=Image.new("RGBA",(704,1024),"red")
        self.assertEqual(classify(saved,saved,12,12),"intact")
        self.assertEqual(classify(saved,saved,None,12),"missing_registration")
        self.assertEqual(classify(saved,Image.new("RGBA",saved.size,"blue"),12,12),"different_canvas")
        self.assertEqual(classify(saved,Image.new("RGBA",(512,512)),None,12),"normal_candidate")
        self.assertEqual(classify(saved,saved,13,12),"base_conflict")
    def test_history(self):
        disable=(None,{"kind":"gate_only","label":"Disable art 11","items":[]})
        install=(None,{"kind":"overframes","items":[{"bundle":"ab123456"}]})
        self.assertTrue(disabled_in_history([disable,install],11,"ab123456"))
        self.assertFalse(disabled_in_history([install,disable],11,"ab123456"))
    def test_scan_prepare_restore_and_stale(self):
        with tempfile.TemporaryDirectory() as d:
            base=Path(d);root=base/"game"/"LocalData"/"p"/"0000";store=base/"backups"
            gate=root/"22"/"22817d01";art=root/"ab"/"ab123456"
            for p in (gate,art):p.parent.mkdir(parents=True,exist_ok=True)
            original=PREFIX+struct.pack("<HH",21,22)
            gate.write_bytes(original);art.write_bytes(PREFIX+b"card")
            lib=Library(base/"library")
            card={"cardId":1,"name":"A","bundle":art.name,"artId":11,"overframeBaseId":12}
            lib.state["cards"]=[card]
            package=base/"a.overframes";write_overframe(package,card,Image.new("RGBA",(704,1024),"red"))
            lib.import_package(package,"overframes")
            def load(raw):
                if raw==PREFIX+b"card":
                    return N(objects=[N(type=N(name="Texture2D"),path_id=1,read=lambda:N(m_Name="11",m_Width=512,m_Height=512,image=Image.new("RGBA",(512,512),"blue")))])
                return N(objects=[N(type=N(name="TextAsset"),read=lambda:N(m_Name="of_card_asset",m_Script=raw[len(PREFIX):]))])
            report=scan(lib,root,store,lib.rows("overframes"),load=load)
            self.assertEqual(report["items"][0]["status"],"normal_candidate")
            def prepare(path,root,ref):
                self.assertTrue(path.is_file())
                return {"root":str(root),"gate":ref,"count":1,"changes":[(art.name,sha(art),PREFIX+b"new"),(ref,sha(gate),original+struct.pack("<HH",11,12))]}
            prepared=prepare_recovery(lib,report,[0],prepare)
            self.assertEqual(art.read_bytes(),PREFIX+b"card")
            tx,_=apply_recovery(prepared,store)
            self.assertEqual(art.read_bytes(),PREFIX+b"new")
            with self.assertRaises(ValueError):prepare_recovery(lib,report,[0],prepare)
            restore(root,store,tx)
            self.assertEqual(art.read_bytes(),PREFIX+b"card")
            self.assertEqual(gate.read_bytes(),original)
