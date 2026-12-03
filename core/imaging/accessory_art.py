"""Native-size accessory image compositor. Original images are never changed."""
from dataclasses import dataclass
import math

@dataclass(frozen=True)
class Adjust:
    fit:str="fill"
    scale:float=1
    x:float=0
    y:float=0
    rotation:int=0
    mirror:bool=False
    keep_alpha:bool=False

def render(original,art,options=Adjust()):
    from PIL import Image,ImageOps,ImageChops
    w,h=original.size
    if not 1<=w<=8192 or not 1<=h<=8192 or w*h>32_000_000:
        raise ValueError("Unsupported texture dimensions.")
    if options.fit not in ("fit","fill","stretch") or options.rotation not in (0,90,180,270):
        raise ValueError("Unsupported fit or rotation.")
    if not all(math.isfinite(v) for v in (options.scale,options.x,options.y)) or not .1<=options.scale<=4 or abs(options.x)>1 or abs(options.y)>1:
        raise ValueError("Invalid placement.")
    art=art.convert("RGBA")
    if options.mirror:art=ImageOps.mirror(art)
    if options.rotation:art=art.rotate(options.rotation,expand=True)
    aw,ah=art.size
    if options.fit=="stretch":tw,th=w*options.scale,h*options.scale
    else:
        factor=(min if options.fit=="fit" else max)(w/aw,h/ah)*options.scale
        tw,th=aw*factor,ah*factor
    tw,th=max(1,round(tw)),max(1,round(th))
    left=round((w-tw)/2+options.x*w);top=round((h-th)/2+options.y*h)
    if (tw,th)==art.size:
        output=Image.new("RGBA",(w,h));output.paste(art,(left,top))
    else:
        output=art.transform((w,h),Image.Transform.AFFINE,(aw/tw,0,-left*aw/tw,0,ah/th,-top*ah/th),resample=Image.Resampling.BICUBIC,fillcolor=(0,0,0,0))
    if options.keep_alpha:
        output.putalpha(ImageChops.multiply(output.getchannel("A"),original.convert("RGBA").getchannel("A")))
    return output

def preview(original,art,options):
    from PIL import Image
    base=original.copy();base.thumbnail((560,460),Image.Resampling.LANCZOS)
    return render(base,art,options)
