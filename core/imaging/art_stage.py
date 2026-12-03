"""Layered card studio: independent geometry, finish masks and project storage."""
from dataclasses import dataclass, asdict
from pathlib import Path
import io,json,math,zipfile
from core.imaging.compositor import SIZE, require, opacity
from core.catalog.library import archive_entries, png, safe_output, card_meta, read_overframes
from core.imaging.link_markers import link_overlay,validate_mask

@dataclass(frozen=True)
class Placement:
    scale:float=1
    x:int=0
    y:int=0
    fill:bool=True
    alpha:float=1
    rotation:int=0
    mirror:bool=False
    full_canvas:bool=False

def art_window(frame):
    if frame is None:return (0,0,*SIZE)
    # All supplied frames have their central transparent art aperture in this area.
    alpha=frame.getchannel("A").crop((30,135,674,780))
    bounds=alpha.point(lambda a:255 if a<32 else 0).getbbox()
    if not bounds:return (88,190,616,718)
    x,y,r,b=bounds
    if r-x<200 or b-y<200:return (88,190,616,718)
    return (x+30,y+135,r+30,b+135)

def lore_window(style):
    # Interior-only rectangle; keep the printed borders and pendulum scales intact.
    return (55,824,649,958) if "Pendulum" in style else (55,772,649,958)

def place(image,box,p,clip=False):
    from PIL import Image
    require()
    if not all(math.isfinite(v) for v in (p.scale,p.x,p.y,p.alpha)) or not .1<=p.scale<=4 or not 0<=p.alpha<=1 or abs(p.x)>1408 or abs(p.y)>2048:
        raise ValueError("Invalid layer placement.")
    out=Image.new("RGBA",SIZE)
    if image is None:return out
    if image.mode!="RGBA":image=image.convert("RGBA")
    if type(p.rotation) is not int or p.rotation not in (0,90,180,270) or type(p.mirror) is not bool:
        raise ValueError("Invalid layer orientation.")
    if p.mirror:image=image.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
    if p.rotation:image=image.rotate(p.rotation,expand=True)
    if type(p.full_canvas) is not bool:raise ValueError("Invalid canvas mode.")
    if p.full_canvas:box=(0,0,*SIZE)
    w,h=image.size;l,t,r,b=box
    factor=(max if p.fill else min)((r-l)/w,(b-t)/h)*p.scale
    tw,th=max(1,round(w*factor)),max(1,round(h*factor))
    x=round((l+r-tw)/2+p.x);y=round((t+b-th)/2+p.y)
    if (tw,th)==(w,h):out.paste(image,(x,y))
    else:out=image.transform(SIZE,Image.Transform.AFFINE,(w/tw,0,-x*w/tw,0,h/th,-y*h/th),resample=Image.Resampling.BICUBIC,fillcolor=(0,0,0,0))
    if clip:
        region=out.crop(box);out=Image.new("RGBA",SIZE);out.paste(region,(l,t))
    return opacity(out,p.alpha)

def finish(original,tint=None,texture=None,strength=1):
    from PIL import Image,ImageOps,ImageChops,ImageColor
    if not 0<=strength<=1:raise ValueError("Invalid finish strength.")
    rgb=original.convert("RGB")
    target=rgb
    if tint:
        color=ImageColor.getrgb(tint)
        if len(color)!=3:raise ValueError("Expected RGB color.")
        # Retain the luminance variation of the original material.
        gray=ImageOps.grayscale(rgb)
        target=ImageOps.colorize(gray,tuple(round(v*.25) for v in color),tuple(min(255,round(v*1.15+25)) for v in color))
    if texture is not None:
        tex=ImageOps.fit(texture.convert("RGBA"),original.size,method=Image.Resampling.LANCZOS)
        mixed=Image.blend(target,ImageChops.multiply(target,tex.convert("RGB")),.55)
        target=Image.composite(mixed,target,tex.getchannel("A"))
    result=Image.blend(rgb,target,strength).convert("RGBA")
    result.putalpha(original.getchannel("A"))
    return result

def frame_parts(frame,style,front,lore_top,lore_color,lore_texture,frame_texture,lore_strength,frame_alpha,frame_color,frame_strength):
    from PIL import Image
    if frame is None:return None,None
    lorebox=lore_window(style)
    material=finish(frame,tint=frame_color,texture=frame_texture,strength=frame_strength) if frame_texture is not None or frame_color else frame.copy()
    lore=finish(frame.crop(lorebox),lore_color,lore_texture,lore_strength)
    overlay=None
    if lore_top and front:
        material.paste((0,0,0,0),lorebox)
        overlay=Image.new("RGBA",SIZE)
        overlay.paste(opacity(lore,frame_alpha),lorebox[:2])
    else:material.paste(lore,lorebox[:2])
    return opacity(material,frame_alpha),overlay

