"""Plan reversible restoration from verified local history, never infer originals."""
from pathlib import Path
import hashlib,json
from core.resources.asset_reader import IDENT,LIMIT
from core.transactions.resource_transaction import TXID,profile,valid_store,read_record,target,sha,MAX_TOTAL,apply_prepared
from core.resources.bundle_writer import snapshot,digest
from core.overframes.registration import KNOWN

ACTIVE=("prepared","applying","applied","restoring","recovery_required")

def history(root,store):
    root=profile(root);store=valid_store(store,root)
    rows=[]
    if not store.exists():return rows
    for folder in sorted(store.iterdir(),reverse=True):
        if not folder.is_dir() or not TXID.fullmatch(folder.name):continue
        journal=folder/"journal.json"
        if not journal.is_file():continue
        if journal.stat().st_size>8*1024**2:raise ValueError("Oversized journal; review history.")
        raw=json.loads(journal.read_text(encoding="utf-8"))
        if raw.get("root")!=str(root):continue
        data=read_record(folder,root)
        if data.get("state") in ACTIVE:rows.append((folder,data))
    return rows

def fingerprint(rows):
    return hashlib.sha256(json.dumps([d for _,d in rows],sort_keys=True,ensure_ascii=False).encode()).hexdigest()

def plan(root,store,refs=(),operations=()):
    root=profile(root);store=valid_store(store,root)
    rows=history(root,store)
    if any(d["state"]!="applied" for _,d in rows):raise ValueError("Recover interrupted operations first.")
    selected=set(operations);requested=set(refs)
    if bool(selected)==bool(requested):raise ValueError("Select either resources or complete operations.")
    if not selected<= {d["id"] for _,d in rows}:raise ValueError("Selected history changed.")
    if any(not isinstance(r,str) or not IDENT.fullmatch(r) or r in KNOWN for r in requested):
        raise ValueError("Invalid or reserved selected resource.")
    chains={};gates=set()
    for folder,data in rows:
        gate=data.get("gate")
        if gate:gates.add(gate)
        for item in data["items"]:
            chains.setdefault(item["bundle"],[]).append((folder,data,item))
    if requested & gates:raise ValueError("Shared registration requires complete operation restoration.")
    targets=set(requested)
    if selected:
        targets={i["bundle"] for _,d in rows if d["id"] in selected for i in d["items"]}
    if not targets or not targets<=chains.keys():raise ValueError("No matching verified resource history.")
    touched_gates=targets & gates
    if len(touched_gates)>1:raise ValueError("Multiple registration resources; restore separately.")
    gate=next(iter(touched_gates),None)
    changes=[];total=0
    for ref in sorted(targets,key=lambda r:(r==gate,r)):
        chain=chains[ref]
        if requested:
            folder,data,item=chain[0]
            if data.get("gate") or data.get("kind")=="restore_batch":raise ValueError("Resource belongs to a combined restore or overframe; select the complete operation.")
            chosen=[chain[0]]
        else:
            chosen=[entry for entry in chain if entry[1]["id"] in selected]
            if not chosen or chosen!=chain[:len(chosen)]:raise ValueError("A newer overlapping operation must be restored first or included.")
        for previous,older in zip(chosen,chosen[1:]):
            if previous[2]["before"]!=older[2]["after"]:raise ValueError("History chain is discontinuous: "+ref)
        newest=chosen[0][2];oldfolder,_,oldest=chosen[-1]
        dest=target(root,ref,gate)
        if sha(dest)!=newest["after"]:raise ValueError("Live resource differs from history: "+ref)
        backup=oldfolder/"before"/ref
        if backup.is_symlink() or backup.resolve()!=backup or not backup.is_file():raise ValueError("Unsafe backup location.")
        raw=snapshot(backup)
        if digest(raw)!=oldest["before"]:raise ValueError("Backup hash mismatch: "+ref)
        total+=len(raw)
        if total>MAX_TOTAL:raise ValueError("Restoration exceeds 2 GiB.")
        changes.append((ref,newest["after"],raw))
    return {"root":str(root),"store":str(store),"gate":gate,"changes":changes,"fingerprint":fingerprint(rows),"count":len(changes),"operations":sorted(selected)}

def execute(report):
    root=Path(report["root"]);store=Path(report["store"])
    def guard():
        if fingerprint(history(root,store))!=report["fingerprint"]:
            raise ValueError("History changed since preview; review restoration again.")
    return apply_prepared(root,store,report["gate"],report["changes"],"Restore previous resources",kind="restore_batch",guard=guard)
