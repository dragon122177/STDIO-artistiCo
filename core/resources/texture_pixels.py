"""Texture pixel conversion with a bounded, independent BC7 fallback."""
from PIL import Image

def decode_pixels(texture):
    try:
        image=texture.image.convert("RGBA")
    except Exception as primary:
        fmt=getattr(texture,"m_TextureFormat",None)
        if fmt!=25:
            raise ValueError(f"Texture format {fmt}: {type(primary).__name__}: {primary}") from primary
        try:
            image=decode_bc7(texture)
        except Exception as fallback:
            raise ValueError(f"BC7: primary {type(primary).__name__}: {primary}; fallback {type(fallback).__name__}: {fallback}") from fallback
    return image

def decode_bc7(texture):
    import texture2ddecoder
    width,height=int(texture.m_Width),int(texture.m_Height)
    if not 0<width<=8192 or not 0<height<=8192 or width*height>32_000_000:
        raise ValueError("Unsupported texture dimensions.")
    if getattr(texture,"m_PlatformBlob",None):raise ValueError("Platform-specific texture layout.")
    platform=getattr(getattr(texture,"object_reader",None),"platform",0)
    if int(platform) not in (0,5,19,-2):raise ValueError("Unsupported BC7 platform.")
    required=((width+3)//4)*((height+3)//4)*16
    raw=bytes(texture.get_image_data())
    if len(raw)<required:raise ValueError("Truncated BC7 image data.")
    pixels=texture2ddecoder.decode_bc7(raw[:required],width,height)
    return Image.frombytes("RGBA",(width,height),pixels,"raw","BGRA").transpose(Image.Transpose.FLIP_TOP_BOTTOM)
