"""Independent read-only inventory; IDs do not establish resource types."""
import hashlib, json, os, re, tempfile
from pathlib import Path

def refresh(root, store, full=False):
    root, store = Path(root).resolve(strict=True), Path(store).resolve()
    if not root.is_dir() or store == root or root in store.parents:
        raise ValueError("Select a resource folder and keep catalog outside it.")
    dest = store / (hashlib.sha256(os.fsencode(str(root))).hexdigest()+".json")
    old = json.loads(dest.read_text(encoding="utf-8")) if dest.exists() else None
    if old is not None and (old.get("schema")!=1 or old.get("root")!=str(root)):
        raise ValueError("Invalid snapshot.")
    previous = old["files"] if old else {}
    files = {}
    for folder in sorted(root.iterdir()):
        if not re.fullmatch("[0-9a-fA-F]{2}",folder.name) or folder.is_symlink() or getattr(folder,"is_junction",lambda:False)() or not folder.is_dir():
            continue
        for p in sorted(folder.iterdir()):
            key=p.name.lower()
            if not re.fullmatch("[0-9a-f]{8}",key) or key[:2]!=folder.name.lower() or p.is_symlink() or not p.is_file():
                continue
            before=p.stat()
            with p.open("rb") as stream:
                if stream.read(8)!=b"UnityFS\0": continue
                if key in files: raise ValueError("Duplicate resource: "+key)
                cached=previous.get(key,{})
                if not full and cached.get("size")==before.st_size and cached.get("mtime")==before.st_mtime_ns and re.fullmatch("[0-9a-f]{64}",cached.get("hash","")):
                    digest=cached["hash"]
                else:
                    stream.seek(0)
                    digest=hashlib.file_digest(stream,"sha256").hexdigest()
            after=p.stat()
            if (before.st_size,before.st_mtime_ns)!=(after.st_size,after.st_mtime_ns):
                raise RuntimeError("Resource changed during scan: "+key)
            files[key]={"size":before.st_size,"mtime":before.st_mtime_ns,"hash":digest}
    if not files: raise ValueError("No matching resources; prior catalog retained.")
    report={"total":len(files),"new":sorted(files.keys()-previous.keys()) if old else [],"changed":sorted(k for k in files.keys()&previous.keys() if files[k]["hash"]!=previous[k]["hash"]),"missing":sorted(previous.keys()-files.keys()),"baseline":old is None}
    store.mkdir(parents=True,exist_ok=True)
    fd,tmp=tempfile.mkstemp(dir=store,prefix=".catalog-")
    try:
        with os.fdopen(fd,"w",encoding="utf-8") as stream:
            json.dump({"schema":1,"root":str(root),"files":files},stream)
            stream.flush()
            os.fsync(stream.fileno())
        os.replace(tmp,dest)
    finally:
        if os.path.exists(tmp): os.unlink(tmp)
    return files,report
