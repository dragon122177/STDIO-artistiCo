import unittest,tempfile,struct
from pathlib import Path
from types import SimpleNamespace as N
from core.overframes.prepared_identity import resolve_prepared

PREFIX=b"UnityFS\0"
class IdentityTests(unittest.TestCase):
    def test_read_only_resolution(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d)/"0000";gate=root/"22"/"22817d01";art=root/"ab"/"ab123456"
            for p in (gate,art):p.parent.mkdir(parents=True,exist_ok=True)
            original=PREFIX+struct.pack("<HH",11,12)
            gate.write_bytes(original);art.write_bytes(PREFIX+b"art")
            card={"cardId":1,"name":"A","bundle":art.name,"artId":None,"overframeBaseId":None,"cardType":"Link"}
            def load(raw):
                if raw==PREFIX+b"art":
                    return N(objects=[N(type=N(name="Texture2D"),read=lambda:N(m_Name="11"))])
                return N(objects=[N(type=N(name="TextAsset"),read=lambda:N(m_Name="of_card_asset",m_Script=raw[len(PREFIX):]))])
            meta,registered=resolve_prepared(root,card,[card],load=load)
            self.assertEqual((meta["artId"],meta["overframeBaseId"],meta["cardType"],registered),(11,12,"Link",True))
            with self.assertRaises(ValueError):resolve_prepared(root,card,[card,{**card,"cardId":2}],load=load)
            self.assertEqual(gate.read_bytes(),original)
            self.assertEqual(art.read_bytes(),PREFIX+b"art")
            self.assertIsNone(card["artId"])
