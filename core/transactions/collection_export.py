"""Export explicitly selected local bundles without editing the installed source."""
from pathlib import Path
import hashlib, os, re, shutil, tempfile, zipfile
from core.resources.asset_reader import locate, IDENT, LIMIT

MAX_TOTAL=2*1024**3
MAX_ITEMS=20000

def clean_name(value):
    value=str(value).strip()
    if not value or len(value)>120 or value in (".","..") or value.endswith((" ",".")) or re.search(r'[<>:"/\\|?*\x00-\x1f]',value):
        raise ValueError("Invalid collection name.")
    if re.fullmatch(r"(?i:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])",value.split(".")[0]):
        raise ValueError("Reserved collection name.")
    return value

def plan(rows):
    refs={}
    for row in rows:
        if row.get("package"):raise ValueError("Use collection export for imported packages.")
        card=row.get("card")
        if card and (card.get("artId") or card.get("overframeBaseId")):
            raise ValueError("Known overframe registration: use .overframes export instead of raw bundle export.")
        label=" ".join(str(row.get("name") or row.get("id") or "").split())[:250]
        for ref in row["bundle"].split(","):
            ref=ref.strip().lower()
            if not IDENT.fullmatch(ref):raise ValueError("Missing or invalid resource reference.")
            refs.setdefault(ref,set()).add(label)
        if len(refs)>MAX_ITEMS:raise ValueError("Too many selected resources.")
    if not refs:raise ValueError("Select at least one resource.")
    return {key:sorted(names) for key,names in sorted(refs.items())}

def forbidden_roots(locations):
    result=[]
    for p in locations:
        p=Path(p).resolve()
        result.append(p)
        for ancestor in p.parents:
            if ancestor.name.casefold() in ("localdata","streamingassets","masterduel_data"):
                result.append(ancestor.parent if ancestor.name.casefold()!="streamingassets" else ancestor.parent.parent)
    return result

def checked_destination(destination,blocked):
    p=Path(destination).resolve()
    if p.exists():raise FileExistsError("Choose a new output path.")
    if any(p==Path(q).resolve() or Path(q).resolve() in p.parents for q in blocked):
        raise ValueError("Export outside installed resources and application directories.")
    if not p.parent.is_dir():raise ValueError("Output parent does not exist.")
    return p

def sha(path):
    with path.open("rb") as f:return hashlib.file_digest(f,"sha256").hexdigest()

def fingerprint(path):
    info=path.stat()
    return (info.st_size,info.st_mtime_ns,info.st_ino)

def copy_checked(source,dest):
    before=fingerprint(source)
    if not 8<=before[0]<=LIMIT:raise ValueError("Invalid source size.")
    digest=hashlib.sha256()
    count=0
    dest.parent.mkdir(parents=True,exist_ok=True)
    with source.open("rb") as a,dest.open("xb") as b:
        while chunk:=a.read(1024*1024):
            count+=len(chunk)
            if count>before[0]:raise ValueError("Source grew during export.")
            digest.update(chunk);b.write(chunk)
        b.flush();os.fsync(b.fileno())
    if count!=before[0] or fingerprint(source)!=before or sha(source)!=digest.hexdigest() or sha(dest)!=digest.hexdigest():
        raise ValueError("Source changed or copy verification failed.")
    return count,digest.hexdigest(),before

def export_selected(rows,primary,destination,collection,as_zip=True,blocked=()):
    """Stage complete, byte-identical copies before publishing; never use fallback assets."""
    collection=clean_name(collection)
    primary=Path(primary).resolve(strict=True)
    if primary.name.casefold()!="0000" or not primary.is_dir():
        raise ValueError("Connect the installed profile's 0000 directory first.")
    refs=plan(rows)
    destination=checked_destination(destination,[*blocked,*forbidden_roots([primary])])
    if as_zip and destination.suffix.lower()!=".zip":raise ValueError("ZIP extension required.")
    sources={ref:locate(ref,[primary]) for ref in refs}
    if sum(p.stat().st_size for p in sources.values())>MAX_TOTAL:raise ValueError("Export exceeds 2 GiB.")
    with tempfile.TemporaryDirectory(prefix="vh-export-",dir=destination.parent) as tmp:
        stage=Path(tmp)/"payload";stage.mkdir()
        total=0;records={}
        for ref,source in sources.items():
            target=stage/"0000"/ref[:2]/ref
            count,digest,before=copy_checked(source,target)
            total+=count
            if total>MAX_TOTAL:raise ValueError("Export exceeds 2 GiB.")
            records[ref]=(digest,before)
        # Detect edits made after an earlier file was copied.
        for ref,source in sources.items():
            digest,before=records[ref]
            if fingerprint(source)!=before or sha(source)!=digest:raise ValueError("Resource changed during collection export.")
        lines=[collection,"VCVH mods","","Bundle | Name",""]
        lines.extend(ref+" "+ " / ".join(names) for ref,names in refs.items())
        (stage/"exported_cards.txt").write_text("\n".join(lines)+"\n",encoding="utf-8")
        if as_zip:
            archive=Path(tmp)/"collection.zip"
            with zipfile.ZipFile(archive,"x",zipfile.ZIP_DEFLATED,compresslevel=3,allowZip64=True) as z:
                for path in sorted(stage.rglob("*")):
                    if path.is_file():z.write(path,path.relative_to(stage).as_posix())
            with zipfile.ZipFile(archive) as z:
                expected={"exported_cards.txt",*("0000/"+k[:2]+"/"+k for k in refs)}
                if set(z.namelist())!=expected or z.testzip() is not None:raise ValueError("ZIP verification failed.")
                for ref,(digest,_) in records.items():
                    with z.open("0000/"+ref[:2]+"/"+ref) as stream:
                        if hashlib.file_digest(stream,"sha256").hexdigest()!=digest:raise ValueError("ZIP hash mismatch.")
            # Exclusive creation protects existing files even after preflight.
            with destination.open("xb") as out:
                try:
                    with archive.open("rb") as inp:shutil.copyfileobj(inp,out)
                    out.flush();os.fsync(out.fileno());out.close()
                    if sha(destination)!=sha(archive):raise ValueError("Final ZIP copy mismatch.")
                except BaseException:
                    out.close();destination.unlink(missing_ok=True);raise
        else:
            destination.mkdir() # exclusive; never merge into an existing directory
            try:
                for child in stage.iterdir():
                    if child.is_dir():shutil.copytree(child,destination/child.name)
                    else:shutil.copy2(child,destination/child.name)
                for ref,(digest,_) in records.items():
                    if sha(destination/"0000"/ref[:2]/ref)!=digest:raise ValueError("Folder hash mismatch.")
            except BaseException:
                shutil.rmtree(destination);raise
    return len(refs)
