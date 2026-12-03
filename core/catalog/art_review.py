"""Read-only review of competing illustration bundles; never assigns catalog identities."""
import hashlib,struct
from core.catalog.game_catalog import scan_art
from core.resources.asset_reader import locate,inspect,decode,IDENT
from core.transactions.collection_export import sha,fingerprint
from core.overframes.registration import art_identity

def pixel_digest(image):
    image=image.convert("RGBA")
    return hashlib.sha256(struct.pack("<II",*image.size)+image.tobytes()).hexdigest()

def compare_candidates(locations,art,refs,locate_fn=locate,inspect_fn=inspect,decode_fn=decode):
    from PIL import Image
    if type(art) is not int or not 1<=art<=65535:raise ValueError("Invalid art identity.")
    refs=sorted(set(refs))
    if len(refs)>16 or any(not isinstance(r,str) or not IDENT.fullmatch(r) for r in refs):
        raise ValueError("Review at most 16 valid candidate bundles.")
    rows=[]
    for ref in refs:
        row={"bundle":ref,"status":"unavailable","pixel_sha256":None,"preview":None}
        try:
            source=locate_fn(ref,locations)
            stamp=fingerprint(source);before=sha(source)
            matches=[]
            for item in inspect_fn(source):
                try:ident=art_identity(item["name"])
                except ValueError:continue
                if ident==art:matches.append(item)
            if len(matches)!=1:
                row["status"]="ambiguous_texture" if matches else "missing_texture"
            else:
                choice=matches[0]
                image=decode_fn(source,choice)
                if fingerprint(source)!=stamp or sha(source)!=before:raise ValueError("Source changed during review.")
                row.update(status="decoded",size=list(image.size),pixel_sha256=pixel_digest(image))
                image=image.copy();image.thumbnail((160,200),Image.Resampling.LANCZOS)
                row["preview"]=image
        except Exception as exc:
            row.update(status="unavailable",error_type=type(exc).__name__)
        rows.append(row)
    groups={}
    for row in rows:
        if row["pixel_sha256"]:groups.setdefault(row["pixel_sha256"],[]).append(row["bundle"])
    return {"art":art,"rows":rows,"distinct_pixels":len(groups),"decoded":sum(len(g) for g in groups.values()),"groups":list(groups.values())}

def review_card(locations,card,scanner=scan_art,compare=compare_candidates):
    # A matching numeric texture name alone cannot establish alternate-art ownership.
    art=card.get("artId")
    if art is None:art=card["cardId"]
    if type(art) is not int or not 1<=art<=65535:raise ValueError("Invalid art identity.")
    _,scan=scanner(locations,{art:card["name"]},include_candidates=True)
    refs=set(scan["candidates"].get(art,[]));refs.add(card["bundle"])
    report=compare(locations,art,refs)
    report.update(card_id=card["cardId"],name=card["name"],current_bundle=card["bundle"],
                  inferred_art=card.get("artId") is None,checked=scan["checked"],unreadable=scan["unreadable"])
    return report
