import unittest,tempfile
from pathlib import Path
from core.imaging.compositor import available,Image,SIZE
from core.imaging.art_stage import *
@unittest.skipUnless(available(),"Pillow required")
class StageTests(unittest.TestCase):
    def test_placement_and_finish(self):
        from PIL import ImageDraw
        frame=Image.new("RGBA",SIZE,(180,150,120,255))
        ImageDraw.Draw(frame).rectangle((88,190,615,717),fill=(0,0,0,0))
        person=Image.new("RGBA",(100,200),"red")
        bg=Image.new("RGBA",(200,100),"blue")
        a=compose(person,bg,frame,"Effect",Placement(fill=False),Placement(),True,True)
        b=compose(person,bg,frame,"Effect",Placement(fill=True),Placement(),True,True,lore_color="#00ff00")
        self.assertEqual(a.size,SIZE)
        self.assertNotEqual(a.getpixel((100,300)),b.getpixel((100,300)))
        self.assertNotEqual(a.getpixel((100,900)),b.getpixel((100,900)))
        self.assertEqual(a.getpixel((20,900)),b.getpixel((20,900)))
        self.assertEqual(frame.getpixel((100,900)),(180,150,120,255))
        self.assertEqual(a.getpixel((352,450)),(255,0,0,255))
    def test_project_roundtrip(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/"x.vhproject"
            im=Image.new("RGBA",(20,30),(1,2,3,123))
            settings={"style":"Effect","lore_color":"#ff0000"}
            save_project(p,settings,{"subject":im})
            s,l=read_project(p)
            self.assertEqual(s,settings)
            self.assertEqual(l["subject"].tobytes(),im.tobytes())
            with self.assertRaises(FileExistsError):save_project(p,settings,{"subject":im})
