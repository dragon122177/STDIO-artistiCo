"""Build-time class database acquisition and synthetic reader fixtures."""
import hashlib,sys
from pathlib import Path
from urllib.request import urlopen
from core.resources.reader_selftest import bundle_bytes,bc7_block

URL="https://raw.githubusercontent.com/nesrak1/UABEA/057e2f6ae67ebc94a38faca9f946f8577162fa99/ReleaseFiles/classdata.tpk"
BLOB="a68aff1288d95bd6a58ec6ad99813ea9c59e0abc"

def prepare(folder):
    folder=Path(folder)
    with urlopen(URL,timeout=60) as response:raw=response.read(289606)
    if len(raw)!=289605 or hashlib.sha1(b"blob "+str(len(raw)).encode()+b"\0"+raw).hexdigest()!=BLOB:
        raise ValueError("Unexpected class database; refuse build.")
    (folder/"classdata.tpk").write_bytes(raw)
    fixtures=folder/"fixtures";fixtures.mkdir(exist_ok=True)
    (fixtures/"rgba.bundle").write_bytes(bundle_bytes(4,bytes((255,0,0,255))*16,False))
    (fixtures/"bc7.bundle").write_bytes(bundle_bytes(25,bc7_block(),True))

if __name__=="__main__":prepare(sys.argv[1])
