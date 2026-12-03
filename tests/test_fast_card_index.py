import tempfile,unittest
from pathlib import Path
from unittest.mock import patch
from core.catalog.fast_card_index import illustration_refs,fast_card_index
from core.catalog.game_catalog import update_library
from core.catalog.library import Library

class FastCardIndexTests(unittest.TestCase):
    def test_observed_durendal_reference(self):
        self.assertEqual(illustration_refs(15287)[0],"cae1e01a")
    def test_local_header_and_ambiguity(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d)
            def fixture(ref,valid=True):
                p=root/ref[:2]/ref;p.parent.mkdir(exist_ok=True)
                p.write_bytes(b"UnityFS\0fixture" if valid else b"invalid header")
            fixture(illustration_refs(15287)[0])
            for ref in illustration_refs(123):fixture(ref)
            fixture(illustration_refs(124)[0],False)
            events=[]
            cards,report=fast_card_index([root],{15287:"Durendal",123:"Ambiguous",124:"Invalid",125:"Missing"},progress=lambda *e:events.append(e))
            self.assertEqual([c["cardId"] for c in cards],[15287])
            self.assertEqual(cards[0]["catalogMethod"],"direct_path")
            self.assertIsNone(cards[0]["overframeBaseId"])
            self.assertEqual(report["ambiguous"],1)
            self.assertEqual(report["unreadable"],1)
            self.assertEqual(events[-1],("direct",4,1,4))
    def test_fallback_when_no_candidates(self):
        with tempfile.TemporaryDirectory() as d:
            lib=Library(Path(d)/"lib")
            card={"cardId":1,"artId":1,"overframeBaseId":None,"name":"A","bundle":"ab123456","cardType":""}
            report={"visited":1,"decoded_names":1,"matched":1,"ambiguous":0,"checked":1,"unreadable":0}
            with patch("core.catalog.game_catalog.read_payloads"),patch("core.catalog.game_catalog.decode_card_data",return_value=({1:"A"},b"\0"*8)),patch("core.catalog.game_catalog.fast_card_index",return_value=([],{})),patch("core.catalog.game_catalog.scan_art",return_value=([card],report)) as full:
                self.assertEqual(update_library(lib,[Path(d)],fast=True)["method"],"exhaustive")
                full.assert_called_once()

    def test_exhaustive_promotes_exact_candidate_without_losing_ids(self):
        with tempfile.TemporaryDirectory() as d:
            lib=Library(Path(d)/"lib")
            old={"cardId":1,"artId":1,"overframeBaseId":42,"name":"A","bundle":"ab123456","cardType":"Link","catalogMethod":"direct_path"}
            lib.state["database_catalog"]={"cards":[old],"resources":[]}
            candidate={**old,"overframeBaseId":None,"catalogMethod":"verified_scan"}
            report={"visited":1,"decoded_names":1,"matched":1,"ambiguous":0,"checked":1,"unreadable":0}
            with patch("core.catalog.game_catalog.read_payloads"),patch("core.catalog.game_catalog.decode_card_data",return_value=({1:"A"},b"\0"*8)),patch("core.catalog.game_catalog.scan_art",return_value=([candidate],report)):
                update_library(lib,[Path(d)])
            stored=Library(lib.root).state["database_catalog"]["cards"][0]
            self.assertEqual(stored,{**old,"catalogMethod":"verified_scan"})
