"""Local replacement transactions for ordinary resource ZIPs.

All backups and journals are private. No new resource creation, shared
registration rewrite, or writes to fallback roots are supported here.
"""
from contextlib import contextmanager
from datetime import datetime,timezone
from pathlib import Path
import hashlib,json,os,re,shutil,tempfile,uuid,zipfile
from core.resources.asset_reader import IDENT,LIMIT
from core.transactions.collection_export import forbidden_roots
from core.catalog.library import archive_entries,save_json
from core.overframes.registration import KNOWN
from core.transactions.animation_package import direct_metadata,check_original

TXID=re.compile(r"[0-9]{8}T[0-9]{12}Z-[0-9a-f]{12}")
HASH=re.compile(r"[0-9a-f]{64}")
MAX_TOTAL=2*1024**3

def sha(path):
    with Path(path).open("rb") as stream:return hashlib.file_digest(stream,"sha256").hexdigest()

def profile(root):
    p=Path(root).resolve(strict=True)
    if not p.is_dir() or p.name!="0000":raise ValueError("Select the installed profile's 0000 folder.")
    return p

def target(root,ref,gate=None):
    if not isinstance(ref,str) or not IDENT.fullmatch(ref) or (ref in KNOWN and ref!=gate):
        raise ValueError("Invalid or reserved registration resource ID.")
    p=root/ref[:2]/ref
    # Refuse links/junctions (including aliases that resolve outside their expected location).
    if p.is_symlink() or p.parent.is_symlink() or p.resolve(strict=True)!=p or not p.is_file():
        raise ValueError("Resource is missing or redirects: "+ref)
    if not 8<=p.stat().st_size<=LIMIT:raise ValueError("Invalid resource size: "+ref)
    with p.open("rb") as stream:
        if stream.read(8)!=b"UnityFS\0":raise ValueError("Unexpected installed resource header: "+ref)
    return p

def source_entries(z):
    items=archive_entries(z)
    result={};prefixes=set()
    for name,info in items.items():
        if name=="manifest.json" or name.lower().endswith((".txt",".md")):continue
        parts=name.split("/")
        ref=parts[-1].lower()
        if len(parts)<2 or not IDENT.fullmatch(ref) or parts[-2].lower()!=ref[:2] or ref in KNOWN or ref in result:
            raise ValueError("Invalid, duplicate or reserved bundle: "+name)
        prefixes.add(tuple(s.casefold() for s in parts[:-2]))
        if not 8<=info.file_size<=LIMIT:raise ValueError("Invalid package resource size.")
        with z.open(info) as stream:
            if stream.read(8)!=b"UnityFS\0":raise ValueError("Invalid package resource header.")
        result[ref]=info
    if not result or len(prefixes)!=1:raise ValueError("Expected a single resource tree.")
    return result

def preview(package,root):
    root=profile(root)
    with zipfile.ZipFile(package) as z:
        refs=source_entries(z)
        total=sum(i.file_size for i in refs.values())
        if total>MAX_TOTAL:raise ValueError("Package exceeds transaction limit.")
        meta=direct_metadata(z,refs)
        for ref in refs:
            dest=target(root,ref)
            if meta:check_original(dest,meta["files"][ref])
        return {"count":len(refs),"bytes":total,"package_hash":sha(package),"root":str(root)}

@contextmanager
def lock(store):
    store.mkdir(parents=True,exist_ok=True)
    path=store/"operation.lock"
    try:fd=os.open(path,os.O_CREAT|os.O_EXCL|os.O_WRONLY)
    except FileExistsError:raise RuntimeError("Another operation or interrupted process holds the lock. Check the journal before removing a stale lock.")
    try:
        with os.fdopen(fd,"w") as f:f.write(str(os.getpid()))
        yield
    finally:path.unlink(missing_ok=True)

def valid_store(store,root):
    store=Path(store).resolve()
    if any(store==p or p in store.parents for p in forbidden_roots([root])):raise ValueError("Backup store must be outside installed resources.")
    return store

def replace_verified(dest,source,expected_current,expected_new):
    if sha(dest)!=expected_current:raise ValueError("Installed resource changed: "+dest.name)
    if sha(source)!=expected_new:raise ValueError("Staged resource hash mismatch.")
    fd,name=tempfile.mkstemp(prefix=".vh-stage-",dir=dest.parent)
    tmp=Path(name)
    try:
        with os.fdopen(fd,"wb") as out,source.open("rb") as inp:
            shutil.copyfileobj(inp,out);out.flush();os.fsync(out.fileno())
        if sha(tmp)!=expected_new or sha(dest)!=expected_current:raise ValueError("Pre-replace verification failed.")
        os.replace(tmp,dest)
        if sha(dest)!=expected_new:raise ValueError("Post-replace verification failed.")
    finally:tmp.unlink(missing_ok=True)

