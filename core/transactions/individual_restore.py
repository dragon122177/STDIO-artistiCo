"""Restore a verified pre-overframe bundle without rolling back the shared gate."""
from core.overframes.registration import KNOWN,PAIR,unpack,mapping,art_identity
from core.overframes.overframe_apply import choose_gate,registry_object,script_bytes,rewrite_registry
from core.resources.bundle_writer import snapshot,digest,identity
from core.transactions.resource_transaction import profile,target,sha,valid_store,apply_prepared
from core.transactions.restore_selection import history,fingerprint
from core.overframes.gate_control import change_pairs

def backup(folder,side,item):
    ref=item["bundle"]
    p=folder/side/ref
    if p.is_symlink() or p.resolve(strict=True)!=p or not p.is_file():raise ValueError("Unsafe backup path.")
    raw=snapshot(p)
    if digest(raw)!=item[side]:raise ValueError("Backup hash mismatch: "+ref)
    return raw

def texture(raw,load):
    candidates=[]
    for obj in load(raw).objects:
        if obj.type.name!="Texture2D":continue
        tex=obj.read()
        try:art=art_identity(str(tex.m_Name))
        except ValueError:continue
        candidates.append((art,int(tex.m_Width),int(tex.m_Height),identity(obj)))
    if len(candidates)!=1:raise ValueError("Expected one numeric artwork texture in each bundle.")
    return candidates[0]

def gate_pairs(raw,load):
    _,value=registry_object(load(raw))
    pairs=unpack(script_bytes(value));mapping(pairs)
    if any(not a or not b for a,b in pairs):raise ValueError("Invalid registration IDs.")
    return pairs

def prepare_restore(root,store,card,catalog,identifier=None,load=None):
    if load is None:
        import UnityPy
        load=UnityPy.load
    root=profile(root);store=valid_store(store,root)
    if (store/"operation.lock").exists():raise ValueError("Another transaction is active.")
    journals=history(root,store)
    if any(d["state"]!="applied" for _,d in journals):raise ValueError("Recover interrupted operations first.")
    token=fingerprint(journals)
    gate,gate_raw=choose_gate(root,identifier,load)
    ref=card["bundle"]
    if ref in KNOWN or ref==gate:raise ValueError("Reserved resource.")
    raw=snapshot(target(root,ref));current_hash=digest(raw)
    art,w,h,key=texture(raw,load)
    if (w,h)!=(704,1024) or card.get("artId") not in (None,art):raise ValueError("Selected live texture is not the expected overframe.")
    for other in catalog:
        if other["cardId"]!=card["cardId"] and (other["bundle"]==ref or other.get("artId")==art):
            raise ValueError("Known shared artwork; individual restore refused.")
    chain=[(folder,d,item) for folder,d in journals for item in d["items"] if item["bundle"]==ref]
    expected=current_hash;source=None
    for folder,record,item in chain:
        if record.get("kind")!="overframes" or record.get("gate")!=gate or item["after"]!=expected:
            raise ValueError("Discontinuous or unsupported artwork history; restore refused.")
        previous=backup(folder,"before",item)
        a,bw,bh,k=texture(previous,load)
        if a!=art or k!=key:raise ValueError("Backup texture identity changed.")
        if (bw,bh)==(704,1024):
            expected=item["before"];continue
        if bw!=bh or bw not in (256,512,1024):
            raise ValueError("Unsupported pre-overframe texture dimensions.")
        # Only remove a registration which this historical installation added.
        registry_item=next((i for i in record["items"] if i["bundle"]==gate),None)
        if registry_item is None:raise ValueError("Missing registry provenance.")
        old_pairs=gate_pairs(backup(folder,"before",registry_item),load)
        new_pairs=gate_pairs(backup(folder,"after",registry_item),load)
        if art in mapping(old_pairs):raise ValueError("Registration predates the mod; individual removal refused.")
        base=mapping(new_pairs).get(art)
        if base is None or card.get("overframeBaseId") not in (None,base):
            raise ValueError("Historical registration does not match the card.")
        source=(previous,bw,bh,record["id"],base);break
    if source is None:raise ValueError("No verified normal-size pre-overframe backup in continuous history.")
    previous,bw,bh,txid,base=source
    pairs=gate_pairs(gate_raw,load)
    # Another trigger may use this art as its base even if the catalog is incomplete.
    if any(a!=art and b==art for a,b in pairs):raise ValueError("Another registration uses this artwork as its base.")
    updated=change_pairs(pairs,art,base,False)
    new_gate=rewrite_registry(gate_raw,b"".join(PAIR.pack(*p) for p in updated),load)
    if sha(target(root,ref))!=current_hash or sha(target(root,gate,gate))!=digest(gate_raw) or fingerprint(history(root,store))!=token:
        raise ValueError("Resources or history changed during preview.")
    return {"root":str(root),"store":str(store),"gate":gate,"name":card["name"],"art":art,"base":base,
        "size":[bw,bh],"source_tx":txid,"removed":len(pairs)-len(updated),"history_hash":token,
        "changes":[(ref,current_hash,previous),(gate,digest(gate_raw),new_gate)]}

def execute(report):
    root=profile(report["root"]);store=valid_store(report["store"],root)
    def guard():
        if fingerprint(history(root,store))!=report["history_hash"]:raise ValueError("History changed; prepare restoration again.")
    # Reuse restore_batch so modification tracking and patch recovery recognize
    # this as a deliberate restoration, not a missing mod.
    return apply_prepared(root,store,report["gate"],report["changes"],"Restore individual overframe "+str(report["art"]),kind="restore_batch",guard=guard)
