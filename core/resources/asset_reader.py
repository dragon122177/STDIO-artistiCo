"""Read-only local bundle lookup and texture inspection."""
from pathlib import Path
import re,os,json
from core.catalog.library import save_json

LIMIT=256*1024**2
IDENT=re.compile(r"[0-9a-f]{8}")
def config_path():
    return Path(os.environ.get("LOCALAPPDATA") or Path.home()/".local/share")/"VHStudioArt"/"resource-roots.json"
def roots():
    try:
        data=json.loads(config_path().read_text(encoding="utf-8"))
        return [Path(p) for p in data if isinstance(p,str)]
    except (OSError,ValueError,TypeError):return []
def set_roots(primary,secondary=None):
    paths=[Path(p).resolve(strict=True) for p in (primary,secondary) if p]
    for p in paths:
        if not p.is_dir():raise ValueError("Select a resource directory.")
        if not any(x.is_dir() and re.fullmatch("[0-9a-fA-F]{2}",x.name) for x in p.iterdir()):
            raise ValueError("Expected two-character bundle directories.")
    save_json(config_path(),[str(p) for p in paths])
    return paths
def locate(identifier,locations):
    identifier=identifier.lower()
    if not IDENT.fullmatch(identifier):raise ValueError("Invalid bundle identity.")
    for root in locations:
        root=Path(root).resolve()
        p=root/identifier[:2]/identifier
        if p.is_file():
            real=p.resolve()
            if root not in real.parents:raise ValueError("Resource path escapes selected root.")
            if not 8<=real.stat().st_size<=LIMIT:raise ValueError("Resource exceeds supported size.")
            with real.open("rb") as f:
                if f.read(8)!=b"UnityFS\0":raise ValueError("Unsupported bundle header.")
            return real
    raise FileNotFoundError("Bundle not found: "+identifier)
def reader(path):
    try:import UnityPy
    except ImportError as exc:raise RuntimeError("Unity texture reader unavailable; repair or update VH Studio Art.") from exc
    # Load bytes rather than asking the reader to discover neighboring files.
    return UnityPy.load(Path(path).read_bytes())
def inspect(path,loader=reader):
    env=loader(path)
    result=[]
    for index,obj in enumerate(env.objects):
        if obj.type.name!="Texture2D":continue
        if len(result)>=128:raise ValueError("Too many textures.")
        data=obj.read()
        width,height=int(data.m_Width),int(data.m_Height)
        if not 0<width<=8192 or not 0<height<=8192 or width*height>32_000_000:continue
        result.append({"index":index,"path_id":str(obj.path_id),"name":str(data.m_Name)[:200],"width":width,"height":height})
    if not result:raise ValueError("No supported Texture2D objects.")
    return result
def decode(path,selection,loader=reader):
    env=loader(path)
    for index,obj in enumerate(env.objects):
        if index!=selection["index"]:continue
        if obj.type.name!="Texture2D" or str(obj.path_id)!=selection["path_id"]:raise ValueError("Texture identity changed.")
        data=obj.read()
        if (str(data.m_Name)[:200],int(data.m_Width),int(data.m_Height))!=(selection["name"],selection["width"],selection["height"]):raise ValueError("Texture metadata changed.")
        if not 0<data.m_Width<=8192 or not 0<data.m_Height<=8192 or data.m_Width*data.m_Height>32_000_000:raise ValueError("Texture too large.")
        from core.resources.texture_pixels import decode_pixels
        im=decode_pixels(data)
        if im.size!=(selection["width"],selection["height"]):raise ValueError("Decoded dimensions differ.")
        return im
    raise ValueError("Texture no longer exists.")
