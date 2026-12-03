"""Read-only local card data extraction. No settings databases or game writes."""
from pathlib import Path
import struct,zlib,re
from core.resources.asset_reader import locate,reader
from core.overframes.registration import art_identity
from core.catalog.library import save_json
from core.catalog.card_types import parse_types,backfill
from core.catalog.fast_card_index import fast_card_index

DATA_IDS={"indx":"414312b4","name":"650cbaa0","prop":"9441014c"}
ALIASES={"card_indx":"indx","card_index":"indx","card_name":"name","card_prop":"prop"}
CAP=32*1024**2
ILLUSTRATION=re.compile(r"(?:^|/)card/images/illust/(?:common|tcg)/",re.I)

def transform(raw,key):
    # Byte mask repeats after lcm(256,7); use one translation-sized block.
    pattern=bytes((((i+key+573)*key)^(i%7))&255 for i in range(1792))
    return bytes(value^pattern[i%1792] for i,value in enumerate(raw))

def inflate(raw,key):
    decoder=zlib.decompressobj()
    output=decoder.decompress(transform(raw,key),CAP+1)
    if len(output)>CAP or not decoder.eof or decoder.unused_data or decoder.unconsumed_tail:
        raise ValueError("Invalid or oversized CARD payload.")
    return output

def parse_names(index,names,props):
    if len(index)%8 or len(props)%8 or len(index)<24 or len(props)<16:
        raise ValueError("Unsupported CARD record layout.")
    offsets=[a for a,_ in struct.iter_unpack("<II",index)][1:]
    ids=[a for a,_,_,_ in struct.iter_unpack("<HBBI",props)][1:]
    # Some builds carry trailing property records; never shift alignment.
    if len(ids)<len(offsets)-1 or any(a>b or b>len(names) for a,b in zip(offsets,offsets[1:])):
        raise ValueError("CARD offsets or counts do not match.")
    pairs=[]
    for ident,start,end in zip(ids,offsets,offsets[1:]):
        if not ident or 30000<=ident<30100:continue
        name=names[start:end].decode("utf-8").rstrip("\0").strip()
        if not name:continue
        if len(name)>250 or any(ord(c)<32 for c in name):raise ValueError("Invalid card name.")
        pairs.append((ident,name))
    result={}
    for ident,name in pairs:
        if ident in result and result[ident]!=name:raise ValueError("Ambiguous card identity.")
        result[ident]=name
    if not result:raise ValueError("No usable card identities.")
    return result

def decode_card_data(payloads):
    candidates=[]
    # The XOR mask depends on the low eight key bits only.
    raw=payloads["indx"]
    for key in range(256):
        header=transform(raw[:2],key)
        if len(header)!=2 or header[0]&15!=8 or (header[0]*256+header[1])%31:continue
        try:
            props=inflate(payloads["prop"],key)
            result=(parse_names(inflate(raw,key),inflate(payloads["name"],key),props),props)
        except (ValueError,UnicodeError,zlib.error):continue
        candidates.append(result)
    if not candidates or any(r!=candidates[0] for r in candidates):raise ValueError("No unique valid CARD decoding.")
    return candidates[0]

def decode_payloads(payloads):
    return decode_card_data(payloads)[0]

def read_known_payloads(locations,overrides=None,loader=reader):
    ids={**DATA_IDS,**(overrides or {})}
    found={}
    for kind,ref in ids.items():
        path=locate(ref,locations)
        for obj in loader(path).objects:
            if obj.type.name!="TextAsset":continue
            data=obj.read()
            role=ALIASES.get(str(data.m_Name).lower())
            if role!=kind:continue
            raw=data.m_Script
            raw=raw.encode("utf-8","surrogateescape") if isinstance(raw,str) else bytes(raw)
            if not raw or len(raw)>CAP or role in found:raise ValueError("Invalid or repeated CARD TextAsset.")
            found[role]=raw
    if set(found)!=set(DATA_IDS):raise ValueError("Required CARD TextAssets not found; supply current bundle IDs.")
    return found