def join_layers(base,person,material,overlay,front,markers=None):
    from PIL import Image
    if material is None:result=Image.alpha_composite(base,person)
    elif front:result=Image.alpha_composite(Image.alpha_composite(base,material),person)
    else:result=Image.alpha_composite(Image.alpha_composite(base,person),material)
    if overlay is not None:result=Image.alpha_composite(result,overlay)
    return Image.alpha_composite(result,markers) if markers is not None else result

def compose(subject=None,background=None,frame=None,style="",subject_pos=Placement(),background_pos=Placement(),front=True,lore_top=True,lore_color=None,lore_texture=None,frame_texture=None,lore_strength=1,frame_alpha=1,frame_color=None,frame_strength=1,link_mask=0):
    require()
    validate_mask(link_mask)
    if frame is not None and frame.size!=SIZE:raise ValueError("Frame dimensions must be 704 × 1024.")
    if not 0<=frame_alpha<=1 or not 0<=frame_strength<=1:raise ValueError("Invalid frame finish.")
    hole=art_window(frame)
    base=place(background,hole,background_pos,True)
    person=place(subject,hole,subject_pos,not front and frame is not None)
    material,overlay=frame_parts(frame,style,front,lore_top,lore_color,lore_texture,frame_texture,lore_strength,frame_alpha,frame_color,frame_strength)
    return join_layers(base,person,material,overlay,front,link_overlay(style,link_mask) if frame is not None else None)

LAYERS=("subject","background","frame","lore_texture","frame_texture","subject_mask","original")
def save_project(path,settings,layers):
    path=Path(path)
    if path.suffix.lower()!=".vhproject":raise ValueError("Use .vhproject.")
    metadata={"format":"VHStudioArt","version":1,"settings":settings,"layers":[]}
    def write(stream):
        with zipfile.ZipFile(stream,"w",zipfile.ZIP_DEFLATED) as z:
            for name in LAYERS:
                image=layers.get(name)
                if image is None:continue
                data=io.BytesIO();image.save(data,format="PNG")
                if data.tell()>80*1024**2:raise ValueError("Project image exceeds limit.")
                z.writestr(name+".png",data.getvalue());metadata["layers"].append(name)
            z.writestr("project.json",json.dumps(metadata,ensure_ascii=False,indent=2))
    safe_output(path,write)

def read_project(path):
    from PIL import Image
    with zipfile.ZipFile(path) as z:
        entries=archive_entries(z)
        if "project.json" not in entries or entries["project.json"].file_size>1024**2:raise ValueError("Invalid project metadata.")
        data=json.loads(z.read("project.json"))
        if data.get("format")!="VHStudioArt" or data.get("version")!=1 or not isinstance(data.get("settings"),dict):raise ValueError("Unsupported project.")
        names=data.get("layers")
        if not isinstance(names,list) or len(names)!=len(set(names)) or not set(names)<=set(LAYERS):raise ValueError("Invalid project layers.")
        layers={}
        for name in names:
            raw=png(z,entries,name+".png",name=="frame")
            with Image.open(io.BytesIO(raw)) as im:layers[name]=im.convert("L" if name=="subject_mask" else "RGBA")
        return data["settings"],layers

def legacy_layers(path,card_id):
    from PIL import Image,ImageChops
    manifest=read_overframes(path,verify=False)
    row=next((c for c in manifest["cards"] if card_meta(c)["cardId"]==card_id),None)
    if row is None:raise ValueError("Card not found.")
    if not row.get("hasEditLayer"):return None
    edit=row["editLayer"]
    with zipfile.ZipFile(path) as z:
        entries=archive_entries(z)
        images={}
        for key in ("subjectPng","subjectMaskPng","backgroundPng"):
            if edit.get(key):
                with Image.open(io.BytesIO(png(z,entries,edit[key]))) as im:
                    images[key]=im.convert("L" if key=="subjectMaskPng" else "RGBA")
        subject=images.get("subjectPng")
        if subject is None:return None
        mask=images.get("subjectMaskPng")
        if mask is not None:
            if mask.size!=subject.size:raise ValueError("Subject mask dimensions differ.")
            # Retain the original image and mask separately.
        return {"style":edit.get("frameStyle",""),"subject":subject,"mask":mask,"background":images.get("backgroundPng"),
            "subject_pos":Placement(float(edit.get("subjectScale",1)),round(edit.get("subjectOffsetX",0)),round(edit.get("subjectOffsetY",0))),
            "background_pos":Placement(float(edit.get("backgroundScale",1)),round(edit.get("backgroundOffsetX",0)),round(edit.get("backgroundOffsetY",0)))}
