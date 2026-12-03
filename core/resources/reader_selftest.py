"""Original generated UnityFS reader fixture; no game data or external download."""
import struct,tempfile
from pathlib import Path

ENGINE="2020.3.48f1"
CAB="CAB-vh-reader-fixture"

def defaults(node):
    typ=node.m_Type
    if typ=="string":return ""
    if typ=="TypelessData":return b""
    if typ=="bool":return False
    if typ=="pair":return tuple(defaults(c) for c in node.m_Children)
    if node.m_Children and node.m_Children[0].m_Type=="Array":return []
    if node.m_Children:return {c.m_Name:defaults(c) for c in node.m_Children}
    return 0

def bc7_block():
    bits=1<<6;pos=7
    for value in (127,127,0,0,0,0,127,127):
        bits|=value<<pos;pos+=7
    bits|=3<<pos
    return bits.to_bytes(16,"little")

def serialized_texture(fmt,pixels,streamed):
    from UnityPy.helpers.Tpk import get_typetree_node
    from UnityPy.helpers.UnityVersion import UnityVersion
    from UnityPy.helpers.TypeTreeHelper import write_typetree
    from UnityPy.streams.EndianBinaryWriter import EndianBinaryWriter
    node=get_typetree_node(28,UnityVersion.from_str(ENGINE))
    data=defaults(node)
    data.update(m_Name="15287",m_Width=4,m_Height=4,m_TextureFormat=fmt,m_CompleteImageSize=len(pixels),m_MipCount=1,m_ImageCount=1,m_TextureDimension=2)
    data["image data"]=b"" if streamed else pixels
    if "m_StreamData" in data and streamed:
        data["m_StreamData"].update(offset=0,size=len(pixels),path="archive:/"+CAB+"/"+CAB+".resS")
    elif streamed:raise AssertionError("Fixture requires a streaming field.")
    writer=EndianBinaryWriter(endian="<")
    write_typetree(data,node,writer)
    obj=writer.bytes
    meta=ENGINE.encode()+b"\0"+struct.pack("<i?i",19,False,1)
    meta+=struct.pack("<i?h",28,False,-1)+bytes(16)
    meta+=struct.pack("<i",1)
    meta+=bytes((-(20+len(meta)))%4)
    meta+=struct.pack("<qIIi",1,0,len(obj),0)
    meta+=struct.pack("<ii",0,0)+b"\0"
    offset=(20+len(meta)+15)&~15
    return struct.pack(">IIII",len(meta),offset+len(obj),17,offset)+bytes(4)+meta+bytes(offset-20-len(meta))+obj

def bundle_bytes(fmt,pixels,streamed):
    asset=serialized_texture(fmt,pixels,streamed)
    parts=[(CAB,asset,4)]
    if streamed:parts.append((CAB+".resS",pixels,0))
    body=b"".join(p[1] for p in parts)
    info=bytes(16)+struct.pack(">iIIHi",1,len(body),len(body),0,len(parts))
    offset=0
    for name,data,flags in parts:
        info+=struct.pack(">qqI",offset,len(data),flags)+name.encode()+b"\0"
        offset+=len(data)
    header=b"UnityFS\0"+struct.pack(">I",6)+b"5.x.x\0"+ENGINE.encode()+b"\0"
    header+=struct.pack(">qIII",len(header)+20+len(info)+len(body),len(info),len(info),64)
    return header+info+body

def check_reader():
    from core.resources.asset_reader import inspect,decode
    from core.resources.thumbnails import selected_card_image
    from core.resources.texture_pixels import decode_bc7
    from types import SimpleNamespace
    block=bc7_block()
    direct=decode_bc7(SimpleNamespace(m_Width=4,m_Height=4,m_PlatformBlob=None,get_image_data=lambda:block))
    assert direct.getpixel((0,0))[0]>=250 and direct.getpixel((0,0))[3]>=250,"Native BC7 decode failed."
    with tempfile.TemporaryDirectory() as temp:
        root=Path(temp);path=root/"ca"/"cae1e01a";path.parent.mkdir()
        row={"id":"15287","bundle":path.name,"card":{"artId":15287,"catalogMethod":"direct_path"},"package":None}
        for fmt,pixels,streamed in ((4,bytes((255,0,0,255))*16,False),(25,block,True)):
            raw=bundle_bytes(fmt,pixels,streamed)
            path.write_bytes(raw)
            items=inspect(path)
            assert len(items)==1 and items[0]["name"]=="15287"
            image=decode(path,items[0])
            assert image.size==(4,4)
            pixel=image.getpixel((0,0))
            assert pixel[0]>=250 and pixel[1]<=5 and pixel[2]<=5 and pixel[3]>=250,(fmt,pixel)
            assert selected_card_image(None,row,[root]).tobytes()==image.tobytes()
            assert path.read_bytes()==raw,"Preview modified source."
    print("UnityFS reader acceptance PASS: stripped type trees, inline RGBA, streamed BC7, exact card preview and unchanged source.")

if __name__=="__main__":check_reader()
