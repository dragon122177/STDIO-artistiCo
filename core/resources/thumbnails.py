"""Bounded thumbnail generation; no ambiguous live texture selection."""
import hashlib,os,tempfile
from pathlib import Path
from core.resources.asset_reader import locate,inspect,decode,reader
from core.catalog.library import load_applied
from core.overframes.registration import art_identity

def selected_card_image(lib,row,locations):
    """Full-resolution preview; refuse ambiguous textures and changed sources."""
    if row.get("package"):
        return load_applied(lib.package_path(row["package"]),int(row["id"]))
    source=locate(row["bundle"],locations)
    before=source.stat()
    loader=reader
    if (row.get("card") or {}).get("catalogMethod")=="direct_path":
        from core.catalog.game_catalog import illustration_ids
        environment=reader(source)
        if (row["card"].get("artId") not in illustration_ids(environment)):
            raise ValueError("Candidate is not a verified illustration.")
        loader=lambda _:environment
    choices=inspect(source,loader=loader)
    art=(row.get("card") or {}).get("artId")
    if art is not None:
        matches=[]
        for item in choices:
            try:
                if art_identity(item["name"])==art:matches.append(item)
            except ValueError:continue
        choices=matches
    if len(choices)!=1:raise ValueError("Select texture manually; no unique illustration.")
    image=decode(source,choices[0],loader=loader)
    after=source.stat()
    if (before.st_size,before.st_mtime_ns)!=(after.st_size,after.st_mtime_ns):
        raise ValueError("Resource changed during preview.")
    return image

def thumbnail(lib,row,locations):
    from PIL import Image
    if row.get("package"):
        source=lib.package_path(row["package"])
        token="package:"+row["id"]+":"+row["package"]["sha256"]
    else:
        source=locate(row["bundle"],locations)
        token="live:"+str(source)+":"+str((row.get("card") or {}).get("artId"))+":"+str((row.get("card") or {}).get("catalogMethod",""))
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
    elif (row.get("card") or {}).get("catalogMethod")=="direct_path":image=selected_card_image(lib,row,locations)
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
