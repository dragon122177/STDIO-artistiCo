import tempfile,unittest
from pathlib import Path
from preflight import report

class PreflightTests(unittest.TestCase):
    def test_incomplete_snapshot_rejected(self):
        with tempfile.TemporaryDirectory() as d:
            result=report(Path(d))
        self.assertFalse(result["ready"])
        self.assertFalse(result["game_validated"])
        self.assertNotIn(d,str(result))
        self.assertTrue(any(c["check"]=="requirements" and c["status"]=="fail" for c in result["checks"]))

    def test_repository_snapshot(self):
        result=report()
        by_name={c["check"]:c for c in result["checks"]}
        self.assertEqual(by_name["frames"]["status"],"pass")
        self.assertEqual(by_name["frames"]["count"],34)
        self.assertEqual(by_name["locales"]["status"],"pass")
