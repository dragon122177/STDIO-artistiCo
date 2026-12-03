import struct,unittest
from PIL import Image
from core.imaging.link_markers import parse_link_markers,link_overlay,validate_mask
from core.imaging.link_geometry import CROPS,TEMPLATE,fit_glyph
from core.imaging.art_stage import compose,Placement
from core.imaging.render_cache import LayerCache

def orange(pixel):
    r,g,b,a=pixel
    return a>180 and r>160 and r>g+15 and g>b

def count(image,crop,predicate):
    x,y,w,h=crop
    return sum(predicate(p) for p in image.crop((x,y,x+w,y+h)).getdata())

class LinkTests(unittest.TestCase):
    def test_packed_bits(self):
        props=b"\0"*8+struct.pack("<HBBI",123,0xAB,4,(0xA5<<9)|250)+struct.pack("<HBBI",124,0xA9,4,255<<9)
        self.assertEqual(parse_link_markers(props),{123:0xA5})
        with self.assertRaises(ValueError):parse_link_markers(props+b"x")
        with self.assertRaises(ValueError):parse_link_markers(props+struct.pack("<HBBI",123,0xAB,4,1<<9))

    def test_known_card_records(self):
        # Known CARD_Prop record examples.
        examples=[("ea326bc56480e002",64),("b83aabd0e6b4e002",90),
                  ("eb326bc8be30e002",24),("ec32abcce644e102",162),
                  ("1e33abc550042000",2),("66346bc46420e002",16)]
        for record,expected in examples:
            raw=bytes.fromhex(record);ident=struct.unpack_from("<H",raw)[0]
            self.assertEqual(parse_link_markers(b"\0"*8+raw),{ident:expected})

    def test_all_directions_real_template(self):
        with Image.open(TEMPLATE) as frame:
            for crop in CROPS:
                vertices,center=fit_glyph(frame,crop)
                self.assertEqual(len(vertices),3)
                self.assertTrue(0<=center[0]<crop[2] and 0<=center[1]<crop[3])
        for i in range(8):
            overlay=link_overlay("Link",1<<i)
            self.assertGreater(count(overlay,CROPS[i],orange),200)
            for j in range(8):
                if j!=i:self.assertEqual(count(overlay,CROPS[j],orange),0)
            self.assertEqual(overlay.tobytes(),link_overlay("OfGradientLink",1<<i).tobytes())
        self.assertIsNone(link_overlay("Fusion",255))
        self.assertIsNone(link_overlay("Link",0))
        with self.assertRaises(ValueError):validate_mask(256)

    def test_rim_shadow_and_diagonal_isolation(self):
        overlay=link_overlay("Link",160)
        self.assertGreater(count(overlay,CROPS[5],orange),500)
        self.assertGreater(count(overlay,CROPS[7],orange),500)
        self.assertEqual(count(overlay,CROPS[1],lambda p:p[3]>0),0)
        self.assertGreater(count(overlay,CROPS[5],lambda p:p[3]>180 and min(p[:3])>180 and max(p[:3])-min(p[:3])<35),100)
        self.assertGreater(count(overlay,CROPS[5],lambda p:0<p[3]<180 and max(p[:3])<15),20)
        self.assertGreater(count(overlay,CROPS[5],lambda p:p[3]>180 and max(p[:3])<20),20)

    def test_on_top_and_cache(self):
        art=Image.new("RGBA",(704,1024),"blue")
        frame=Image.new("RGBA",art.size)
        p=Placement(full_canvas=True)
        args=(art,None,frame,"OfGradientLink",p,p,True,True,None,None,None,1,1,None,1,1)
        result=compose(*args)
        self.assertGreater(count(result,CROPS[0],orange),200)
        self.assertEqual(count(result,CROPS[1],orange),0)
        self.assertEqual(result.getpixel((352,400))[:3],(0,0,255))
        cache=LayerCache()
        self.assertEqual(cache.render(art,None,*args[1:]).tobytes(),result.tobytes())
