"""Independent two-layer RGBA compositor; never writes input assets."""
from dataclasses import dataclass
from pathlib import Path
import math

SIZE=(704,1024)
try:
    from PIL import Image, ImageOps
except ImportError:
    Image=ImageOps=None

def available():
    return Image is not None

def require():
    if not available():raise RuntimeError("Pillow is required for the compositor.")

def load_image(path,frame=False):
    require()
    path=Path(path)
    if not path.is_file() or path.stat().st_size>80*1024*1024:
        raise ValueError("Image is missing or exceeds 80 MiB.")
    with Image.open(path) as src:
        if src.format not in ("PNG","JPEG","WEBP"):
            raise ValueError("Use PNG, JPEG or WebP.")
        w,h=src.size
        if max(w,h)>10000 or w*h>40_000_000:
            raise ValueError("Image exceeds the supported dimensions.")
        if frame and (src.format!="PNG" or src.size!=SIZE):
            raise ValueError("Frame must be a 704 x 1024 PNG.")
        img=ImageOps.exif_transpose(src).convert("RGBA")
        if not frame:img.thumbnail((4096,4096),Image.Resampling.LANCZOS)
        if frame and img.size!=SIZE:raise ValueError("Invalid frame orientation.")
        return img

@dataclass(frozen=True)
class Layout:
    scale:float=1.0
    x:int=0
    y:int=0
    art_opacity:float=1.0
    frame_opacity:float=1.0
    frame_above:bool=True
    cover:bool=False

def opacity(img,value):
    if value==1:return img
    result=img.copy()
    result.putalpha(img.getchannel("A").point([round(i*value) for i in range(256)]))
    return result

def composite(art=None,frame=None,layout=Layout()):
    require()
    if not all(math.isfinite(v) for v in (layout.scale,layout.x,layout.y,layout.art_opacity,layout.frame_opacity)):
        raise ValueError("Invalid layout values.")
    if not .1<=layout.scale<=4 or not -1408<=layout.x<=1408 or not -2048<=layout.y<=2048 or not 0<=layout.art_opacity<=1 or not 0<=layout.frame_opacity<=1:
        raise ValueError("Layout out of range.")
    base=Image.new("RGBA",SIZE)
    layer=Image.new("RGBA",SIZE)
    if art is not None:
        art=art.convert("RGBA")
        w,h=art.size
        ratios=(SIZE[0]/w,SIZE[1]/h)
        factor=(max(ratios) if layout.cover else min(ratios))*layout.scale
        tw,th=max(1,round(w*factor)),max(1,round(h*factor))
        # Transform directly into the fixed canvas: extreme aspect ratios cannot
        # create enormous resized buffers. Map output coordinates to source.
        left=(SIZE[0]-tw)//2+round(layout.x)
        top=(SIZE[1]-th)//2+round(layout.y)
        if (tw,th)==(w,h):
            # Integer translation needs no interpolation. Preserve RGBA exactly.
            layer.paste(art,(left,top))
        else:
            layer=art.transform(SIZE,Image.Transform.AFFINE,
                (w/tw,0,-left*w/tw,0,h/th,-top*h/th),
                resample=Image.Resampling.BICUBIC,fillcolor=(0,0,0,0))
        layer=opacity(layer,layout.art_opacity)
    if frame is not None:
        if frame.size!=SIZE:raise ValueError("Incorrect frame dimensions.")
        frame=opacity(frame.convert("RGBA"),layout.frame_opacity)
        return Image.alpha_composite(layer,frame) if layout.frame_above else Image.alpha_composite(frame,layer)
    return Image.alpha_composite(base,layer)

def export_png(image,destination):
    """Exclusive creation: never overwrite any existing file."""
    require()
    destination=Path(destination)
    if destination.suffix.lower()!=".png" or image.size!=SIZE:
        raise ValueError("Export must be a 704 x 1024 PNG.")
    # Create only after validation; remove only the file we created if encoding fails.
    with destination.open("xb") as stream:
        try:image.convert("RGBA").save(stream,format="PNG")
        except BaseException:
            stream.close()
            destination.unlink(missing_ok=True)
            raise
