"""Compatibility checks for the optional VH direct animation distribution metadata."""
import hashlib,json,re
from pathlib import Path
from zipfile import ZipFile

HEX=re.compile("[0-9a-f]{8}")
H16=re.compile("[0-9a-f]{16}")
H64=re.compile("[0-9a-f]{64}")
MAX_METADATA=4*1024**2

def stream_hash(z,entry):
    a,b=hashlib.sha1(),hashlib.sha256()
    with z.open(entry) as stream:
        while chunk:=stream.read(1024*1024):
            a.update(chunk);b.update(chunk)
    return a.hexdigest()[:16],b.hexdigest()

def direct_metadata(z,resources):
    """resources: bundle ID -> archive filename or ZipInfo. Reject unrecognized metadata."""
    if "manifest.json" not in z.namelist():return None
    info=z.getinfo("manifest.json")
    if info.file_size>MAX_METADATA:raise ValueError("Animation manifest exceeds limit.")
    doc=json.loads(z.read(info))
    if not isinstance(doc,dict) or doc.get("format")!="vh-direct-mod-1":
        raise ValueError("Unknown direct-resource manifest.")
    animations=doc.get("animations")
    files=doc.get("files")
    if not isinstance(animations,list) or not isinstance(files,list) or not 1<=len(animations)<=5000 or len(files)!=len(resources):
        raise ValueError("Incomplete animation metadata.")
    cards={}
    for entry in animations:
        ident=entry.get("id")
        if type(ident) is not int or not 1<=ident<=999999 or ident in cards:raise ValueError("Invalid animation ID.")
        name=entry.get("name")
        if not isinstance(name,str) or not name.strip() or len(name)>250 or any(ord(c)<32 for c in name):raise ValueError("Invalid animation name.")
        cards[ident]=name
    result={}
    owners=set()
    for item in files:
        member=item.get("path")
        if not isinstance(member,str) or not re.fullmatch(r"0000/[0-9a-f]{2}/[0-9a-f]{8}",member):
            raise ValueError("Invalid animation resource path.")
        ref=member[-8:];actual=resources.get(ref)
        if actual is None or ref in result or (actual.filename if hasattr(actual,"filename") else actual)!=member or member.split("/")[1]!=ref[:2]:
            raise ValueError("Animation manifest does not match ZIP paths.")
        owner=item.get("animation_id")
        if type(owner) is not int or owner not in cards:raise ValueError("Invalid resource owner.")
        old,new,full=(item.get(k) for k in ("original_sha1_16","modified_sha1_16","sha256"))
        if not all(isinstance(v,str) for v in (old,new,full)) or not H16.fullmatch(old) or not H16.fullmatch(new) or not H64.fullmatch(full):
            raise ValueError("Invalid animation hashes.")
        if stream_hash(z,actual)!=(new,full):raise ValueError("Animation ZIP content hash mismatch: "+ref)
        result[ref]={"original":old,"modified":new,"sha256":full,"owner":owner}
        owners.add(owner)
    if owners!=set(cards):raise ValueError("Animation has no resources.")
    return {"cards":cards,"files":result}

def check_original(path,record):
    with Path(path).open("rb") as stream:actual=hashlib.file_digest(stream,"sha1").hexdigest()[:16]
    if actual not in (record["original"],record["modified"]):
        raise ValueError("Animation resource has a different game version or another mod: "+Path(path).name)

def read_labels(z):
    """Legacy Installation.txt is advisory, never proves resource ownership."""
    if "Installation.txt" not in z.namelist() or z.getinfo("Installation.txt").file_size>MAX_METADATA:return {}
    lines=z.read("Installation.txt").decode("utf-8-sig",errors="replace").splitlines()
    result={}
    for line in lines:
        match=re.fullmatch(r"- (.{1,250}) \(ID: ([0-9]{1,6})\)",line.strip())
        if match:
            ident=int(match.group(2))
            if ident>0:result[ident]=match.group(1)
    return result
