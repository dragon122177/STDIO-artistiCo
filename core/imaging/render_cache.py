"""Single-document, bounded render cache.

Input PIL images are immutable by convention: replace the object on every edit.
Keep strong references and compare image identity (not id() or pixel equality).
No global cache, disk cache, or accumulation of slider positions.
"""
from dataclasses import dataclass
from core.imaging.compositor import SIZE
from core.imaging.art_stage import art_window,place,frame_parts,join_layers
from core.imaging.subject_mask import masked
from core.imaging.link_markers import link_overlay,validate_mask

@dataclass
class Entry:
    sources:tuple
    settings:tuple
    value:object

class LayerCache:
    def __init__(self):
        self.clear()
    def clear(self):
        self.entries={}
        self.hits=0;self.misses=0
    def get(self,name,sources,settings,build):
        previous=self.entries.get(name)
        if previous is not None and len(previous.sources)==len(sources) and all(a is b for a,b in zip(previous.sources,sources)) and previous.settings==settings:
            self.hits+=1
            return previous.value
        value=build()
        self.entries[name]=Entry(sources,settings,value)
        self.misses+=1
        return value
    def render(self,subject,mask,background,frame,style,subject_pos,background_pos,front,lore_top,lore_color,lore_texture,frame_texture,lore_strength,frame_alpha,frame_color,frame_strength,link_mask=0):
        validate_mask(link_mask)
        if frame is not None and frame.size!=SIZE:raise ValueError("Frame dimensions must be 704 × 1024.")
        if not 0<=frame_alpha<=1 or not 0<=frame_strength<=1:raise ValueError("Invalid frame finish.")
        hole=self.get("window",(frame,),(),lambda:art_window(frame))
        cutout=self.get("mask",(subject,mask),(),lambda:masked(subject,mask))
        bg=self.get("background",(background,),(hole,background_pos),lambda:place(background,hole,background_pos,True))
        clip=not front and frame is not None
        person=self.get("subject",(cutout,),(hole,subject_pos,clip),lambda:place(cutout,hole,subject_pos,clip))
        material,overlay=self.get("frame",(frame,lore_texture,frame_texture),(style,front,lore_top,lore_color,lore_strength,frame_alpha,frame_color,frame_strength),
            lambda:frame_parts(frame,style,front,lore_top,lore_color,lore_texture,frame_texture,lore_strength,frame_alpha,frame_color,frame_strength))
        if frame is not None and style in ("Link","OfGradientLink") and link_mask:
            from core.imaging.link_geometry import template_stamp
            markers=self.get("markers",(),(link_mask,template_stamp()),lambda:link_overlay(style,link_mask))
        else:
            self.entries.pop("markers",None)
            markers=None
        return self.get("result",(bg,person,material,overlay,markers),(front,),lambda:join_layers(bg,person,material,overlay,front,markers))

    def preview(self,image,size):
        from PIL import Image
        def checker():
            tile=Image.new("RGBA",(24,24),"#eee")
            tile.paste("#c9c9c9",(12,0,24,12));tile.paste("#c9c9c9",(0,12,12,24))
            # Match previous checkerboard parity and colors.
            bg=Image.new("RGBA",size)
            for y in range(0,size[1],24):
                for x in range(0,size[0],24):bg.paste(tile,(x,y))
            return bg
        bg=self.get("checker",(),size,checker)
        return self.get("preview",(image,bg),size,lambda:Image.alpha_composite(bg,image.resize(size,Image.Resampling.LANCZOS)))
