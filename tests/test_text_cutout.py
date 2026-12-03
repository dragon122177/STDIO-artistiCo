import tempfile,unittest
from pathlib import Path
from PIL import Image,ImageDraw
from core.imaging.text_cutout import prompts,text_cutout,trimap,refine_boundary

class TextCutoutTests(unittest.TestCase):
    def test_subject_accessories_and_detached_objects(self):
        try:import numpy as np
        except ImportError:self.skipTest("Optional numpy")
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);(root/"config.json").write_text("{}")
            image=Image.new("RGB",(40,40),"white")
            body=np.zeros((40,40),bool);body[10:25,10:25]=True
            near=np.zeros_like(body);near[15:20,23:32]=True
            far=np.zeros_like(body);far[0:3,0:3]=True
            masks={"hero":[body],"blade":[near,far],"none":[]}
            factory=lambda *_:lambda word:masks[word]
            out=text_cutout(image,root,"hero","blade",factory)
            self.assertEqual(out.getpixel((30,17)),255)
            self.assertEqual(out.getpixel((1,1)),0)
            with self.assertRaises(ValueError):text_cutout(image,root,"none",predictor_factory=factory)
            self.assertEqual(prompts("hero, hero, blade"),["hero","blade"])

    def test_matte_preserves_outside_band(self):
        try:import numpy as np
        except ImportError:self.skipTest("Optional numpy")
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);(root/"config.json").write_text("{}")
            image=Image.new("RGBA",(40,40),"white")
            mask=Image.new("L",image.size);ImageDraw.Draw(mask).rectangle((10,10,29,29),fill=255)
            original=mask.tobytes();guide=trimap(mask,3)
            out=refine_boundary(image,mask,root,3,lambda *args:np.full((40,40),.4))
            self.assertEqual(out.getpixel((20,20)),255)
            self.assertEqual(out.getpixel((0,0)),0)
            self.assertEqual(out.getpixel((10,10)),102)
            self.assertEqual(guide.getpixel((10,10)),128)
            self.assertEqual(mask.tobytes(),original)
            with self.assertRaises(ValueError):trimap(Image.new("L",image.size,255))
