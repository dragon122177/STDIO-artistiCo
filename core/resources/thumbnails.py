"""Bounded thumbnail generation; no ambiguous live texture selection."""
import hashlib,os,tempfile
from pathlib import Path
from core.resources.asset_reader import locate,inspect,decode
from core.catalog.library import load_applied
from core.overframes.registration import art_identity

def thumbnail(lib,row,locations):
    from PIL import Image
    if row.get("package"):
        source=lib.package_path(row["package"])
        token="package:"+row["id"]+":"+row["package"]["sha256"]
    else:
        source=locate(row["bundle"],locations)
        token="live:"+str(source)+":"+str(row.get("card",{}).get("artId"))
    info=source.stat()
    key=hashlib.sha256((token+f":{info.st_size}:{info.st_mtime_ns}:v1").encode()).hexdigest()
    cache=lib.root/"thumbnails";cache.mkdir(parents=True,exist_ok=True)
    dest=cache/(key+".png")
    if dest.exists():
        try:
            with Image.open(dest) as im:
                if im.width<=128 and im.height<=160:return im.convert("RGBA")
        except OSError:pass
    if row.get("package"):image=load_applied(source,int(row["id"]))
    else:
        choices=inspect(source)
        art=(row.get("card") or {}).get("artId")
        if art is not None:choices=[s for s in choices if s["name"].strip()==str(art)]
        if len(choices)!=1:raise ValueError("Select texture manually; no unique thumbnail.")
        image=decode(source,choices[0])
    image.thumbnail((128,160),Image.Resampling.LANCZOS)
    after=source.stat()
    if (info.st_size,info.st_mtime_ns)!=(after.st_size,after.st_mtime_ns):raise ValueError("Resource changed during preview.")
    fd,temp=tempfile.mkstemp(dir=cache,suffix=".tmp");os.close(fd)
    try:image.save(temp,format="PNG");os.replace(temp,dest)
    finally:Path(temp).unlink(missing_ok=True)
    return image

def page_thumbnails(lib,rows,locations):
    result=[]
    for row in rows[:24]:
        try:result.append((row,thumbnail(lib,row,locations),None))
        except Exception as e:result.append((row,None,str(e)))
    return result
