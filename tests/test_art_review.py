import tempfile,unittest
from pathlib import Path
from PIL import Image
from core.catalog.art_review import compare_candidates,review_card,pixel_digest

class ArtReviewTests(unittest.TestCase):
    def test_exact_groups_and_ambiguous_texture(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d)
            refs=["ab123456","cd123456","ef123456","aa123456"]
            for ref in refs:(root/ref).write_bytes(b"fixture")
            def inspect(path):
                return [{"name":"11"}]* (2 if path.name==refs[3] else 1)
            def decode(path,choice):
                return Image.new("RGBA",(8,8),"blue" if path.name==refs[2] else "red")
            report=compare_candidates([root],11,refs,lambda ref,_:root/ref,inspect,decode)
            self.assertEqual(report["decoded"],3)
            self.assertEqual(report["distinct_pixels"],2)
            self.assertIn(sorted(refs[:2]),report["groups"])
            self.assertEqual(report["rows"][0]["status"],"ambiguous_texture")
            self.assertNotEqual(pixel_digest(Image.new("RGBA",(1,4))),pixel_digest(Image.new("RGBA",(2,2))))
    def test_existing_catalog_unchanged(self):
        card={"cardId":11,"artId":None,"name":"A","bundle":"ab123456"}
        prior=card.copy()
        def scan(loc,names,include_candidates):
            return [],{"candidates":{11:["cd123456"]},"checked":2,"unreadable":0}
        def compare(loc,art,refs):
            self.assertEqual(refs,{"ab123456","cd123456"})
            return {"art":art}
        report=review_card([],card,scan,compare)
        self.assertTrue(report["inferred_art"])
        self.assertEqual(card,prior)
