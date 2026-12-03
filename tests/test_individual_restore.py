import tempfile,unittest,struct
from pathlib import Path
from types import SimpleNamespace as N
from core.transactions.individual_restore import prepare_restore,execute
from core.transactions.resource_transaction import apply_prepared,restore,sha
from core.catalog.library_tracking import modification_index
from core.transactions.patch_recovery import disabled_in_history
from core.transactions.restore_selection import history
PREFIX=b"UnityFS\0"
def gate(*pairs):return PREFIX+b"".join(struct.pack("<HH",*p) for p in pairs)
def load(raw):
    if raw[len(PREFIX):] in (b"normal",b"of1",b"of2",b"other"):
        size=(512,512) if raw==PREFIX+b"normal" else (704,1024)
        return N(objects=[N(type=N(name="Texture2D"),path_id=9,assets_file=N(name="CAB-card"),read=lambda:N(m_Name="11",m_Width=size[0],m_Height=size[1]))])
    class Asset:
        m_Name="of_card_asset"
        def __init__(self):self.m_Script=raw[len(PREFIX):]
        def save(self):pass
    asset=Asset()
    obj=N(type=N(name="TextAsset"),path_id=1,assets_file=N(name="CAB-gate"),read=lambda:asset)
    return N(objects=[obj],file=N(save=lambda **_:PREFIX+(asset.m_Script if isinstance(asset.m_Script,bytes) else asset.m_Script.encode("utf-8","surrogateescape"))))
class IndividualRestoreTests(unittest.TestCase):
    def fixture(self,d,initial=None):
        root=Path(d)/"game"/"0000";store=Path(d)/"backups"
        a=root/"ab"/"ab123456";g=root/"22"/"22817d01";b=root/"cd"/"cd123456"
        for p in (a,g,b):p.parent.mkdir(parents=True,exist_ok=True)
        a.write_bytes(PREFIX+b"normal");b.write_bytes(PREFIX+b"normal");g.write_bytes(initial or gate((21,22)))
        card={"cardId":1,"name":"A","bundle":a.name,"artId":11,"overframeBaseId":12}
        return root,store,a,b,g,card
    def install(self,root,store,a,g,art,table):
        return apply_prepared(root,store,g.name,[(a.name,sha(a),PREFIX+art),(g.name,sha(g),table)],"install")[0]
    def test_collection_and_later_edits_preserved(self):
        with tempfile.TemporaryDirectory() as d:
            root,store,a,b,g,c=self.fixture(d)
            first=apply_prepared(root,store,g.name,[(a.name,sha(a),PREFIX+b"of1"),(b.name,sha(b),PREFIX+b"other"),(g.name,sha(g),gate((21,22),(11,12),(31,32)))],"collection")[0]
            self.install(root,store,a,g,b"of2",gate((21,22),(11,12),(31,32),(41,42)))
            report=prepare_restore(root,store,c,[c],load=load)
            self.assertEqual(report["source_tx"],first)
            self.assertEqual(a.read_bytes(),PREFIX+b"of2")
            tx,_=execute(report)
            self.assertEqual(a.read_bytes(),PREFIX+b"normal")
            self.assertEqual(b.read_bytes(),PREFIX+b"other")
            self.assertEqual(g.read_bytes(),gate((21,22),(31,32),(41,42)))
            self.assertEqual(modification_index(root,store)[0][a.name]["status"],"mod_restored_previous")
            self.assertTrue(disabled_in_history(history(root,store),11,a.name))
            restore(root,store,tx)
            self.assertEqual(a.read_bytes(),PREFIX+b"of2")
            self.assertEqual(g.read_bytes(),gate((21,22),(11,12),(31,32),(41,42)))
    def test_reject_preexisting_registration(self):
        with tempfile.TemporaryDirectory() as d:
            root,store,a,b,g,c=self.fixture(d,gate((11,12),(21,22)))
            self.install(root,store,a,g,b"of1",gate((11,12),(21,22)))
            with self.assertRaisesRegex(ValueError,"predates"):prepare_restore(root,store,c,[c],load=load)
            self.assertEqual(a.read_bytes(),PREFIX+b"of1")
    def test_conflict_and_stale(self):
        with tempfile.TemporaryDirectory() as d:
            root,store,a,b,g,c=self.fixture(d)
            self.install(root,store,a,g,b"of1",gate((21,22),(11,12)))
            with self.assertRaises(ValueError):prepare_restore(root,store,c,[c,{**c,"cardId":2}],load=load)
            report=prepare_restore(root,store,c,[c],load=load)
            g.write_bytes(gate((21,22),(11,12),(31,11)))
            with self.assertRaises(ValueError):execute(report)
            with self.assertRaisesRegex(ValueError,"base"):prepare_restore(root,store,c,[c],load=load)
            g.write_bytes(gate((21,22),(11,12)))
            a.write_bytes(PREFIX+b"of2")
            with self.assertRaises(ValueError):prepare_restore(root,store,c,[c],load=load)
    def test_damaged_backup(self):
        with tempfile.TemporaryDirectory() as d:
            root,store,a,b,g,c=self.fixture(d)
            tx=self.install(root,store,a,g,b"of1",gate((21,22),(11,12)))
            (store/tx/"before"/a.name).write_bytes(PREFIX+b"other")
            with self.assertRaisesRegex(ValueError,"hash"):prepare_restore(root,store,c,[c],load=load)
