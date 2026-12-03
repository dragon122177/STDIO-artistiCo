import unittest,tempfile,struct
from pathlib import Path
from types import SimpleNamespace as N
from core.overframes.gate_control import change_pairs,prepare_toggle,apply_toggle,prepare_batch,apply_batch
from core.transactions.resource_transaction import restore

PREFIX=b"UnityFS\0"
def load(raw):
    if raw==PREFIX+b"card":
        return N(objects=[N(type=N(name="Texture2D"),read=lambda:N(m_Name="11",m_Width=704,m_Height=1024))])
    class Asset:
        m_Name="of_card_asset"
        def __init__(self):self.m_Script=raw[len(PREFIX):].decode("utf-8","surrogateescape")
        def save(self):pass
    asset=Asset()
    obj=N(type=N(name="TextAsset"),path_id=1,assets_file=N(name="CAB-test"),read=lambda:asset)
    return N(objects=[obj],file=N(save=lambda **_:PREFIX+asset.m_Script.encode("utf-8","surrogateescape")))

class GateControlTests(unittest.TestCase):
    def test_pair_isolation(self):
        pairs=((1,2),(3,4),(1,2),(5,2))
        self.assertEqual(change_pairs(pairs,1,2,False),((3,4),(5,2)))
        self.assertEqual(change_pairs(pairs,6,6,True),(*pairs,(6,6)))
        self.assertEqual(change_pairs(pairs,1,2,True),pairs)
        with self.assertRaises(ValueError):change_pairs(pairs,1,9,False)
    def test_live_toggle_and_undo(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d)/"game"/"LocalData"/"p"/"0000";store=Path(d)/"backups"
            gate=root/"22"/"22817d01";art=root/"ab"/"ab123456"
            for p in (gate,art):p.parent.mkdir(parents=True,exist_ok=True)
            original=PREFIX+struct.pack("<HH",21,22)
            gate.write_bytes(original);art.write_bytes(PREFIX+b"card")
            card={"cardId":1,"bundle":art.name,"name":"A","artId":11,"overframeBaseId":12}
            report=prepare_toggle(root,card,[card],True,load=load)
            self.assertEqual(gate.read_bytes(),original)
            first,_=apply_toggle(report,store)
            self.assertEqual(gate.read_bytes(),original+struct.pack("<HH",11,12))
            report=prepare_toggle(root,card,[card],False,load=load)
            second,_=apply_toggle(report,store)
            self.assertEqual(gate.read_bytes(),original)
            self.assertEqual(art.read_bytes(),PREFIX+b"card")
            with self.assertRaises(ValueError):restore(root,store,first)
            restore(root,store,second)
            restore(root,store,first)
            self.assertEqual(gate.read_bytes(),original)
    def test_stale_art_and_shared_identity(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d)/"game"/"LocalData"/"p"/"0000";store=Path(d)/"backups"
            gate=root/"22"/"22817d01";art=root/"ab"/"ab123456"
            for p in (gate,art):p.parent.mkdir(parents=True,exist_ok=True)
            original=PREFIX+struct.pack("<HH",21,22)
            gate.write_bytes(original);art.write_bytes(PREFIX+b"card")
            card={"cardId":1,"bundle":art.name,"name":"A","artId":11,"overframeBaseId":None}
            with self.assertRaises(ValueError):prepare_toggle(root,card,[card,{**card,"cardId":2}],True,load=load)
            report=prepare_toggle(root,card,[card],True,load=load)
            self.assertTrue(report["base_proposed"])
            art.write_bytes(PREFIX+b"changed")
            with self.assertRaises(ValueError):apply_toggle(report,store)
            self.assertEqual(gate.read_bytes(),original)

    def test_batch_single_transaction_and_stale_guard(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d)/"game"/"LocalData"/"p"/"0000";store=Path(d)/"backups"
            gate=root/"22"/"22817d01";a=root/"ab"/"ab123456";b=root/"cd"/"cd123456"
            for p in (gate,a,b):p.parent.mkdir(parents=True,exist_ok=True)
            original=PREFIX+struct.pack("<HH",21,22)
            gate.write_bytes(original);a.write_bytes(PREFIX+b"card");b.write_bytes(PREFIX+b"card2")
            def loader(raw):
                if raw==PREFIX+b"card2":return N(objects=[N(type=N(name="Texture2D"),read=lambda:N(m_Name="13",m_Width=704,m_Height=1024))])
                return load(raw)
            cards=[{"cardId":1,"bundle":a.name,"name":"A","artId":11,"overframeBaseId":12},
                   {"cardId":2,"bundle":b.name,"name":"B","artId":13,"overframeBaseId":14}]
            report=prepare_batch(root,cards,cards,True,load=loader)
            self.assertEqual(gate.read_bytes(),original)
            b.write_bytes(PREFIX+b"changed")
            with self.assertRaises(ValueError):apply_batch(report,store)
            self.assertEqual(gate.read_bytes(),original)
            b.write_bytes(PREFIX+b"card2")
            tx,_=apply_batch(report,store)
            self.assertEqual(gate.read_bytes(),original+struct.pack("<HHHH",11,12,13,14))
            restore(root,store,tx)
            self.assertEqual(gate.read_bytes(),original)
            with self.assertRaises(ValueError):prepare_batch(root,[{**cards[0],"overframeBaseId":None}],cards,True,load=loader)
