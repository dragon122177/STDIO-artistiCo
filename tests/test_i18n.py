import json,tempfile,unittest
from pathlib import Path
from unittest.mock import patch
import i18n

class LocaleTests(unittest.TestCase):
    def test_discover_and_fallback(self):
        with tempfile.TemporaryDirectory() as t:
            root=Path(t);folder=root/"locales";folder.mkdir()
            (folder/"en-US.json").write_text(json.dumps({"ready":"Ready","count":"Count {n}","safe":"Safe"}),encoding="utf-8")
            (folder/"ja-JP.json").write_text(json.dumps({"ready":"Japanese","count":"Wrong {x}","safe":"{"}),encoding="utf-8")
            (folder/"bad.json").write_text("{}",encoding="utf-8")
            with patch.object(i18n,"ROOT",root):
                self.assertIn("ja-JP",i18n.available_languages())
                self.assertNotIn("bad",i18n.available_languages())
                self.assertEqual(i18n.messages("ja-JP"),{"ready":"Japanese","count":"Count {n}","safe":"Safe"})
                self.assertEqual(i18n.messages("../bad"),i18n.messages("en-US"))
