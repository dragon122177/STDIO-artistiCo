"""Read-only, profile-specific audit of live card textures and their shared gate."""
from collections import Counter
from pathlib import Path
from core.resources.asset_reader import inspect
from core.overframes.registration import KNOWN,art_identity,unpack,mapping
from core.overframes.overframe_apply import choose_gate,registry_object,script_bytes
from core.transactions.resource_transaction import profile,target,sha
from core.resources.bundle_writer import digest

def classify(card,textures,active):
    numeric=[]
    for texture in textures:
        try:art=art_identity(texture["name"])
        except ValueError:continue
        numeric.append((art,texture))
    expected=card.get("artId")
    if expected is not None:
        matches=[(a,t) for a,t in numeric if a==expected]
    else:matches=numeric
    if len(matches)!=1:
        return {"status":"identity_conflict" if expected is not None and not matches else "ambiguous_texture"}
    art,texture=matches[0]
    base=active.get(art)
    size=[texture["width"],texture["height"]]
    record={"artId":art,"activeBaseId":base,"size":size}
    if base==0 or (base is not None and card.get("overframeBaseId") not in (None,base)):
        status="base_conflict"
    elif size==[704,1024]:
        status="registered_canvas" if base is not None else "orphan_candidate"
    elif base is not None:status="registered_non_canvas"
    else:status="ordinary_texture"
    return {**record,"status":status}

def audit(root,cards,identifier=None,load=None,inspect_fn=inspect):
    root=profile(root)
    if load is None:
        import UnityPy
        load=UnityPy.load
    cards=list(cards)
    if not 1<=len(cards)<=100000:raise ValueError("Select 1–100000 catalog cards.")
    gate,raw=choose_gate(root,identifier,load)
    _,value=registry_object(load(raw))
    pairs=unpack(script_bytes(value))
    active=mapping(pairs)
    if any(not a or not b for a,b in pairs):raise ValueError("Registration contains zero IDs; review manually.")
    gate_hash=digest(raw)
    rows=[];seen=set();observed=set()
    for card in cards:
        ident=card["cardId"];ref=card["bundle"]
        if (ident,ref) in seen:continue
        seen.add((ident,ref))
        row={"cardId":ident,"name":card["name"],"bundle":ref,"expectedArtId":card.get("artId"),"expectedBaseId":card.get("overframeBaseId")}
        try:
            if ref==gate or ref in KNOWN:raise ValueError("Card references a reserved gate.")
            p=target(root,ref)
            before=p.stat()
            result=classify(card,inspect_fn(p),active)
            after=p.stat()
            if (before.st_size,before.st_mtime_ns)!=(after.st_size,after.st_mtime_ns):
                result={"status":"changed_during_scan"}
            row.update(result)
        except FileNotFoundError:row["status"]="missing_local"
        except Exception as e:
            row.update(status="unreadable",error=str(e)[:500])
        if row.get("artId") in active:observed.add(row["artId"])
        rows.append(row)
    gate_path=target(root,gate,gate)
    before=gate_path.stat()
    if sha(gate_path)!=gate_hash:raise ValueError("Registration changed during audit; rerun scan.")
    after=gate_path.stat()
    if (before.st_size,before.st_mtime_ns)!=(after.st_size,after.st_mtime_ns):raise ValueError("Registration changed during verification.")
    return {"schema":1,"root":str(root),"gate":gate,"gate_sha256":gate_hash,"gate_stamp":[after.st_size,after.st_mtime_ns],
        "gate_pairs":len(pairs),"unique_gate_ids":len(active),"duplicate_pairs":len(pairs)-len(active),
        "counts":dict(Counter(row["status"] for row in rows)),
        "unobserved_gate_ids":sorted(set(active)-observed),"rows":rows}
