import unittest,tempfile,struct
from pathlib import Path
from types import SimpleNamespace as N
from core.overframes.gate_audit import classify,audit

class GateAuditTests(unittest.TestCase):
    def setUp(self):
        self.card={"cardId":10,"name":"Card","bundle":"ab123456","artId":11,"overframeBaseId":12}
        self.texture={"name":"11","width":704,"height":1024}
    def test_classification(self):
        c,t=self.card,self.texture
        for mapping,expected in (({11:12},"registered_canvas"),({},"orphan_candidate"),({11:13},"base_conflict")):
            self.assertEqual(classify(c,[t],mapping)["status"],expected)
        self.assertEqual(classify(c,[{**t,"width":512}],{11:12})["status"],"registered_non_canvas")
        self.assertEqual(classify(c,[{**t,"width":512}],{})["status"],"ordinary_texture")
        self.assertEqual(classify(c,[{**t,"name":"13"}],{})["status"],"identity_conflict")
        self.assertEqual(classify(c,[t,t],{})["status"],"ambiguous_texture")
        self.assertEqual(classify({**c,"artId":None},[t,{**t,"name":"13"}],{})["status"],"ambiguous_texture")
    def test_read_only_scan(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d)/"game"/"LocalData"/"p"/"0000"
            gate=root/"22"/"22817d01";card=root/"ab"/"ab123456"
            for path in (gate,card):
                path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(b"UnityFS\0fixture")
            def load(raw):
                return N(objects=[N(type=N(name="TextAsset"),read=lambda:N(m_Name="of_card_asset",m_Script=struct.pack("<HHHH",11,12,21,22)))])
            report=audit(root,[self.card,{**self.card,"cardId":20,"bundle":"cd123456"}],load=load,inspect_fn=lambda _: [self.texture])
            self.assertEqual(report["counts"],{"registered_canvas":1,"missing_local":1})
            self.assertEqual(report["unobserved_gate_ids"],[21])
            self.assertEqual(gate.read_bytes(),b"UnityFS\0fixture")
            self.assertEqual(card.read_bytes(),b"UnityFS\0fixture")