def record_path(store,txid):
    if not isinstance(txid,str) or not TXID.fullmatch(txid):raise ValueError("Invalid transaction identifier.")
    return store/txid

def read_record(folder,root):
    path=folder/"journal.json"
    if path.stat().st_size>8*1024**2:raise ValueError("Oversized transaction journal.")
    data=json.loads(path.read_text(encoding="utf-8"))
    if data.get("schema")!=1 or data.get("root")!=str(root) or data.get("id")!=folder.name:raise ValueError("Transaction belongs to another profile.")
    items=data.get("items")
    if not isinstance(items,list) or not 1<=len(items)<=20000:raise ValueError("Invalid transaction records.")
    gate=data.get("gate")
    if gate is not None and (not isinstance(gate,str) or not IDENT.fullmatch(gate) or data.get("kind") not in ("overframes","restore_batch","gate_only") or items[-1].get("bundle")!=gate):
        raise ValueError("Invalid registration journal.")
    refs=set()
    for row in items:
        ref=row["bundle"]
        if not IDENT.fullmatch(ref) or ref in refs or (ref in KNOWN and ref!=gate) or not HASH.fullmatch(row["before"]) or not HASH.fullmatch(row["after"]):
            raise ValueError("Invalid transaction item.")
        refs.add(ref)
    return data

def write_state(folder,data,state):
    data["state"]=state
    save_json(folder/"journal.json",data)

def list_transactions(store,root):
    root=profile(root);store=valid_store(store,root)
    if not store.exists():return []
    result=[]
    for p in sorted(store.iterdir(),reverse=True):
        if not p.is_dir() or not TXID.fullmatch(p.name) or not (p/"journal.json").is_file():continue
        try:
            data=read_record(p,root)
            if data["state"] in ("prepared","applying","applied","restoring","recovery_required"):
                result.append({"id":data["id"],"state":data["state"],"count":len(data["items"]),"label":data.get("label","")})
        except (ValueError,KeyError,OSError):continue
    return result

def rollback(folder,data,root):
    # Verify all records before any restore, and refuse unknown third-party edits.
    for row in data["items"]:
        dest=target(root,row["bundle"],data.get("gate"))
        before=folder/"before"/row["bundle"]
        if sha(before)!=row["before"] or sha(dest) not in (row["before"],row["after"]):
            raise ValueError("Restore conflict or damaged backup: "+row["bundle"])
    write_state(folder,data,"restoring")
    for row in reversed(data["items"]):
        dest=target(root,row["bundle"],data.get("gate"))
        if sha(dest)==row["before"]:continue
        replace_verified(dest,folder/"before"/row["bundle"],row["after"],row["before"])
    write_state(folder,data,"restored")

def apply_zip(package,root,store,expected_hash):
    root=profile(root);store=valid_store(store,root)
    package=Path(package).resolve(strict=True)
    if package.suffix.lower()!=".zip" or sha(package)!=expected_hash:raise ValueError("Package changed since preview.")
    with lock(store):
        # Unresolved earlier operations must be restored first.
        if any(r["state"]!="applied" for r in list_transactions(store,root)):
            raise RuntimeError("Recover the interrupted transaction before applying another.")
        txid=datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")+"-"+uuid.uuid4().hex[:12]
        folder=record_path(store,txid);folder.mkdir()
        data={"schema":1,"id":txid,"root":str(root),"label":package.name,"package_sha256":expected_hash,"items":[]}
        try:
            (folder/"before").mkdir();(folder/"after").mkdir()
            with zipfile.ZipFile(package) as z:
                refs=source_entries(z)
                meta=direct_metadata(z,refs)
                if sum(i.file_size for i in refs.values())>MAX_TOTAL:raise ValueError("Transaction exceeds 2 GiB.")
                for ref,info in sorted(refs.items()):
                    dest=target(root,ref)
                    before=folder/"before"/ref;after=folder/"after"/ref
                    original=sha(dest)
                    if meta:check_original(dest,meta["files"][ref])
                    shutil.copyfile(dest,before)
                    if sha(before)!=original or sha(dest)!=original:raise ValueError("Installed resource changed during backup.")
                    with z.open(info) as inp,after.open("xb") as out:
                        shutil.copyfileobj(inp,out);out.flush();os.fsync(out.fileno())
                    if after.stat().st_size!=info.file_size:raise ValueError("Incomplete staged resource.")
                    data["items"].append({"bundle":ref,"before":original,"after":sha(after)})
            if sha(package)!=expected_hash:raise ValueError("Package changed during preparation.")
            for row in data["items"]:
                if sha(target(root,row["bundle"],data.get("gate")))!=row["before"]:raise ValueError("Resource changed after backup.")
            write_state(folder,data,"prepared")
        except BaseException:
            shutil.rmtree(folder);raise
        try:
            write_state(folder,data,"applying")
            for row in data["items"]:
                if row["before"]!=row["after"]:
                    replace_verified(target(root,row["bundle"],data.get("gate")),folder/"after"/row["bundle"],row["before"],row["after"])
            write_state(folder,data,"applied")
        except BaseException as error:
            try:rollback(folder,data,root)
            except BaseException as restore_error:
                write_state(folder,data,"recovery_required")
                raise RuntimeError("Apply failed; recovery required for "+txid+": "+str(restore_error)) from error
            raise RuntimeError("Apply failed; original resources restored.") from error
        return txid,len(data["items"])