def discover_payloads(locations,loader=reader,progress=None):
    """Find a mutually valid CARD set in one root, refusing conflicting candidates."""
    for location in locations:
        root=Path(location).resolve(strict=True)
        found={};refs={};checked=0;visited=0
        for folder in sorted(root.iterdir()):
            if not re.fullmatch("[0-9a-f]{2}",folder.name) or folder.is_symlink() or not folder.is_dir():continue
            for p in sorted(folder.iterdir()):
                ref=p.name
                if not re.fullmatch("[0-9a-f]{8}",ref) or ref[:2]!=folder.name or p.is_symlink() or not p.is_file():continue
                visited+=1
                if progress and visited%100==0:progress("metadata",visited,len(found),0)
                if visited>200000:raise ValueError("Resource inventory exceeds limit.")
                try:
                    if not 64<=p.stat().st_size<=2*1024**2:continue
                    with p.open("rb") as stream:
                        if stream.read(8)!=b"UnityFS\0":continue
                    checked+=1
                    objects=loader(p).objects
                    local={}
                    for obj in objects:
                        if obj.type.name!="TextAsset":continue
                        data=obj.read()
                        role=ALIASES.get(str(data.m_Name).lower())
                        if role is None:continue
                        raw=data.m_Script
                        raw=raw.encode("utf-8","surrogateescape") if isinstance(raw,str) else bytes(raw)
                        if not raw or len(raw)>CAP:continue
                        local.setdefault(role,set()).add(raw)
                except Exception:continue
                if checked>60000:raise ValueError("CARD scan limit reached.")
                for role,values in local.items():
                    for value in values:
                        if role in found and found[role]!=value:
                            raise ValueError("Conflicting CARD resources in one root; supply verified bundle IDs.")
                        found[role]=value;refs.setdefault(role,ref)
        if set(found)==set(DATA_IDS):
            decode_card_data(found)
            return found,refs
    raise ValueError("No complete verified CARD set in a single root; supply current bundle IDs.")

def read_payloads(locations,overrides=None,loader=reader,progress=None):
    # Explicit overrides never silently fall back to a different set.
    try:
        payloads=read_known_payloads(locations,overrides,loader)
        decode_card_data(payloads)
        return payloads
    except (OSError,RuntimeError,ValueError):
        if overrides:raise
    return discover_payloads(locations,loader,progress=progress)[0]

def read_data(locations,overrides=None,loader=reader):
    return decode_payloads(read_payloads(locations,overrides,loader))

def illustration_ids(env):
    # Container paths are a positive type check, not merely numeric Texture2D names.
    def is_illustration(path):
        return isinstance(path,str) and bool(ILLUSTRATION.search(path.replace("\\","/"))) and "_info" not in path.lower()
    # Inspect the serialized AssetBundle container if the convenience index is
    # absent or cannot be built. Never infer a writeable identity from a bare ID.
    try:confirmed=any(is_illustration(p) for p in env.container)
    except Exception:confirmed=False
    if not confirmed:
        for obj in env.objects:
            if obj.type.name!="AssetBundle":continue
            try:
                container=obj.read().m_Container
                paths=container.keys() if isinstance(container,dict) else (entry[0] for entry in container)
                if any(is_illustration(p) for p in paths):confirmed=True;break
            except (AttributeError,TypeError,ValueError,IndexError,KeyError):continue
    if not confirmed:return set()
    result=set()
    for obj in env.objects:
        if obj.type.name!="Texture2D":continue
        try:result.add(art_identity(str(obj.read().m_Name)))
        except ValueError:continue
    return result

def scan_art(locations,names,loader=reader,include_candidates=False,progress=None):
    seen=set();inventory=[];matches={};failures=0;checked=0
    for root in locations:
        root=Path(root).resolve(strict=True)
        for folder in sorted(root.iterdir()):
            if not re.fullmatch("[0-9a-f]{2}",folder.name) or folder.is_symlink() or folder.resolve()!=folder or not folder.is_dir():continue
            for p in sorted(folder.iterdir()):
                ref=p.name
                if ref in seen or not re.fullmatch("[0-9a-f]{8}",ref) or ref[:2]!=folder.name or p.is_symlink() or not p.is_file():continue
                seen.add(ref);inventory.append(p)
                if len(seen)>200000:raise ValueError("Resource inventory exceeds limit.")
                if progress and len(seen)%100==0:progress("inventory",len(seen),0,0)
    total=len(inventory)
    if progress:progress("art",0,0,total)
    for index,p in enumerate(inventory,1):
        if progress and index%25==0:progress("art",index-1,len(matches),total)
        try:
            if not 16*1024<=p.stat().st_size<=16*1024**2:continue
            with p.open("rb") as stream:
                if stream.read(8)!=b"UnityFS\0":continue
            checked+=1
            for art in illustration_ids(loader(p))&names.keys():matches.setdefault(art,set()).add(p.name)
        except Exception:failures+=1
    if progress:progress("art",total,len(matches),total)
    cards=[{"cardId":art,"artId":art,"overframeBaseId":None,"name":names[art],"bundle":next(iter(refs)),"cardType":""} for art,refs in sorted(matches.items()) if len(refs)==1]
    report={"visited":total,"decoded_names":len(names),"matched":len(cards),"ambiguous":sum(len(r)>1 for r in matches.values()),"checked":checked,"unreadable":failures}
    if include_candidates:report["candidates"]={art:sorted(refs) for art,refs in sorted(matches.items())}
    return cards,report

