"""Read active registration metadata and plan additive changes; no live writes."""
import hashlib, re, struct
from core.resources.asset_reader import locate,reader
from core.catalog.library import card_meta

KNOWN=("22817d01","a589d3b5")
PAIR=struct.Struct("<HH")

def unpack(payload):
    if not isinstance(payload,bytes) or len(payload)%PAIR.size or len(payload)>4*65536:
        raise ValueError("Invalid raw registration table.")
    # Raw live payload only. Never guess whether a dump wrapper is present.
    return tuple(PAIR.iter_unpack(payload))

def mapping(pairs):
    result={}
    for a,b in pairs:
        if a in result and result[a]!=b:raise ValueError("Ambiguous active art registration: "+str(a))
        result[a]=b
    return result

def read_table(path,loader=reader):
    found=[]
    for obj in loader(path).objects:
        if obj.type.name=="TextAsset":
            data=obj.read()
            if data.m_Name=="of_card_asset":
                script=data.m_Script
                if isinstance(script,str):script=script.encode("utf-8","surrogateescape")
                found.append(unpack(script))
    if len(found)!=1:raise ValueError("Expected one registration TextAsset.")
    mapping(found[0])
    return found[0]

def load_registry(locations,identifier=None):
    # Honor local precedence. Explicit ID permits newer patch layouts.
    errors=[]
    for ref in (identifier,) if identifier else KNOWN:
        try:
            path=locate(ref,locations)
            return ref,read_table(path)
        except (OSError,ValueError,RuntimeError) as e:errors.append(str(e))
    raise ValueError("Registration resource not verified. Select its current bundle ID. "+"; ".join(errors))

def art_identity(name):
    if not isinstance(name,str) or not re.fullmatch(r"[0-9]{1,5}",name.strip()):
        raise ValueError("Texture name is not a numeric art ID.")
    art=int(name)
    if not 1<=art<=65535:raise ValueError("Art ID outside uint16 range.")
    return art

def resolve_card(card,texture,registry):
    art=art_identity(texture["name"])
    previous=card.get("artId")
    if previous is not None and previous!=art:raise ValueError("Catalog art ID conflicts with the selected texture.")
    active=mapping(registry)
    base=active.get(art,art)
    if base==0:raise ValueError("Invalid active base art ID.")
    if card.get("overframeBaseId") not in (None,base):raise ValueError("Catalog base ID conflicts with the active table.")
    return card_meta({**card,"artId":art,"overframeBaseId":base}), art in active

def plan_additions(pairs,cards):
    current=mapping(pairs)
    proposed={}
    for card in cards:
        a,b=card["artId"],card["overframeBaseId"]
        if type(a) is not int or type(b) is not int or not 1<=a<=65535 or not 1<=b<=65535:
            raise ValueError("Registration IDs must fit uint16.")
        if a in proposed and proposed[a]!=b:raise ValueError("Conflicting requested art IDs.")
        proposed[a]=b
    additions=[];existing=[];conflicts=[]
    for a,b in sorted(proposed.items()):
        if a not in current:additions.append((a,b))
        elif current[a]==b:existing.append((a,b))
        else:conflicts.append((a,current[a],b))
    return {"existing":existing,"additions":additions,"conflicts":conflicts,
            "original_count":len(pairs),"source_sha256":hashlib.sha256(b"".join(PAIR.pack(*p) for p in pairs)).hexdigest()}