def restore(root,store,txid):
    root=profile(root);store=valid_store(store,root)
    with lock(store):
        folder=record_path(store,txid)
        data=read_record(folder,root)
        if data.get("state") not in ("prepared","applying","applied","restoring","recovery_required"):raise ValueError("Transaction is not restorable.")
        if data["state"]=="applied":
            refs={r["bundle"] for r in data["items"]}
            for other in list_transactions(store,root):
                if other["id"]<=txid:continue
                newer=read_record(record_path(store,other["id"]),root)
                if refs.intersection(r["bundle"] for r in newer["items"]):
                    raise ValueError("Newer overlapping operation must be restored first.")
        try:rollback(folder,data,root)
        except BaseException:
            write_state(folder,data,"recovery_required");raise
        return len(data["items"])


def apply_prepared(root,store,gate,changes,label,kind="overframes",guard=None):
    """Apply only internally built, verified changes with the registry written last.
    changes: ordered (bundle ID, original SHA256, new bytes), gate last.
    """
    root=profile(root);store=valid_store(store,root)
    if kind not in ("overframes","restore_batch","gate_only") or (gate is None and kind in ("overframes","gate_only")) or (gate is not None and (not isinstance(gate,str) or not IDENT.fullmatch(gate))):raise ValueError("Invalid registration identity.")
    changes=list(changes)
    if kind=="gate_only" and (len(changes)!=1 or changes[0][0]!=gate):raise ValueError("Gate-only operation must contain exactly the registry.")
    if not (2 if kind=="overframes" else 1)<=len(changes)<=20000 or (gate is not None and changes[-1][0]!=gate) or len({r[0] for r in changes})!=len(changes):
        raise ValueError("Invalid overframe transaction layout.")
    if sum(len(r[2]) for r in changes)>MAX_TOTAL:raise ValueError("Overframe changes exceed 2 GiB.")
    with lock(store):
        if guard is not None:guard()
        if any(r["state"]!="applied" for r in list_transactions(store,root)):
            raise RuntimeError("Recover interrupted transactions first.")
        txid=datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")+"-"+uuid.uuid4().hex[:12]
        folder=record_path(store,txid);folder.mkdir()
        data={"schema":1,"id":txid,"root":str(root),"label":label,"kind":kind,"gate":gate,"items":[]}
        try:
            (folder/"before").mkdir();(folder/"after").mkdir()
            for ref,expected,raw in changes:
                dest=target(root,ref,gate)
                if not HASH.fullmatch(expected) or not 8<=len(raw)<=LIMIT or not raw.startswith(b"UnityFS\0"):
                    raise ValueError("Invalid prepared resource.")
                if sha(dest)!=expected:raise ValueError("Resource changed since preparation: "+ref)
                before=folder/"before"/ref;after=folder/"after"/ref
                with dest.open("rb") as inp,before.open("xb") as out:
                    shutil.copyfileobj(inp,out);out.flush();os.fsync(out.fileno())
                if sha(before)!=expected or sha(dest)!=expected:raise ValueError("Backup verification failed.")
                with after.open("xb") as out:
                    out.write(raw);out.flush();os.fsync(out.fileno())
                new=hashlib.sha256(raw).hexdigest()
                if sha(after)!=new:raise ValueError("Staging verification failed.")
                data["items"].append({"bundle":ref,"before":expected,"after":new})
            for row in data["items"]:
                if sha(target(root,row["bundle"],gate))!=row["before"]:raise ValueError("Resource changed after backup.")
            write_state(folder,data,"prepared")
        except BaseException:
            shutil.rmtree(folder);raise
        try:
            write_state(folder,data,"applying")
            for row in data["items"]:
                if row["before"]!=row["after"]:
                    replace_verified(target(root,row["bundle"],gate),folder/"after"/row["bundle"],row["before"],row["after"])
            write_state(folder,data,"applied")
        except BaseException as error:
            try:rollback(folder,data,root)
            except BaseException as recovery:
                write_state(folder,data,"recovery_required")
                raise RuntimeError("Overframe recovery required: "+txid+" "+str(recovery)) from error
            raise RuntimeError("Overframe apply failed; previous bytes restored.") from error
        return txid,len(changes)-(1 if kind=="overframes" else 0)
