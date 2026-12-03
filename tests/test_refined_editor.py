import tempfile,unittest
from pathlib import Path
from dataclasses import asdict
from PIL import Image
from core.imaging.art_stage import Placement,place,compose,save_project,read_project,SIZE

class RefinedEditorTests(unittest.TestCase):
    def test_mirror_and_rotate(self):
        src=Image.new("RGBA",(2,1),"red");src.putpixel((1,0),(0,0,255,255))
        image=place(src,(0,0,2,1),Placement(mirror=True))
        self.assertEqual(image.getpixel((0,0)),(0,0,255,255))
        image=place(src,(0,0,1,2),Placement(rotation=90))
        self.assertEqual(image.getpixel((0,0)),(0,0,255,255))
        self.assertEqual(image.getpixel((0,1)),(255,0,0,255))
        self.assertEqual(src.getpixel((0,0)),(255,0,0,255))
    def test_lore_alpha_once(self):
        frame=Image.new("RGBA",SIZE,(190,150,100,255))
        out=compose(frame=frame,frame_alpha=.5)
        self.assertEqual(out.getpixel((100,900))[3],128)
        self.assertEqual(out.getpixel((20,900))[3],128)
    def test_frame_tint_isolation(self):
        frame=Image.new("RGBA",SIZE,(190,150,100,255))
        out=compose(frame=frame,frame_color="#0077ff")
        self.assertNotEqual(out.getpixel((20,900)),frame.getpixel((20,900)))
        self.assertEqual(out.getpixel((100,900)),frame.getpixel((100,900)))
        self.assertEqual(compose(frame=frame,frame_color="#0077ff",frame_strength=0).tobytes(),frame.tobytes())
    def test_project_original_and_transforms(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/"test.vhproject"
            source=Image.new("RGBA",(30,40),"blue")
            settings={"subject":asdict(Placement(rotation=270,mirror=True)),"frame_color":"#1177bb","frame_strength":.6}
            save_project(p,settings,{"original":source,"subject":source})
            meta,layers=read_project(p)
            self.assertEqual(meta,settings)
            self.assertEqual(layers["original"].tobytes(),source.tobytes())
            self.assertEqual(Placement(**meta["subject"]).rotation,270)
            self.assertEqual(Placement(**{"scale":1,"x":0,"y":0,"fill":True,"alpha":1}),Placement())
