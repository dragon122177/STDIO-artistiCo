"""Transient registry snapshot. Status is not mod ownership or install provenance."""
from pathlib import Path
from core.transactions.resource_transaction import profile,target

STATUSES=("registered_canvas","orphan_candidate","registered_non_canvas","ordinary_texture","base_conflict","identity_conflict","ambiguous_texture","missing_local","unreadable","changed_during_scan")
FILTERS=("reg_all","reg_registered_canvas","reg_orphan_candidate","reg_registered_non_canvas","reg_ordinary_texture","reg_conflict","reg_unavailable","reg_unknown","reg_saved")
GROUPS={
    "reg_conflict":frozenset(("reg_base_conflict","reg_identity_conflict","reg_ambiguous_texture")),
    "reg_unavailable":frozenset(("reg_missing_local","reg_unreadable","reg_changed_during_scan"))
}

def signature(card):
    return (card["cardId"],card["bundle"],card.get("artId"),card.get("overframeBaseId"))

def stamp(path):
    s=path.stat()
    return (s.st_size,s.st_mtime_ns)

class RegistrySnapshot:
    def __init__(self,report):
        self.root=report["root"];self.gate=report["gate"]
        self.gate_stamp=tuple(report["gate_stamp"])
        self.rows={}
        for row in report["rows"]:
            key=(row["cardId"],row["bundle"],row.get("expectedArtId"),row.get("expectedBaseId"))
            if key in self.rows or row["status"] not in STATUSES:raise ValueError("Invalid or duplicate audit result.")
            self.rows[key]=row["status"]
    def valid_for(self,locations):
        if not locations:return False
        try:
            root=profile(locations[0])
            return root==Path(self.root) and stamp(target(root,self.gate,self.gate))==self.gate_stamp
        except (OSError,ValueError):return False
    def status(self,row):
        if row.get("package"):return "reg_saved" if row.get("card") else ""
        card=row.get("card")
        if not card:return ""
        status=self.rows.get(signature(card))
        return "reg_"+status if status else "reg_unknown"

def status_for(row,snapshot=None):
    if snapshot is not None:return snapshot.status(row)
    if row.get("card"):return "reg_saved" if row.get("package") else "reg_unknown"
    return ""

def matches(status,filter_key):
    return filter_key=="reg_all" or status==filter_key or status in GROUPS.get(filter_key,())
