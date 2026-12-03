"""Isolated AssetsTools.NET decoder for read-only card previews."""
import json,os,subprocess,tempfile,sys
from pathlib import Path
from PIL import Image

def executable():
    root=Path(__file__).resolve().parents[2]
    # Source CI can supply an explicitly built bridge; frozen builds never use overrides.
    override=os.environ.get("VH_NATIVE_READER") if not getattr(sys,"frozen",False) else None
    return Path(override) if override else root/"native"/"VH.ResourceReader.exe"

def available():
    p=executable()
    return p.is_file() and (p.parent/"classdata.tpk").is_file()

def read_art(path,art_id):
    if art_id is not None and (type(art_id) is not int or not 1<=art_id<=65535):
        raise ValueError("Invalid art ID.")
    exe=executable()
    if not available():raise RuntimeError("Native resource reader is unavailable.")
    with tempfile.TemporaryDirectory(prefix="vh-native-") as temp:
        out=Path(temp)/"pixels.bgra"
        env=dict(os.environ)
        # PyInstaller sets DLL search paths for itself; the independent process
        # uses its own .NET runtime, shipped beside/in the native reader.
        p=subprocess.run([str(exe),str(exe.parent/"classdata.tpk"),str(Path(path).resolve(strict=True)),str(art_id) if art_id is not None else "any",str(out)],capture_output=True,text=True,encoding="utf-8",errors="replace",timeout=45,creationflags=getattr(subprocess,"CREATE_NO_WINDOW",0),env=env)
        if p.returncode:raise ValueError((p.stderr.strip() or p.stdout.strip() or "Native decoder failed.")[-1000:])
        meta=json.loads(p.stdout.strip().splitlines()[-1])
        w,h=meta["width"],meta["height"]
        if type(w) is not int or type(h) is not int or not 0<w<=8192 or not 0<h<=8192 or w*h>32_000_000:raise ValueError("Invalid native dimensions.")
        if art_id is not None and int(meta["name"])!=art_id:raise ValueError("Native texture identity mismatch.")
        if out.stat().st_size!=w*h*4:raise ValueError("Invalid native pixel length.")
        return Image.frombytes("RGBA",(w,h),out.read_bytes(),"raw","BGRA").transpose(Image.Transpose.FLIP_TOP_BOTTOM)

def check_native(fixtures):
    fixtures=Path(fixtures)
    if not available():raise RuntimeError("Native decoder missing from package.")
    for name in ("rgba.bundle","bc7.bundle"):
        path=fixtures/name
        before=path.read_bytes()
        image=read_art(path,15287)
        assert image.size==(4,4)
        r,g,b,a=image.getpixel((0,0))
        assert r>=250 and g<=5 and b<=5 and a>=250,(name,r,g,b,a)
        assert path.read_bytes()==before
    try:read_art(fixtures/"rgba.bundle",123)
    except ValueError:pass
    else:raise AssertionError("Native reader accepted wrong art ID.")
