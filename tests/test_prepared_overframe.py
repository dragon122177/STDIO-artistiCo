import unittest,tempfile
from pathlib import Path
from dataclasses import asdict
from PIL import Image
from core.imaging.art_stage import SIZE,Placement,place,compose,save_project,read_project
from core.imaging.render_cache import LayerCache
class PreparedTests(unittest.TestCase):
    def test_exact_layer_coordinates(self):
        art=Image.new("RGBA",SIZE)
        art.putpixel((33,44),(255,0,0,255))
        art.putpixel((700,1000),(10,20,30,127))
        self.assertEqual(place(art,(88,190,616,718),Placement(full_canvas=True),True).tobytes(),art.tobytes())
        self.assertNotEqual(place(art,(88,190,616,718),Placement()).tobytes(),art.tobytes())
    def test_layer_order_and_cache(self):
        bg=Image.new("RGBA",SIZE,"blue")
        frame=Image.new("RGBA",SIZE)
        frame.paste("green",(0,0,100,100))
        person=Image.new("RGBA",SIZE)
        person.paste("red",(20,20,60,60))
        p=Placement(full_canvas=True)
        args=(person,bg,frame,"Effect",p,p,True,True,None,None,None,1,1,None,1)
        result=compose(*args)
        self.assertEqual(result.getpixel((30,30)),(255,0,0,255))
        self.assertEqual(result.getpixel((80,80)),(0,128,0,255))
        self.assertEqual(result.getpixel((200,200)),(0,0,255,255))
        cache=LayerCache()
        self.assertEqual(cache.render(person,None,*args[1:]).tobytes(),result.tobytes())
    def test_saved_alignment(self):
        with tempfile.TemporaryDirectory() as d:
            path=Path(d)/"prepared.vhproject"
            p=Placement(full_canvas=True)
            save_project(path,{"subject":asdict(p)},{"subject":Image.new("RGBA",SIZE)})
            settings,_=read_project(path)
            self.assertEqual(Placement(**settings["subject"]),p)
            self.assertFalse(Placement(**{"scale":1}).full_canvas)
