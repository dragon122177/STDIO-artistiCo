"""Explicit, selective patch-recovery review; never infer a user's install intent."""
from pathlib import Path
from tempfile import TemporaryDirectory
from core.overframes.registration import KNOWN,mapping,unpack
from core.overframes.overframe_apply import choose_gate,registry_object,script_bytes,card_texture,prepare,apply_report
from core.resources.bundle_writer import snapshot,digest,target as texture_target
from core.transactions.resource_transaction import profile,target,sha,valid_store,apply_prepared
from core.transactions.restore_selection import history,fingerprint
from core.catalog.library import card_meta,load_applied,read_overframes
from core.overframes.overframe_collection import collect

ELIGIBLE={"normal_candidate","missing_registration"}

def classify(saved,live,registered,expected):
    if registered is not None and registered!=expected:return "base_conflict"
    if live.size==(704,1024):
        if live.tobytes()!=saved.tobytes():return "different_canvas"
        return "intact" if registered is not None else "missing_registration"
    if live.width==live.height and live.width in (256,512,1024):
        return "normal_candidate"
    return "unsupported_texture"

def disabled_in_history(rows,art,ref):
    # Active journals only, newest first. A subsequent successful OF install
    # supersedes an earlier individual disable. Never infer intent from size.
    for _,record in rows:
        if record.get("kind")=="gate_only":
            if record.get("label")=="Disable art "+str(art):return True
            if record.get("label")=="Enable art "+str(art):return False
        if any(item["bundle"]==ref for item in record["items"]):
            if record.get("kind")=="overframes":return False
            if record.get("kind")=="restore_batch":return True
    return False

def scan(lib,root,store,rows,identifier=None,load=None):
    if load is None:
        import UnityPy
        load=UnityPy.load
    root=profile(root);store=valid_store(store,root)
    rows=list(rows)
    if not 1<=len(rows)<=100:raise ValueError("Select 1–100 saved overframes per recovery batch.")
    if (store/"operation.lock").exists():raise ValueError("Another operation is active.")
    journals=history(root,store)
    if any(j["state"]!="applied" for _,j in journals):raise ValueError("Recover interrupted operations first.")
    gate,raw=choose_gate(root,identifier,load)
    _,asset=registry_object(load(raw));pairs=unpack(script_bytes(asset));active=mapping(pairs)
    if any(not a or not b for a,b in pairs):raise ValueError("Invalid registration IDs.")
    gate_hash=digest(raw);seen=[set(),set(),set()];items=[]
    live_catalog={r["card"]["cardId"]:r["card"] for r in lib.rows("cards") if r.get("card") and not r.get("package")}
    for row in rows:
        package=row.get("package")
        if not package or package.get("category")!="overframes":raise ValueError("Select saved overframes.")
        card=card_meta(row["card"]);ref=card["bundle"];art=card["artId"]
        keys=(card["cardId"],ref,art)
        if any(k in s for k,s in zip(keys,seen)):raise ValueError("Select only one version of each card/art/bundle.")
        for k,s in zip(keys,seen):s.add(k)
        item={"card":card,"package":dict(package),"status":"unreadable"}
        items.append(item)
        try:
            current=live_catalog.get(card["cardId"])
            if current is None or current["bundle"]!=ref or current.get("artId") not in (None,art) or current.get("overframeBaseId") not in (None,card["overframeBaseId"]):
                item["status"]="catalog_conflict";continue
            if ref==gate or ref in KNOWN:raise ValueError("Reserved resource.")
            if disabled_in_history(journals,art,ref):
                item["status"]="disabled_history";continue
            path=lib.package_path(package)
            if sha(path)!=package["sha256"]:raise ValueError("Saved package hash mismatch.")
            record=next((c for c in read_overframes(path,verify=False)["cards"] if c["cardId"]==card["cardId"]),None)
            if record is None or card_meta(record)!=card:raise ValueError("Saved package identity mismatch.")
            saved=load_applied(path,card["cardId"])
            if sha(path)!=package["sha256"]:raise ValueError("Package changed during read.")
            data=snapshot(target(root,ref));item["card_hash"]=digest(data)
            env=load(data);selection=card_texture(env,art)
            w,h=selection["width"],selection["height"]
            if not 0<w<=1024 or not 0<h<=1024:raise ValueError("Unsupported dimensions.")
            _,tex=texture_target(env,selection)
            live=tex.image.convert("RGBA")
            if live.size!=(w,h):raise ValueError("Texture dimensions changed.")
            item["status"]=classify(saved,live,active.get(art),card["overframeBaseId"])
            if sha(target(root,ref))!=item["card_hash"]:item["status"]="changed"
        except FileNotFoundError:item["status"]="missing"
        except Exception as e:item["error"]=str(e)[:300]
    if sha(target(root,gate,gate))!=gate_hash or fingerprint(history(root,store))!=fingerprint(journals):
        raise ValueError("Registry or transaction history changed during scan.")
    return {"root":str(root),"store":str(store),"gate":gate,"gate_hash":gate_hash,"history_hash":fingerprint(journals),"items":items}

def prepare_recovery(lib,report,indices,prepare_fn=prepare):
    indices=list(indices)
    if not indices or len(indices)!=len(set(indices)):raise ValueError("Select unique recovery candidates.")
    root=profile(report["root"]);store=valid_store(report["store"],root);gate=report["gate"]
    if fingerprint(history(root,store))!=report["history_hash"] or sha(target(root,gate,gate))!=report["gate_hash"]:
        raise ValueError("History or registry changed; rescan.")
    selected=[];hashes={gate:report["gate_hash"]}
    for i in indices:
        if type(i) is not int or not 0<=i<len(report["items"]):raise ValueError("Invalid selection.")
        item=report["items"][i]
        if item["status"] not in ELIGIBLE:raise ValueError("Unsafe recovery candidate.")
        card=item["card"];ref=card["bundle"];package=item["package"]
        path=lib.package_path(package)
        if sha(path)!=package["sha256"] or sha(target(root,ref))!=item["card_hash"]:
            raise ValueError("Package or live texture changed; rescan.")
        selected.append((path,card["cardId"]));hashes[ref]=item["card_hash"]
    with TemporaryDirectory(prefix=".patch-recovery-",dir=lib.root) as d:
        dest=Path(d)/"Patch-Recovery.overframes"
        collect(selected,dest)
        for i in indices:
            package=report["items"][i]["package"]
            if sha(lib.package_path(package))!=package["sha256"]:raise ValueError("Package changed during collection.")
        prepared=prepare_fn(dest,root,gate)
    if prepared["gate"]!=gate or {ref:expected for ref,expected,_ in prepared["changes"]}!=hashes:
        raise ValueError("Live resources changed during preparation; rescan.")
    prepared["history_hash"]=report["history_hash"]
    return prepared

def apply_recovery(prepared,store):
    root=profile(prepared["root"]);store=valid_store(store,root)
    def guard():
        if fingerprint(history(root,store))!=prepared["history_hash"]:raise ValueError("History changed since review; rescan.")
    return apply_prepared(root,store,prepared["gate"],prepared["changes"],"Patch recovery",guard=guard)
