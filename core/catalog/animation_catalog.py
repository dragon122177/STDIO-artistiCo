"""Read-only logical asset dependency catalog and animation package audit."""
from collections import deque
from pathlib import Path
import hashlib,json,re,zlib,zipfile
from core.catalog.library import archive_entries
from core.transactions.animation_package import direct_metadata,read_labels
from core.resources.asset_reader import locate

MAX_MANIFEST=32*1024**2
ROOT=re.compile(r"^Duel/Timeline/Duel/MonsterCutIn/[^/]+/P([0-9]+)/")

def bundle_id(path):
    return f"{zlib.crc32(path.replace('#/','').encode('utf-8')) & 0xffffffff:08x}"

def decode_catalog(data):
    # The shipped dependency list uses a fixed-key subtractive byte stream.
    # Zero-indexed ring formulation of the documented 55-cell generator.
    modulus=2**31-1
    ring=[0]*55
    ring[-1]=161803398-sum(b"manifest")
    previous,step=ring[-1],1
    for n in range(1,55):
        cell=(21*n)%55-1
        ring[cell]=step
        previous,step=step,(previous-step)%modulus
    for _ in range(4):
        for cell in range(55):ring[cell]=(ring[cell]-ring[(cell+31)%55])%modulus
    result=bytearray(len(data))
    for i,value in enumerate(data):
        a=i%55;b=(a+31)%55
        ring[a]=(ring[a]-ring[b])%modulus
        result[i]=value^(ring[a]*256//modulus)
    return bytes(result)

def valid_path(value):
    return isinstance(value,str) and 0<len(value)<=512 and "\\" not in value and all(p not in ("",".","..") for p in value.split("/")) and not any(ord(c)<32 for c in value)

def parse_catalog(raw):
    if not raw or len(raw)>MAX_MANIFEST:raise ValueError("Invalid dependency catalog size.")
    try:doc=json.loads(raw.decode("utf-8-sig"))
    except (ValueError,UnicodeError):doc=json.loads(decode_catalog(raw).decode("utf-8-sig"))
    if not isinstance(doc,dict) or not isinstance(doc.get("informations"),list) or not 1<=len(doc["informations"])<=200000:
        raise ValueError("Unsupported dependency catalog.")
    result={};hashes={}
    for record in doc["informations"]:
        if not isinstance(record,dict):raise ValueError("Invalid dependency entry.")
        name=record.get("assetName");deps=record.get("dependencies")
        if not valid_path(name) or not isinstance(deps,list) or len(deps)>10000 or not all(valid_path(d) for d in deps):raise ValueError("Invalid logical asset path.")
        if name in result and result[name]!=tuple(deps):raise ValueError("Conflicting dependency records.")
        result[name]=tuple(deps)
        for path in (name,*deps):
            ref=bundle_id(path)
            if ref in hashes and hashes[ref]!=path:raise ValueError("CRC collision in dependency catalog.")
            hashes[ref]=path
    return result,hashes

def read_catalog(path):
    with Path(path).open("rb") as f:raw=f.read(MAX_MANIFEST+1)
    return parse_catalog(raw)

def closure(graph,card):
    if type(card) is not int or not 1<=card<=999999:raise ValueError("Invalid animation card ID.")
    own={p for p in graph if (m:=ROOT.match(p)) and int(m.group(1))==card}
    todo=deque(sorted(own));seen=set()
    while todo:
        path=todo.popleft()
        if path in seen:continue
        seen.add(path)
        if len(seen)>50000:raise ValueError("Dependency closure exceeds limit.")
        todo.extend(d for d in graph.get(path,()) if d not in seen)
    return own,seen

def audit(package,manifest,locations,requested=()):
    graph,hashes=read_catalog(manifest)
    with zipfile.ZipFile(package) as z:
        entries=archive_entries(z)
        refs={}
        for name,item in entries.items():
            if name=="manifest.json" or name.lower().endswith((".txt",".md")):continue
            parts=name.split("/");ref=parts[-1].lower()
            if len(parts)<2 or not re.fullmatch("[0-9a-f]{8}",ref) or parts[-2].lower()!=ref[:2] or ref in refs:
                raise ValueError("Invalid or duplicate bundle path.")
            with z.open(item) as f:
                if f.read(8)!=b"UnityFS\0":raise ValueError("Invalid resource header.")
            refs[ref]=name
        if not refs:raise ValueError("Empty package.")
        meta=direct_metadata(z,refs)
        labels=meta["cards"] if meta else read_labels(z)
    inferred={int(m.group(1)) for ref in refs if (m:=ROOT.match(hashes.get(ref,"")))}
    cards=set(requested) if requested else set(labels)|inferred
    if not cards:raise ValueError("No animation IDs discovered; enter the card IDs explicitly.")
    if len(cards)>5000:raise ValueError("Too many animation IDs.")
    result={"metadata_verified":meta is not None,"animations":[],"unmapped_package_bundles":sorted(set(refs)-set(hashes)),"package_bundle_count":len(refs)}
    for card in sorted(cards):
        own,all_paths=closure(graph,card)
        details=[]
        for path in sorted(all_paths):
            ref=bundle_id(path)
            if ref in refs:status="packaged"
            else:
                try:locate(ref,locations);status="available_locally"
                except FileNotFoundError:status="missing_locally"
                except (ValueError,OSError):status="invalid_local"
            details.append({"logical_path":path,"bundle":ref,"scope":"card" if path in own else "shared_or_external","status":status,"catalog_entry":path in graph})
        result["animations"].append({"id":card,"name":labels.get(card,str(card)),"catalog_match":bool(own),
            "packaged":sum(r["status"]=="packaged" for r in details),"missing_or_invalid":sum(r["status"] in ("missing_locally","invalid_local") for r in details),
            "dependencies":details})
    result["warning"]="Audit describes the supplied catalog and local paths only; does not prove runtime playback, modification ownership or distributability."
    return result
