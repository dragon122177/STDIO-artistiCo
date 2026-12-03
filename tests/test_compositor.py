import tempfile, unittest
from pathlib import Path
from core.imaging import compositor as c

@unittest.skipUnless(c.available(),"Optional editor dependency not installed")
class CompositorTests(unittest.TestCase):
    def test_layers_and_alpha(self):
        a=c.Image.new("RGBA",c.SIZE,(255,0,0,255))
        f=c.Image.new("RGBA",c.SIZE,(0,0,255,255))
        self.assertEqual(c.composite(a,f).getpixel((100,100)),(0,0,255,255))
        self.assertEqual(c.composite(a,f,c.Layout(frame_above=False)).getpixel((100,100)),(255,0,0,255))
        self.assertEqual(c.composite(a,None,c.Layout(art_opacity=.5)).getpixel((100,100)),(255,0,0,128))
        self.assertEqual(c.composite().getpixel((0,0)),(0,0,0,0))
    def test_position_and_bounds(self):
        a=c.Image.new("RGBA",(100,100),"red")
        im=c.composite(a,None,c.Layout(scale=.5,x=10))
        self.assertEqual(im.size,c.SIZE)
        self.assertEqual(im.getpixel((0,0)),(0,0,0,0))
        self.assertEqual(im.getpixel((362,512)),(255,0,0,255))
        with self.assertRaises(ValueError):c.composite(a,None,c.Layout(scale=99))
        with self.assertRaises(ValueError):c.composite(a,None,c.Layout(x=float("nan")))
    def test_input_and_export(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/"source.png";out=Path(d)/"export.png"
            c.Image.new("RGBA",c.SIZE,(5,20,30,128)).save(p)
            original=p.read_bytes()
            a=c.load_image(p,True)
            c.export_png(c.composite(a),out)
            with c.Image.open(out) as loaded:
                self.assertEqual(loaded.size,c.SIZE)
                self.assertEqual(loaded.mode,"RGBA")
                self.assertEqual(loaded.getpixel((100,100)),(5,20,30,128))
            with self.assertRaises(FileExistsError):c.export_png(a,p)
            self.assertEqual(p.read_bytes(),original)
    def test_reject_bad_frame(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/"frame.png";c.Image.new("RGBA",(10,10)).save(p)
            with self.assertRaises(ValueError):c.load_image(p,True)
