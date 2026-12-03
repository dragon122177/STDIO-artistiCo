"""Empirical CARD_Prop face classification (not YGOPro TYPE flags).

Special summon families take priority over the generic monster fallback.
"""
import struct
from core.imaging.frames_library import KINDS

def infer_type(face,secondary):
    if secondary==2 and face in (0x0D,0x4E):
        return "Spell" if face==0x0D else "Trap"
    low=face&15
    extra=face&0x30
    family=face&7
    if low==10 and not extra:return "Token"
    if face&0x20 and low in (10,11):return "Link"
    if face==0x78:return "Fusion"
    if face&0x20:
        pendulum={4:"Synchro Pendulum",2:"Xyz Pendulum",6:"Ritual Pendulum",9:"Fusion Pendulum",1:"Effect Pendulum",8:"Effect Pendulum"}
        if low in pendulum:return pendulum[low]
    if face&0x10 and family in (6,7):return "Xyz"
    if face&0x10 and not face&8 and family in (1,2,3):return "Synchro"
    if not extra and low in (2,3):return "Fusion"
    if not extra and family in (4,5):return "Ritual"
    if face==0x9A:return "Effect Pendulum"
    if face in (0x59,0xD9):return "Normal Pendulum"
    if face==0x40:return "Normal"
    return "Effect" if secondary!=2 else None

def parse_types(props):
    if len(props)<8 or len(props)%8:raise ValueError("Invalid CARD_Prop stride.")
    found={};ambiguous=set()
    for ident,face,secondary,_ in struct.iter_unpack("<HBBI",props[8:]):
        if not ident:continue
        kind=infer_type(face,secondary)
        if ident in found and found[ident]!=kind:ambiguous.add(ident)
        found[ident]=kind
    return {i:k for i,k in found.items() if k is not None and i not in ambiguous},ambiguous

def normalized_type(value):
    if not isinstance(value,str):return ""
    key="".join(c for c in value.casefold() if c.isalnum())
    for kind in KINDS:
        if key==kind.casefold():return kind
        if kind.startswith("Pendulum") and key==kind[8:].casefold()+"pendulum":return kind
    return key

def backfill(cards,names,types,ambiguous):
    result=[];counts={"typed":0,"type_conflicts":0,"type_unmatched":0}
    for card in cards:
        c=dict(card);ident=c["cardId"];result.append(c)
        if ident in ambiguous:counts["type_conflicts"]+=1;continue
        kind=types.get(ident)
        if kind is None or ident not in names:continue
        # Refuse alternate art or uncertain identity. Names must agree;
        # a localized catalog may need data from its own language.
        if c.get("artId") not in (None,ident) or c["name"].strip().casefold()!=names[ident].strip().casefold():
            counts["type_unmatched"]+=1;continue
        existing=c.get("cardType")
        if not existing:c["cardType"]=kind;counts["typed"]+=1
        elif normalized_type(existing)!=normalized_type(kind):counts["type_conflicts"]+=1
    return result,counts
