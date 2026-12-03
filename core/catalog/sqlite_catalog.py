"""Import only public-facing resource metadata from a user-selected SQLite snapshot."""
import sqlite3,re
from pathlib import Path
from contextlib import closing

HEX=re.compile(r"[0-9a-fA-F]{8}")
SPECS={
    "card":("id","name","bundle","art_id","overframe_base_id","card_type"),
    "sleeve":("id","bundle"),
    "icon":("id","name","bundle_small","bundle_medium","bundle_big"),
    "home_art":("id","name","bundle_icon","bundle_foreground","bundle_background"),
    "field":("id","bundle"),
    "face":("id","name","key"),
    "deck_box":("id","name","small","medium","o_medium","r_medium","large","o_large","r_large"),
}

def positive(value,optional=False):
    if value is None and optional:return None
    if type(value) is not int or not 0<value<=2147483647:raise ValueError("Invalid numeric resource identity.")
    return value

def bundle(value):
    if not isinstance(value,str) or not HEX.fullmatch(value):raise ValueError("Invalid bundle reference.")
    return value.lower()

def label(value):
    if not isinstance(value,str) or not value.strip() or len(value)>250 or any(ord(x)<32 for x in value):raise ValueError("Invalid resource label.")
    return value.strip()

def inspect_catalog(source):
    source=Path(source).resolve(strict=True)
    if not source.is_file() or source.stat().st_size>512*1024**2:raise ValueError("Invalid or oversized SQLite snapshot.")
    cards=[];resources=[]
    with closing(sqlite3.connect(source.as_uri()+"?mode=ro",uri=True,timeout=3)) as db:
        db.execute("PRAGMA query_only=ON")
        db.execute("PRAGMA trusted_schema=OFF")
        db.execute("BEGIN")
        tables={n for n,t in db.execute("SELECT name,type FROM sqlite_master") if t=="table"}
        if "card" not in tables or "sleeve" not in tables:raise ValueError("Select the resource database, not the personal settings database.")
        for table,fields in SPECS.items():
            if table not in tables:continue
            present={row[1] for row in db.execute('PRAGMA table_info("'+table+'")')}
            if not set(fields)<=present:raise ValueError("Unsupported catalog schema: "+table)
            query="SELECT "+",".join('"'+f+'"' for f in fields)+' FROM "'+table+'" ORDER BY id LIMIT 100001'
            seen=set()
            for row in db.execute(query):
                if len(seen)>=100000:raise ValueError("Too many records.")
                record=dict(zip(fields,row))
                ident=positive(record["id"])
                if ident in seen:raise ValueError("Duplicate resource ID.")
                seen.add(ident)
                if table=="card":
                    cards.append({"cardId":ident,"name":label(record["name"]),"bundle":bundle(record["bundle"]),
                        "artId":positive(record["art_id"],True),"overframeBaseId":positive(record["overframe_base_id"],True),
                        "cardType":label(record["card_type"]) if record["card_type"] else ""})
                else:
                    keys=[f for f in fields if f not in ("id","name","key")]
                    refs=[bundle(record[f]) for f in keys]
                    resources.append({"kind":table,"id":ident,"name":label(record["name"]) if "name" in record else "",
                        "bundles":refs})
        if not cards:raise ValueError("Empty card catalog.")
    return {"cards":cards,"resources":resources}

def import_registration_ids(source,cards):
    """Read existing registration records only when card ID and bundle both agree."""
    path=Path(source).resolve(strict=True)
    if not path.is_file() or path.stat().st_size>512*1024**2:raise ValueError("Invalid local state database.")
    with closing(sqlite3.connect(path.as_uri()+"?mode=ro",uri=True,timeout=3)) as db:
        db.execute("PRAGMA query_only=ON")
        db.execute("PRAGMA trusted_schema=OFF")
        fields={row[1] for row in db.execute("PRAGMA table_info(card_state)")}
        if not {"id","art_id","overframe_base_id","overframe_bundle"}<=fields:
            raise ValueError("Unsupported registration-state schema.")
        rows=list(db.execute("SELECT id, art_id, overframe_base_id, overframe_bundle FROM card_state WHERE art_id>0 AND overframe_base_id>0 LIMIT 100001"))
    if len(rows)>100000:raise ValueError("Too many registration records.")
    known={c["cardId"]:c for c in cards}
    verified={}
    for ident,art,base,ref in rows:
        c=known.get(ident)
        if not c or not isinstance(ref,str) or ref.lower()!=c["bundle"]:continue
        art,base=positive(art),positive(base)
        if ident in verified and verified[ident]!=(art,base):raise ValueError("Conflicting local registrations.")
        if (c.get("artId") not in (None,art) or c.get("overframeBaseId") not in (None,base)):
            raise ValueError("Registration conflicts with existing catalog.")
        verified[ident]=(art,base)
    return verified
