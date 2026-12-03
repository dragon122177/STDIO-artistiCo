"""Experimental native-size bundle replacement; exports only a verified ZIP copy."""
import hashlib, io, zipfile
from pathlib import Path
from core.resources.asset_reader import LIMIT, IDENT
from core.catalog.library import safe_output

def snapshot(path):
    with Path(path).open("rb") as stream:
        raw=stream.read(LIMIT+1)
    if len(raw)>LIMIT or not raw.startswith(b"UnityFS\0"):
        raise ValueError("Unsupported or oversized UnityFS source.")
    return raw

def digest(raw):
    return hashlib.sha256(raw).hexdigest()

def identity(obj):
    return (str(obj.assets_file.name),int(obj.path_id),str(obj.type.name))

def inventory(env,excluded):
    result={}
    for obj in env.objects:
        key=identity(obj)
        if key in result or len(result)>=100000:
            raise ValueError("Ambiguous or oversized object inventory.")
        if key!=excluded:
            result[key]=digest(obj.get_raw_data())
    return result

def target(env,selection):
    for index,obj in enumerate(env.objects):
        if index!=selection["index"]:continue
        if obj.type.name!="Texture2D" or str(obj.path_id)!=selection["path_id"]:
            raise ValueError("Selected texture identity changed.")
        tex=obj.read()
        if (str(tex.m_Name)[:200],int(tex.m_Width),int(tex.m_Height))!=(selection["name"],selection["width"],selection["height"]):
            raise ValueError("Texture metadata changed.")
        return obj,tex
    raise ValueError("Texture not found.")

def replacement_image(path,size):
    from PIL import Image,ImageOps
    path=Path(path)
    if not path.is_file() or path.stat().st_size>80*1024**2:raise ValueError("Replacement exceeds 80 MiB.")
    with Image.open(path) as im:
        if im.format not in ("PNG","JPEG","WEBP") or im.width*im.height>32_000_000 or max(im.size)>8192:
            raise ValueError("Unsupported image.")
        result=ImageOps.exif_transpose(im).convert("RGBA")
        if result.size!=size:raise ValueError("Replacement must match the exact native texture dimensions: "+str(size))
        return result

def build_copy(raw,selection,image,load=None,rgba_format=None,overframe=False):
    if load is None:
        import UnityPy
        from UnityPy.enums import TextureFormat
        load=UnityPy.load
        rgba_format=TextureFormat.RGBA32
    env=load(raw)
    obj,tex=target(env,selection)
    key=identity(obj)
    if image.size!=((704,1024) if overframe else (tex.m_Width,tex.m_Height)):raise ValueError("Unexpected replacement dimensions.")
    if overframe and getattr(tex,"m_TextureDimension",2)!=2:raise ValueError("Expected ordinary 2D texture.")
    if overframe and getattr(tex,"m_StreamingMipmaps",False):raise ValueError("Streaming texture resize is not supported.")
    mips=getattr(tex,"m_MipCount",None)
    if type(mips) is not int or not 1<=mips<=16 or getattr(tex,"m_ImageCount",1)!=1:
        raise ValueError("Unsupported texture layout.")
    if getattr(tex,"m_MipsStripped",0) or getattr(tex,"m_PlatformBlob",None):
        raise ValueError("Platform-specific or stripped texture is not supported.")
    prior=inventory(env,key)
    # Use a lossless format and preserve the original mip count when supported.
    tex.set_image(image,target_format=rgba_format,mipmap_count=mips)
    if tex.m_MipCount!=mips:raise ValueError("Encoder could not preserve mip count.")
    tex.save()
    result=env.file.save(packer="none")
    if not isinstance(result,bytes) or len(result)>LIMIT or not result.startswith(b"UnityFS\0"):
        raise ValueError("Invalid reconstructed bundle.")
    check=load(result)
    matches=[o for o in check.objects if identity(o)==key]
    if len(matches)!=1 or inventory(check,key)!=prior:raise ValueError("Other serialized objects changed.")
    decoded=matches[0].read()
    if decoded.m_Name!=tex.m_Name or decoded.m_MipCount!=mips or int(decoded.m_TextureFormat)!=int(rgba_format):
        raise ValueError("Reconstructed texture metadata differs.")
    actual=decoded.image.convert("RGBA")
    if actual.size!=image.size or actual.tobytes()!=image.convert("RGBA").tobytes():
        raise ValueError("Reopened texture pixels differ from replacement.")
    return result

def export_copy(source,selection,replacement,destination,expected_hash,blocked=()):
    image=replacement_image(replacement,(selection["width"],selection["height"]))
    return export_image_copy(source,selection,image,destination,expected_hash,blocked)

def export_image_copy(source,selection,image,destination,expected_hash,blocked=()):
    source=Path(source).resolve(strict=True)
    ident=source.name.lower()
    if not IDENT.fullmatch(ident):raise ValueError("Invalid resource filename.")
    dest=Path(destination).resolve()
    if dest.suffix.lower()!=".zip" or any(dest==Path(p).resolve() or Path(p).resolve() in dest.parents for p in blocked):
        raise ValueError("Export outside resource and application folders.")
    raw=snapshot(source)
    if digest(raw)!=expected_hash:raise ValueError("Source changed; reload the bundle first.")
    result=build_copy(raw,selection,image)
    if digest(snapshot(source))!=expected_hash:raise ValueError("Source changed during export.")
    def write(stream):
        with zipfile.ZipFile(stream,"w",zipfile.ZIP_DEFLATED) as z:
            z.writestr(ident[:2]+"/"+ident,result)
    safe_output(dest,write)
    return dest
