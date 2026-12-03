import unittest,struct,tempfile
from pathlib import Path
from core.catalog.card_types import infer_type,parse_types,backfill
from core.catalog.game_catalog import classify_state
from core.imaging.frame_preferences import card_kind
from core.transactions.restore_selection import history
from core.transactions.resource_transaction import apply_prepared,sha

class CardTypeTests(unittest.TestCase):
    def test_reference_faces(self):
        cases=[(0x0D,2,"Spell"),(0x4E,2,"Trap"),(0x40,0,"Normal"),(0x83,0,"Fusion"),(0x78,0,"Fusion"),(0x12,0,"Synchro"),(0x17,0,"Xyz"),(0x05,0,"Ritual"),(0x4A,0,"Token"),(0xAB,0,"Link"),(0x9A,0,"Effect Pendulum"),(0x59,0,"Normal Pendulum"),(0xA9,0,"Fusion Pendulum"),(0x24,0,"Synchro Pendulum"),(0x22,0,"Xyz Pendulum"),(0x26,0,"Ritual Pendulum"),(0x41,0,"Effect")]
        for face,secondary,expected in cases:
            self.assertEqual(infer_type(face,secondary),expected)
            self.assertIsNotNone(card_kind({"cardType":expected}))
        self.assertIsNone(infer_type(0,2))
    def test_conflicts_and_preservation(self):
        props=b"\0"*8+b"".join(struct.pack("<HBBI",i,f,0,0) for i,f in ((1,0xAB),(2,0x83),(2,0x12),(3,0x12),(4,0x12),(5,0x12)))
        types,ambiguous=parse_types(props)
        self.assertEqual(ambiguous,{2})
        cards=[{"cardId":i,"name":str(i),"bundle":f"ab{i:06x}","artId":None,"overframeBaseId":77,"cardType":""} for i in range(1,6)]
        cards[2]["cardType"]="Fusion"
        cards[3]["artId"]=99
        names={i:str(i) for i in range(1,6)};names[5]="Different"
        result,count=backfill(cards,names,types,ambiguous)
        self.assertEqual(count,{"typed":1,"type_conflicts":2,"type_unmatched":2})
        self.assertEqual(result[0]["cardType"],"Link")
        self.assertEqual(result[0]["overframeBaseId"],77)
        self.assertEqual(result[2]["cardType"],"Fusion")
        self.assertEqual(cards[0]["cardType"],"")
        state={"cards":[],"database_catalog":{"cards":cards,"resources":[{"id":1}]},"packages":[{"name":"saved"}]}
        changed,_=classify_state(state,names,types,ambiguous)
        self.assertEqual(changed["packages"],state["packages"])
        self.assertEqual(changed["database_catalog"]["resources"],state["database_catalog"]["resources"])
    def test_history_normalizes_path(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d)/"0000";store=Path(d)/"backups"
            p=root/"ab"/"ab123456";p.parent.mkdir(parents=True);p.write_bytes(b"UnityFS\0old")
            tx,_=apply_prepared(root,store,None,[(p.name,sha(p),b"UnityFS\0new")],"test",kind="restore_batch")
            self.assertEqual(history(root/".."/"0000",store)[0][1]["id"],tx)
