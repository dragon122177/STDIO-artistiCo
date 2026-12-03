import unittest
from PIL import Image
from core.imaging.accessory_art import render,preview,Adjust

class AccessoryTests(unittest.TestCase):
    def test_fit_fill_and_stretch(self):
        base=Image.new("RGBA",(120,60),"blue")
        art=Image.new("RGBA",(30,60),"red")
        fit=render(base,art,Adjust(fit="fit"))
        self.assertEqual(fit.size,base.size)
        self.assertEqual(fit.getpixel((0,30))[3],0)
        self.assertEqual(fit.getpixel((60,30)),(255,0,0,255))
        self.assertEqual(render(base,art).getpixel((0,30)),(255,0,0,255))
        self.assertEqual(render(base,art,Adjust(fit="stretch")).getpixel((119,59)),(255,0,0,255))
        self.assertEqual(base.getpixel((0,0)),(0,0,255,255))
    def test_alpha_and_variants(self):
        base=Image.new("RGBA",(48,64),(0,0,0,128))
        art=Image.new("RGBA",(48,64),(30,40,50,128))
        result=render(base,art,Adjust(keep_alpha=True))
        self.assertEqual(result.getpixel((0,0)),(30,40,50,64))
        for size in ((64,64),(128,128),(256,256)):
            self.assertEqual(render(Image.new("RGBA",size),art,Adjust(rotation=90,mirror=True)).size,size)
        self.assertEqual(preview(Image.new("RGBA",(1024,1024)),art,Adjust()).size,(460,460))
    def test_invalid(self):
        with self.assertRaises(ValueError):render(Image.new("RGBA",(10,10)),Image.new("RGBA",(10,10)),Adjust(scale=0))
