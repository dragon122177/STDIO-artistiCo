import unittest,tempfile
from pathlib import Path
from core.overframes.registry_sync import RegistrySnapshot,status_for,matches,stamp
class RegistrySyncTests(unittest.TestCase):
    def test_status_identity_and_saved(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d)/"0000";gate=root/"22"/"22817d01"
            gate.parent.mkdir(parents=True);gate.write_bytes(b"UnityFS\0gate")
            card={"cardId":1,"bundle":"ab123456","artId":11,"overframeBaseId":12}
            report={"root":str(root.resolve()),"gate":gate.name,"gate_stamp":stamp(gate),"rows":[{"cardId":1,"bundle":"ab123456","expectedArtId":11,"expectedBaseId":12,"status":"registered_canvas"}]}
            snapshot=RegistrySnapshot(report)
            self.assertTrue(snapshot.valid_for([root]))
            self.assertEqual(status_for({"card":card},snapshot),"reg_registered_canvas")
            self.assertEqual(status_for({"card":card,"package":{"id":1}},snapshot),"reg_saved")
            self.assertEqual(status_for({"card":{**card,"overframeBaseId":13}},snapshot),"reg_unknown")
            self.assertEqual(status_for({"card":{**card,"bundle":"cd123456"}},snapshot),"reg_unknown")
            self.assertEqual(status_for({"card":card}),"reg_unknown")
            self.assertEqual(status_for({"card":None},snapshot),"")
            self.assertFalse(snapshot.valid_for([]))
            gate.write_bytes(b"UnityFS\0changed")
            self.assertFalse(snapshot.valid_for([root]))
    def test_filter_groups(self):
        self.assertTrue(matches("reg_base_conflict","reg_conflict"))
        self.assertTrue(matches("reg_missing_local","reg_unavailable"))
        self.assertTrue(matches("reg_saved","reg_all"))
        self.assertFalse(matches("reg_saved","reg_registered_canvas"))
