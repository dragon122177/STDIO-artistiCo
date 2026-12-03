"""Explicit single-art registration changes; never delete artwork or projects."""
from core.overframes.registration import PAIR,KNOWN,unpack,mapping,art_identity
from core.overframes.overframe_apply import choose_gate,registry_object,script_bytes,rewrite_registry
from core.resources.bundle_writer import snapshot,digest
from core.transactions.resource_transaction import profile,target,sha,apply_prepared

def change_pairs(pairs,art,base,enable):
    if type(art) is not int or type(base) is not int or not 1<=art<=65535 or not 1<=base<=65535 or type(enable) is not bool:
        raise ValueError("Invalid registration identity.")
    current=mapping(pairs)
    if any(not a or not b for a,b in pairs):raise ValueError("Zero registration ID; manual review required.")
    if art in current and current[art]!=base:raise ValueError("Existing base ID conflicts; no overwrite.")
    if enable:
        if art in current:return tuple(pairs)
        if len(pairs)>=65536:raise ValueError("Registration table full.")
        return (*pairs,(art,base))
    return tuple(p for p in pairs if p[0]!=art)

def prepare_toggle(root,card,catalog,enable,identifier=None,load=None):
    if load is None:
        import UnityPy
        load=UnityPy.load
    root=profile(root)
    gate,raw=choose_gate(root,identifier,load)
    ref=card["bundle"]
    if ref==gate or ref in KNOWN:raise ValueError("Card overlaps registry.")
    card_raw=snapshot(target(root,ref))
    candidates=[]
    for obj in load(card_raw).objects:
        if obj.type.name!="Texture2D":continue
        data=obj.read()
        try:art=art_identity(str(data.m_Name))
        except ValueError:continue
        if card.get("artId") not in (None,art):continue
        candidates.append((art,int(data.m_Width),int(data.m_Height)))
    if len(candidates)!=1:raise ValueError("Cannot uniquely verify selected art texture.")
    art,w,h=candidates[0]
    for other in catalog:
        if other["cardId"]!=card["cardId"] and (other["bundle"]==ref or other.get("artId")==art):
            raise ValueError("Catalog shows a shared art identity; individual toggle refused.")
    _,value=registry_object(load(raw))
    pairs=unpack(script_bytes(value));active=mapping(pairs)
    known=card.get("overframeBaseId")
    base=active.get(art,known if known is not None else art)
    if known is not None and known!=base:raise ValueError("Catalog base conflicts with registry.")
    if enable and (w,h)!=(704,1024):
        raise ValueError("Enable requires an existing 704 × 1024 texture; apply artwork first.")
    updated=change_pairs(pairs,art,base,enable)
    changed=updated!=pairs
    payload=b"".join(PAIR.pack(*p) for p in updated)
    output=rewrite_registry(raw,payload,load) if changed else raw
    return {"root":str(root),"gate":gate,"bundle":ref,"card_hash":digest(card_raw),"gate_hash":digest(raw),"art":art,"base":base,
        "name":card["name"],"size":[w,h],"enable":enable,"changed":changed,"base_proposed":art not in active and known is None,
        "changes":[(gate,digest(raw),output)]}

def apply_toggle(report,store):
    if not report["changed"]:raise ValueError("Registry already in requested state.")
    root=profile(report["root"])
    def guard():
        if sha(target(root,report["bundle"]))!=report["card_hash"]:raise ValueError("Card texture changed after preview.")
    return apply_prepared(root,store,report["gate"],report["changes"],
        ("Enable" if report["enable"] else "Disable")+" art "+str(report["art"]),kind="gate_only",guard=guard)


def prepare_batch(root,cards,catalog,enable,identifier=None,load=None):
    """Prepare one registry-only transaction; every selection must pass validation."""
    if load is None:
        import UnityPy
        load=UnityPy.load
    cards=list(cards);catalog=list(catalog)
    if not 1<=len(cards)<=100:raise ValueError("Select 1–100 cards.")
    root=profile(root)
    gate,raw=choose_gate(root,identifier,load)
    gate_hash=digest(raw)
    _,value=registry_object(load(raw))
    pairs=unpack(script_bytes(value));updated=pairs
    rows=[];seen_art=set();seen_bundle=set()
    for card in cards:
        report=prepare_toggle(root,card,catalog,enable,gate,load)
        if report["gate_hash"]!=gate_hash:raise ValueError("Registry changed during preparation.")
        if report["art"] in seen_art or report["bundle"] in seen_bundle:raise ValueError("Repeated selected art or bundle.")
        seen_art.add(report["art"]);seen_bundle.add(report["bundle"])
        # Batch enable must never invent registration metadata.
        if enable and report["base_proposed"]:raise ValueError("Unknown base ID; use individual review.")
        updated=change_pairs(updated,report["art"],report["base"],enable)
        rows.append({k:report[k] for k in ("name","art","base","bundle","card_hash","changed")})
    changed=updated!=pairs
    output=rewrite_registry(raw,b"".join(PAIR.pack(*p) for p in updated),load) if changed else raw
    return {"root":str(root),"gate":gate,"enable":enable,"rows":rows,"changed":changed,
            "changes":[(gate,gate_hash,output)]}

def apply_batch(report,store):
    if not report["changed"]:raise ValueError("Registry already in requested state.")
    root=profile(report["root"])
    def guard():
        for row in report["rows"]:
            if sha(target(root,row["bundle"]))!=row["card_hash"]:
                raise ValueError("Card texture changed after preview: "+row["bundle"])
    return apply_prepared(root,store,report["gate"],report["changes"],
        ("Enable" if report["enable"] else "Disable")+" selected arts ("+str(len(report["rows"]))+")",
        kind="gate_only",guard=guard)
