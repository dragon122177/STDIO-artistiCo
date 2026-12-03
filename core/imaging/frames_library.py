"""Bounded local frame discovery, no inherited editing engine."""
from pathlib import Path
import re, struct
KINDS=("Effect","Fusion","Link","Normal","PendulumEffect","PendulumFusion","PendulumNormal","PendulumRitual","PendulumSynchro","PendulumToken","PendulumXyz","Ritual","Spell","Synchro","Token","Trap","Xyz")
NAMES=frozenset(k+".png" for k in KINDS)|frozenset("OfGradient"+k+".png" for k in KINDS)
def valid_frame(path):
    path=Path(path)
    if path.name not in NAMES or path.is_symlink() or not path.is_file() or not 33<=path.stat().st_size<=4*1024*1024:return False
    with path.open("rb") as f:header=f.read(24)
    return header[:16]==b"\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR" and struct.unpack(">II",header[16:24])==(704,1024)
def discover(folder):
    folder=Path(folder)
    if not folder.is_dir():return []
    return [p for p in sorted(folder.iterdir()) if valid_frame(p)]