def update_library(lib,locations,overrides=None,progress=None,fast=False):
    if progress:progress("metadata",0,0,0)
    names,props=decode_card_data(read_payloads(locations,overrides,progress=progress))
    types,ambiguous=parse_types(props)
    cards=[]
    if fast:
        cards,report=fast_card_index(locations,names,progress=progress)
    if not cards:
        if progress:progress("inventory",0,0,0)
        cards,report=scan_art(locations,names,progress=progress)
        report["method"]="exhaustive"
    report["unmapped"]=max(0,len(names)-len(cards)-report["ambiguous"])
    if not cards:raise ValueError("No verified illustration matches; prior catalog retained.")
    # Additive only: preserve all old rows, local registration IDs and imported names.
    db=lib.state.get("database_catalog",{})
    current={c["cardId"]:c for c in db.get("cards",[])}
    manual={c["cardId"]:c for c in lib.state["cards"]}
    used={c["bundle"]:c["cardId"] for c in [*current.values(),*manual.values()]}
    added=0;conflicts=0
    for c in cards:
        ident=c["cardId"];ref=c["bundle"];old=manual.get(ident) or current.get(ident)
        if old:
            if old["bundle"]!=ref:conflicts+=1
            elif report["method"]=="exhaustive" and ident not in manual and old.get("catalogMethod")=="direct_path":
                # Promote only an exact confirmed identity; retain names, IDs and edits.
                current[ident]={**old,"catalogMethod":"verified_scan"}
            continue
        if ref in used:conflicts+=1;continue
        current[ident]=c;used[ref]=ident;added+=1
    state={**lib.state,"database_catalog":{**db,"cards":list(current.values()),"resources":db.get("resources",[])}}
    state,classification=classify_state(state,names,types,ambiguous)
    if progress:progress("direct" if report["method"]=="direct" else "art",report["visited"],report["matched"],report["visited"])
    save_json(lib.index,state);lib.state=state
    return {**report,"added":added,"conflicts":conflicts,**classification}

def classify_state(state,names,types,ambiguous):
    db=state.get("database_catalog",{})
    database,a=backfill(db.get("cards",[]),names,types,ambiguous)
    manual,b=backfill(state["cards"],names,types,ambiguous)
    return {**state,"cards":manual,"database_catalog":{**db,"cards":database,"resources":db.get("resources",[])}},{k:a[k]+b[k] for k in a}

def refresh_types(lib,locations,overrides=None):
    names,props=decode_card_data(read_payloads(locations,overrides))
    types,ambiguous=parse_types(props)
    state,report=classify_state(lib.state,names,types,ambiguous)
    save_json(lib.index,state);lib.state=state
    return report


def coverage_rows(names,candidates):
    rows=[]
    for ident,name in sorted(names.items()):
        refs=sorted(set(candidates.get(ident,())))
        status="missing" if not refs else "unique" if len(refs)==1 else "ambiguous"
        rows.append({"cardId":ident,"name":name,"bundles":refs,"status":status})
    return rows

def catalog_coverage(locations,overrides=None):
    """Read-only inventory; multiple bundles are candidates, not certified alternate art."""
    names=decode_payloads(read_payloads(locations,overrides))
    _,scan=scan_art(locations,names,include_candidates=True)
    rows=coverage_rows(names,scan.pop("candidates"))
    summary={"total":len(rows),"unique":sum(r["status"]=="unique" for r in rows),
             "ambiguous":sum(r["status"]=="ambiguous" for r in rows),
             "missing":sum(r["status"]=="missing" for r in rows),
             "checked":scan["checked"],"unreadable":scan["unreadable"]}
    return {"schema":1,"summary":summary,"rows":rows}
