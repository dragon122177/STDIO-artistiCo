import tempfile,unittest
from pathlib import Path
from core.imaging.frame_preferences import FrameDefaults,card_kind,STEMS
from core.imaging.frames_library import KINDS

class FrameDefaultTests(unittest.TestCase):
    def test_all_types_and_variants(self):
        self.assertEqual(len(STEMS),34)
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/"defaults.json";defaults=FrameDefaults(p)
            for kind in KINDS:
                card={"cardType":kind}
                self.assertEqual(defaults.choose(card,STEMS),kind)
                defaults.remember(card,"OfGradient"+kind)
                self.assertEqual(FrameDefaults(p).choose(card,STEMS),"OfGradient"+kind)
            self.assertEqual(card_kind({"cardType":"Fusion Pendulum"}),"PendulumFusion")
            self.assertIsNone(defaults.choose({"cardType":""},STEMS))
    def test_blank_missing_reset(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/"defaults.json";defaults=FrameDefaults(p);card={"cardType":"Link"}
            defaults.remember(card,"OfGradientLink")
            self.assertIsNone(defaults.choose(card,{"Link"}))
            defaults.remember(card,"")
            self.assertEqual(FrameDefaults(p).choose(card,STEMS),"")
            defaults.reset(card)
            self.assertEqual(defaults.choose(card,STEMS),"Link")
    def test_invalid_preferences_preserved(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/"defaults.json";p.write_text('{"schema":1,"defaults":{"Link":"missing"}}',encoding="utf-8")
            before=p.read_bytes()
            with self.assertRaises(ValueError):FrameDefaults(p)
            self.assertEqual(p.read_bytes(),before)
