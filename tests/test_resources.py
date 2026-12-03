import string, struct, tempfile, unittest
from pathlib import Path
from unittest.mock import patch
import i18n
from core.imaging.frames_library import NAMES, discover, valid_frame
class ResourceTests(unittest.TestCase):
    def test_locales(self):
        a,b=(i18n.messages(l) for l in i18n.LANGUAGES)
        self.assertEqual(a.keys(),b.keys())
        for k in a:
            self.assertEqual({x[1] for x in string.Formatter().parse(a[k]) if x[1]}, {x[1] for x in string.Formatter().parse(b[k]) if x[1]})
    def test_preference(self):
        with tempfile.TemporaryDirectory() as d:
            with patch.object(i18n,"preference",return_value=Path(d)/"language.txt"):
                self.assertEqual(i18n.load_language(),"es-ES")
                i18n.save_language("en-US")
                self.assertEqual(i18n.load_language(),"en-US")
                with self.assertRaises(ValueError):i18n.save_language("../bad")
    def test_frame_header(self):
        self.assertEqual(len(NAMES),34)
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/"Effect.png"
            p.write_bytes(b"\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR"+struct.pack(">II",704,1024)+b"0"*16)
            self.assertTrue(valid_frame(p))
            (Path(d)/"other.png").write_bytes(p.read_bytes())
            (Path(d)/"Fusion.png").write_bytes(b"bad")
            self.assertEqual(discover(d),[p])
