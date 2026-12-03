"""Read-only migration from the legacy local user.db. Never adopt unproven backups."""
from contextlib import contextmanager,closing
from pathlib import Path
import sqlite3,io,math,re
from core.imaging.art_stage import Placement
from core.catalog.library import save_json
from core.transactions.resource_transaction import sha
from core.resources.bundle_writer import snapshot
from core.resources.asset_reader import locate

@contextmanager
def connection(source):
    path=Path(source).resolve(strict=True)
    if not path.is_file() or path.stat().st_size>512*1024**2:raise ValueError("Invalid legacy database.")
    with closing(sqlite3.connect(path.as_uri()+"?mode=ro",uri=True,timeout=3)) as db:
        db.execute("PRAGMA query_only=ON")
        db.execute("PRAGMA trusted_schema=OFF")
        db.execute("BEGIN")
        yield db

def fields(db,table,expected):
    present={r[1] for r in db.execute("PRAGMA table_info("+table+")")}
    if not set(expected)<=present:raise ValueError("Unsupported legacy table: "+table)

def known_cards(lib):
    result={c["cardId"]:c for c in lib.state.get("database_catalog",{}).get("cards",[])}
    result.update({c["cardId"]:c for c in lib.state.get("cards",[])})
    if not result:raise ValueError("Import the matching card catalog first.")
    return result

def inspect_history(source,cards,backup_root=None,locations=()):
    entries={};favorites=[];unmatched=0;conflicts=0
    with connection(source) as db:
        fields(db,"card_state",("id","favorite","has_backup","is_overframe","art_id","overframe_base_id","overframe_bundle"))
        layers=set()
        if db.execute("SELECT 1 FROM sqlite_master WHERE type='table' AND name='of_edit_layer'").fetchone():
            fields(db,"of_edit_layer",("card_id","version"))
            layers={r[0] for r in db.execute("SELECT card_id FROM of_edit_layer WHERE version=1 LIMIT 100001")}
        rows=db.execute("SELECT id,favorite,has_backup,is_overframe,art_id,overframe_base_id,overframe_bundle FROM card_state LIMIT 100001")
        for n,(ident,fav,backup,over,art,base,ref) in enumerate(rows):
            if n>=100000:raise ValueError("Too many legacy rows.")
            if not (fav or backup or over or ident in layers):continue
            card=cards.get(ident)
            if not card:unmatched+=1;continue
            if fav:favorites.append({"card":card})
            if not (backup or over or ident in layers):continue
            if not isinstance(ref,str) or ref.lower()!=card["bundle"]:
                conflicts+=1;continue
            valid=type(art) is int and type(base) is int and 1<=art<=65535 and 1<=base<=65535
            if valid and (card.get("artId") not in (None,art) or card.get("overframeBaseId") not in (None,base)):
                conflicts+=1;continue
            entries[card["bundle"]]={"cardId":ident,"bundle":card["bundle"],"overframe":bool(over),"backup_flag":bool(backup),"editable":ident in layers and valid,"artId":art if valid else None,"baseId":base if valid else None,"backup":"not_checked"}
    if backup_root:
        root=Path(backup_root).resolve(strict=True)
        for ref,entry in entries.items():
            p=root/"bundles"/"cards"/ref
            try:
                if p.is_symlink() or p.resolve()!=p:raise ValueError("Unsafe backup.")
                raw=snapshot(p)
                import hashlib
                entry["backup_sha256"]=hashlib.sha256(raw).hexdigest()
                entry["backup"]="candidate"
                if locations:
                    try:entry["backup"]="same_bytes" if sha(locate(ref,locations))==entry["backup_sha256"] else "different_bytes"
                    except (ValueError,OSError):entry["backup"]="live_unavailable"
            except FileNotFoundError:entry["backup"]="missing"
            except (ValueError,OSError):entry["backup"]="invalid"
    return entries,favorites,{"matched":len(entries),"editable":sum(r["editable"] for r in entries.values()),"favorites":len(favorites),"unmatched":unmatched,"conflicts":conflicts,"backup_candidates":sum("backup_sha256" in r for r in entries.values())}

def import_history(lib,source,favorites=None,backup_root=None,locations=()):
    path=Path(source).resolve(strict=True)
    entries,starred,report=inspect_history(path,known_cards(lib),backup_root,locations)
    state={**lib.state,"legacy_history":{"source":str(path),"entries":entries}}
    if favorites is not None and starred:favorites.update(starred,True)
    save_json(lib.index,state);lib.state=state
    return report

def image_blob(raw,mode):
    from PIL import Image
    if raw is None:return None
    if not isinstance(raw,bytes) or len(raw)>80*1024**2:raise ValueError("Invalid legacy image.")
    with Image.open(io.BytesIO(raw)) as im:
        if im.format!="PNG" or max(im.size)>8192 or im.width*im.height>32_000_000:raise ValueError("Unsupported legacy image.")
        return im.convert(mode)

def placement(scale,x,y):
    if not all(isinstance(v,(int,float)) and math.isfinite(v) for v in (scale,x,y)) or not .1<=scale<=4 or abs(x)>704 or abs(y)>1024:
        raise ValueError("Legacy placement exceeds editor range.")
    return Placement(float(scale),round(x),round(y))

def reopen(lib,row):
    card=row.get("card")
    if not card or row.get("package"):raise ValueError("Choose a live catalog card.")
    record=lib.state.get("legacy_history",{})
    entry=record.get("entries",{}).get(card["bundle"])
    if not entry or entry["cardId"]!=card["cardId"] or not entry["editable"]:raise ValueError("No matching legacy editable composition.")
    with connection(record["source"]) as db:
        fields(db,"of_edit_layer",("card_id","version","frame_style","subject_scale","subject_offset_x","subject_offset_y","background_scale","background_offset_x","background_offset_y","subject_png","subject_mask_png","background_png"))
        state=db.execute("SELECT art_id,overframe_base_id,overframe_bundle FROM card_state WHERE id=?",(card["cardId"],)).fetchone()
        if not state or tuple(state)!=(entry["artId"],entry["baseId"],card["bundle"]):raise ValueError("Legacy card identity changed; import history again.")
        values=db.execute("SELECT version,frame_style,subject_scale,subject_offset_x,subject_offset_y,background_scale,background_offset_x,background_offset_y,subject_png,subject_mask_png,background_png FROM of_edit_layer WHERE card_id=? AND coalesce(length(subject_png),0)<=83886080 AND coalesce(length(subject_mask_png),0)<=83886080 AND coalesce(length(background_png),0)<=83886080",(card["cardId"],)).fetchone()
    if not values or values[0]!=1 or not isinstance(values[1],str) or not re.fullmatch("[A-Za-z0-9_-]{1,80}",values[1]):raise ValueError("Unsupported legacy layer.")
    version,style,ss,sx,sy,bs,bx,by,s,m,b=values
    subject=image_blob(s,"RGBA");mask=image_blob(m,"L");background=image_blob(b,"RGBA")
    if subject is None or (mask is not None and mask.size!=subject.size):raise ValueError("Invalid legacy subject or mask.")
    for key,val in (("artId",entry["artId"]),("overframeBaseId",entry["baseId"])):
        if card.get(key) not in (None,val):raise ValueError("Catalog identity conflicts with legacy state.")
    meta={**card,"artId":entry["artId"],"overframeBaseId":entry["baseId"]}
    return meta,{"style":style,"subject":subject,"mask":mask,"background":background,"subject_pos":placement(ss,sx,sy),"background_pos":placement(bs,bx,by)}
