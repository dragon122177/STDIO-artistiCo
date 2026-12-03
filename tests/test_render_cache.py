import unittest
from PIL import Image
from core.imaging.art_stage import Placement,compose
from core.imaging.subject_mask import masked
from core.imaging.render_cache import LayerCache

class CacheTests(unittest.TestCase):
    def setUp(self):
        self.cache=LayerCache()
        self.art=Image.new("RGBA",(42,66),(22,99,150,180))
        self.mask=Image.new("L",self.art.size,200)
        self.bg=Image.new("RGBA",(80,60),"blue")
        self.frame=Image.new("RGBA",(704,1024),(180,100,50,140))
        self.tex=Image.new("RGBA",(34,24),(50,80,100,128))
    def args(self,**kw):
        a=dict(subject=self.art,mask=self.mask,background=self.bg,frame=self.frame,style="Effect",subject_pos=Placement(),background_pos=Placement(),front=True,lore_top=True,lore_color="#aaccbb",lore_texture=self.tex,frame_texture=self.tex,lore_strength=.5,frame_alpha=.7,frame_color="#446699",frame_strength=.7)
        a.update(kw);return a
    def check_pixels(self,**kw):
        a=self.args(**kw)
        cached=self.cache.render(**a)
        mask=a.pop("mask");a["subject"]=masked(a["subject"],mask)
        self.assertEqual(cached.tobytes(),compose(**a).tobytes())
        return cached
    def test_unchanged_and_drag(self):
        first=self.check_pixels()
        misses=self.cache.misses
        self.assertIs(first,self.check_pixels())
        self.assertEqual(self.cache.misses,misses)
        frame=self.cache.entries["frame"].value;bg=self.cache.entries["background"].value;mask=self.cache.entries["mask"].value
        self.check_pixels(subject_pos=Placement(x=15,y=-12))
        self.assertIs(self.cache.entries["frame"].value,frame)
        self.assertIs(self.cache.entries["background"].value,bg)
        self.assertIs(self.cache.entries["mask"].value,mask)
        self.assertEqual(self.cache.misses,misses+2)
    def test_invalidation(self):
        for options in ({"front":False},{"lore_top":False},{"frame":None},{"frame_color":"#ff8800"},{"mask":Image.new("L",self.art.size,0)},{"background_pos":Placement(rotation=90)},{"subject_pos":Placement(mirror=True,rotation=270)}):
            self.check_pixels(**options)
        for i in range(10):self.check_pixels(subject_pos=Placement(x=i*4))
        self.assertEqual(len(self.cache.entries),6)
        self.cache.clear();self.assertFalse(self.cache.entries)
    def test_preview_resize(self):
        image=self.check_pixels()
        a=self.cache.preview(image,(70,100))
        self.assertIs(a,self.cache.preview(image,(70,100)))
        self.assertEqual(self.cache.preview(image,(72,102)).size,(72,102))
        self.assertEqual(len(self.cache.entries),8)

    def test_link_overlay_independent_from_material_and_placement(self):
        original=self.check_pixels(style="Link",link_mask=160)
        marker_entry=self.cache.entries["markers"]
        frame_entry=self.cache.entries["frame"]
        self.assertIs(original,self.check_pixels(style="Link",link_mask=160))
        self.check_pixels(style="Link",link_mask=160,frame_color="#ff8800")
        self.assertIs(self.cache.entries["markers"],marker_entry)
        self.assertIsNot(self.cache.entries["frame"],frame_entry)
        self.check_pixels(style="Link",link_mask=160,subject_pos=Placement(x=20))
        self.assertIs(self.cache.entries["markers"],marker_entry)
        self.check_pixels(style="Link",link_mask=64)
        self.assertIsNot(self.cache.entries["markers"],marker_entry)
        self.check_pixels(style="Effect",link_mask=64)
        self.assertNotIn("markers",self.cache.entries)

    def test_link_template_stamp_invalidates_marker_cache(self):
        from unittest.mock import patch
        self.check_pixels(style="Link",link_mask=1)
        old=self.cache.entries["markers"]
        from core.imaging.link_geometry import template_stamp
        stamp=template_stamp()
        with patch("core.imaging.link_geometry.template_stamp",return_value=(stamp[0],stamp[1],stamp[2]+1)):
            self.check_pixels(style="Link",link_mask=1)
        self.assertIsNot(self.cache.entries["markers"],old)
