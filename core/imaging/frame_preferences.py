"""Type-based default frame preferences, separate from artwork projects."""
import json,os,re
from pathlib import Path
from core.imaging.frames_library import KINDS,NAMES
from core.catalog.library import save_json

STEMS=frozenset(Path(n).stem for n in NAMES)
TYPE_KEYS={re.sub(r"[^a-z0-9]","",k.casefold()):k for k in KINDS}
TYPE_KEYS.update({"xyzpendulum":"PendulumXyz","fusionpendulum":"PendulumFusion","synchropendulum":"PendulumSynchro","ritualpendulum":"PendulumRitual","normalpendulum":"PendulumNormal","effectpendulum":"PendulumEffect","tokenpendulum":"PendulumToken"})

def card_kind(card):
    label=(card or {}).get("cardType","")
    if not isinstance(label,str):return None
    return TYPE_KEYS.get(re.sub(r"[^a-z0-9]","",label.casefold()))

def default_path():
    return Path(os.environ.get("LOCALAPPDATA") or Path.home()/".local/share")/"VHStudioArt"/"frame-defaults.json"

class FrameDefaults:
    def __init__(self,path):
        self.path=Path(path);self.values={}
        if self.path.exists():
            if self.path.stat().st_size>65536:raise ValueError("Frame defaults file too large.")
            doc=json.loads(self.path.read_text(encoding="utf-8"))
            if not isinstance(doc,dict) or doc.get("schema")!=1 or not isinstance(doc.get("defaults"),dict):raise ValueError("Invalid frame defaults.")
            self.values=doc["defaults"]
            if any(k not in KINDS or not isinstance(v,str) or v not in STEMS|{""} for k,v in self.values.items()):raise ValueError("Invalid default frame entry.")
    def choose(self,card,available):
        kind=card_kind(card)
        if kind is None:return None
        chosen=self.values.get(kind,kind)
        # Explicit blank is a user preference. A missing asset is not blank.
        if chosen=="" or chosen in available:return chosen
        return None
    def remember(self,card,style):
        kind=card_kind(card)
        if kind is None or style not in STEMS|{""}:raise ValueError("A known card type and library frame are required.")
        values={**self.values,kind:style}
        save_json(self.path,{"schema":1,"defaults":values});self.values=values
    def reset(self,card):
        kind=card_kind(card)
        if kind is None:raise ValueError("A known card type is required.")
        values={k:v for k,v in self.values.items() if k!=kind}
        save_json(self.path,{"schema":1,"defaults":values});self.values=values
