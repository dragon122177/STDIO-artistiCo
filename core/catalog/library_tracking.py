"""Private favorites and read-only verification of local modification history."""
import json
from pathlib import Path
from core.catalog.library import save_json
from core.transactions.resource_transaction import TXID,read_record,profile,valid_store,target,sha

def favorite_key(row):
    card=row.get("card")
    if card:return "card:"+str(card["cardId"])+":"+card["bundle"]
    package=row.get("package")
    if package:return "package:"+package["category"]+":"+package["sha256"]
    return "resource:"+row.get("kind","unknown")+":"+row["id"]+":"+row["bundle"]

class Favorites:
    def __init__(self,path):
        self.path=Path(path);self.keys=set()
        if self.path.exists():
            if self.path.stat().st_size>8*1024**2:raise ValueError("Favorites file too large.")
            data=json.loads(self.path.read_text(encoding="utf-8"))
            if not isinstance(data,dict) or data.get("schema")!=1 or not isinstance(data.get("keys"),list) or len(data["keys"])>100000:raise ValueError("Invalid favorites file.")
            if not all(isinstance(k,str) and len(k)<=1024 for k in data["keys"]):raise ValueError("Invalid favorite identity.")
            self.keys=set(data["keys"])
    def update(self,rows,enabled):
        keys={favorite_key(r) for r in rows}
        result=self.keys|keys if enabled else self.keys-keys
        if len(result)>100000 or any(len(k)>1024 for k in result):raise ValueError("Favorites limit exceeded.")
        save_json(self.path,{"schema":1,"keys":sorted(result)})
        self.keys=result
    def contains(self,row):return favorite_key(row) in self.keys

def modification_index(root,store):
    root=profile(root);store=valid_store(store,root)
    if not store.exists():return {},0
    if (store/"operation.lock").exists():raise RuntimeError("Another transaction is active; check again when finished.")
    records={};errors=0
    for folder in sorted(store.iterdir(),reverse=True):
        if not folder.is_dir() or not TXID.fullmatch(folder.name):continue
        try:data=read_record(folder,root)
        except (ValueError,KeyError,OSError,TypeError):
            errors+=1;continue
        state=data.get("state")
        if state not in ("prepared","applying","applied","restoring","recovery_required"):continue
        for item in data["items"]:
            ref=item["bundle"]
            if ref==data.get("gate") or ref in records:continue
            if state!="applied":status="mod_recovery"
            else:
                try:
                    current=sha(target(root,ref))
                    if current!=item["after"]:status="mod_conflict"
                    elif data.get("kind")=="restore_batch":status="mod_restored_previous"
                    elif item["before"]==item["after"]:status="mod_no_change"
                    else:status="mod_verified"
                except (ValueError,OSError):status="mod_conflict"
            records[ref]={"status":status,"operation":data["id"],"kind":data.get("kind","zip")}
    if (store/"operation.lock").exists():raise RuntimeError("Transaction started during scan; retry.")
    return records,errors

def modification_status(row,index):
    if row.get("package"):return "mod_imported"
    refs=[r.strip().lower() for r in row["bundle"].split(",") if r.strip()]
    states=[index.get(r,{}).get("status","mod_unknown") for r in refs]
    for key in ("mod_recovery","mod_conflict"):
        if key in states:return key
    if states and all(k=="mod_verified" for k in states):return "mod_verified"
    if "mod_verified" in states:return "mod_partial"
    if states and all(k=="mod_restored_previous" for k in states):return "mod_restored_previous"
    if "mod_restored_previous" in states:return "mod_partial"
    if "mod_no_change" in states:return "mod_no_change"
    return "mod_unknown"

def card_type(row,types):
    card=row.get("card") or {}
    return card.get("cardType") or types.get((card.get("cardId"),card.get("bundle")),"")
