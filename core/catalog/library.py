"""Independent local collection library. Never extracts ZIP paths or modifies game resources."""
import csv, hashlib, io, json, os, re, shutil, stat, tempfile, zipfile
from datetime import datetime, timezone
from pathlib import Path
from core.catalog.sqlite_catalog import inspect_catalog, import_registration_ids
from core.transactions.animation_package import direct_metadata

MAX_ARCHIVE=2*1024**3
MAX_ENTRY=128*1024**2
MAX_MANIFEST=4*1024**2
HEX=re.compile(r"[0-9a-f]{8}")
DIGEST=re.compile(r"[0-9a-f]{64}")
CATEGORIES=("overframes","sleeves","accessories","animations","standard")
CARD_FIELDS=("cardId","name","bundle","artId","overframeBaseId")

def card_meta(raw):
    if not isinstance(raw,dict):raise ValueError("Invalid card record.")
    out={}
    for key in ("cardId","artId","overframeBaseId"):
        v=raw.get(key)
        if isinstance(v,str) and re.fullmatch(r"[0-9]{1,10}",v):v=int(v)
        if type(v) is not int or not 0<v<=2147483647:raise ValueError("Invalid "+key)
        out[key]=v
    name=raw.get("name")
    bundle=raw.get("bundle")
    if not isinstance(name,str) or not name.strip() or len(name)>250 or any(ord(c)<32 for c in name):raise ValueError("Invalid card name.")
    if not isinstance(bundle,str) or not HEX.fullmatch(bundle.lower()):raise ValueError("Invalid bundle ID.")
    out.update(name=name.strip(),bundle=bundle.lower())
    return out

def archive_entries(z):
    entries={}
    seen=set()
    total=0
    for item in z.infolist():
        name=item.filename
        parts=name.rstrip("/").split("/")
        if not name or len(name)>300 or "\\" in name or ":" in name or any(p in ("",".","..") or p.endswith((" ",".")) or any(ord(c)<32 for c in p) for p in parts):
            raise ValueError("Unsafe archive path.")
        mode=(item.external_attr>>16)&0xffff
        if stat.S_IFMT(mode) not in (0,stat.S_IFREG,stat.S_IFDIR) or item.flag_bits&1:
            raise ValueError("Unsupported archive entry.")
        key=name.rstrip("/").casefold()
        if key in seen:raise ValueError("Duplicate archive path.")
        seen.add(key)
        if item.is_dir():continue
        if item.file_size>MAX_ENTRY:raise ValueError("Archive entry exceeds size limit.")
        total+=item.file_size
        if total>MAX_ARCHIVE or len(entries)>=20000:raise ValueError("Archive exceeds limits.")
        entries[name]=item
    folded={n.casefold() for n in entries}
    for n in entries:
        parts=n.split("/")
        if any("/".join(parts[:i]).casefold() in folded for i in range(1,len(parts))):
            raise ValueError("Archive path collision.")
    return entries

def png(z,entries,name,applied=False):
    from PIL import Image
    if not isinstance(name,str) or name not in entries or not name.lower().endswith(".png") or entries[name].file_size>80*1024**2:
        raise ValueError("Missing or oversized PNG.")
    raw=z.read(entries[name])
    with Image.open(io.BytesIO(raw)) as im:
        if im.format!="PNG" or im.width*im.height>40_000_000 or max(im.size)>10000 or (applied and im.size!=(704,1024)):
            raise ValueError("Invalid image dimensions.")
        im.verify()
    return raw

def read_overframes(path,verify=True):
    with zipfile.ZipFile(path) as z:
        entries=archive_entries(z)
        if "manifest.json" not in entries or entries["manifest.json"].file_size>MAX_MANIFEST:raise ValueError("Missing or oversized manifest.")
        manifest=json.loads(z.read("manifest.json"))
        if not isinstance(manifest,dict) or manifest.get("formatVersion")!=1 or not isinstance(manifest.get("cards"),list) or not 1<=len(manifest["cards"])<=5000:
            raise ValueError("Unsupported overframe manifest.")
        ids=set();bundles=set();arts=set();used=set()
        for card in manifest["cards"]:
            meta=card_meta(card)
            if meta["cardId"] in ids or meta["bundle"] in bundles or meta["artId"] in arts:raise ValueError("Duplicate card, bundle or art ID.")
            ids.add(meta["cardId"]);bundles.add(meta["bundle"]);arts.add(meta["artId"])
            paths=[card.get("appliedPng")]
            has=card.get("hasEditLayer",False)
            if type(has) is not bool:raise ValueError("Invalid edit-layer marker.")
            if has:
                edit=card.get("editLayer")
                if not isinstance(edit,dict) or edit.get("version")!=1:raise ValueError("Unsupported edit layer.")
                for k in ("subjectPng","subjectMaskPng","backgroundPng"):
                    if edit.get(k):paths.append(edit[k])
                # Refuse unknown PNG references rather than silently drop layers.
                if any(k.endswith("Png") and k not in ("subjectPng","subjectMaskPng","backgroundPng") and v for k,v in edit.items()):
                    raise ValueError("Unsupported edit-layer image reference.")
            for i,p in enumerate(paths):
                if not isinstance(p,str) or p not in entries or p in used:raise ValueError("Invalid or repeated image reference.")
                used.add(p)
                if verify:png(z,entries,p,i==0)
        return manifest

def read_bundles(path):
    with zipfile.ZipFile(path) as z:
        entries=archive_entries(z)
        bundles={};roots=set()
        for name,item in entries.items():
            if name=="manifest.json" or name.lower().endswith((".txt",".md")):continue
            parts=name.split("/")
            if len(parts)<2 or not HEX.fullmatch(parts[-1].lower()) or parts[-2].lower()!=parts[-1][:2].lower():
                raise ValueError("Expected resource paths with a two-character folder and eight-character bundle ID.")
            key=parts[-1].lower()
            if key in bundles:raise ValueError("Duplicate bundle ID.")
            roots.add(tuple(p.casefold() for p in parts[:-2]))
            with z.open(item) as stream:
                if stream.read(8)!=b"UnityFS\0":raise ValueError("Invalid UnityFS resource header.")
            bundles[key]=name
        if not bundles or len(roots)!=1:raise ValueError("Missing bundles or multiple resource roots.")
        direct_metadata(z,bundles)
        return sorted(bundles)

def safe_output(path,writer):
    path=Path(path)
    with path.open("xb") as stream:
        try:writer(stream)
        except BaseException:
            stream.close();path.unlink(missing_ok=True);raise

def copy_new(src,dest):
    def write(stream):
        with Path(src).open("rb") as inp:shutil.copyfileobj(inp,stream)
    safe_output(dest,write)

def selected_overframe(source,card_id,dest):
    manifest=read_overframes(source)
    card=next((c for c in manifest["cards"] if card_meta(c)["cardId"]==card_id),None)
    if card is None:raise ValueError("Card not found in package.")
    paths=[card["appliedPng"]]
    if card.get("hasEditLayer"):
        paths.extend(card["editLayer"][k] for k in ("subjectPng","subjectMaskPng","backgroundPng") if card["editLayer"].get(k))
    def write(stream):
        with zipfile.ZipFile(source) as src,zipfile.ZipFile(stream,"w",zipfile.ZIP_DEFLATED) as out:
            out.writestr("manifest.json",json.dumps({**manifest,"cards":[card]},ensure_ascii=False,indent=2))
            for p in paths:out.writestr(p,src.read(p))
    safe_output(dest,write)

def write_overframe(dest,meta,image):
    meta=card_meta(meta)
    if image.size!=(704,1024):raise ValueError("Expected 704 x 1024 output.")
    path="cards/"+str(meta["cardId"])+"/applied.png"
    card={**meta,"appliedPng":path,"hasEditLayer":False}
    manifest={"formatVersion":1,"exportedAtUtc":datetime.now(timezone.utc).isoformat(),"exporterVersion":"VH Studio Art 0.1.4","cards":[card]}
    data=io.BytesIO();image.convert("RGBA").save(data,format="PNG")
    def write(stream):
        with zipfile.ZipFile(stream,"w",zipfile.ZIP_DEFLATED) as z:
            z.writestr("manifest.json",json.dumps(manifest,ensure_ascii=False,indent=2))
            z.writestr(path,data.getvalue())
    safe_output(dest,write)

def load_applied(source,card_id):
    from PIL import Image
    manifest=read_overframes(source,verify=False)
    card=next((c for c in manifest["cards"] if card_meta(c)["cardId"]==card_id),None)
    if card is None:raise ValueError("Card not found.")
    with zipfile.ZipFile(source) as z:
        raw=png(z,archive_entries(z),card["appliedPng"],True)
    with Image.open(io.BytesIO(raw)) as im:return im.convert("RGBA")

def read_csv(path):
    if Path(path).stat().st_size>16*1024**2:raise ValueError("Catalog CSV too large.")
    with open(path,encoding="utf-8-sig",newline="") as f:
        reader=csv.DictReader(f)
        if not reader.fieldnames or not set(CARD_FIELDS)<=set(reader.fieldnames):raise ValueError("CSV requires cardId,name,bundle,artId,overframeBaseId")
        records={}
        for row in reader:
            c=card_meta(row)
            if c["cardId"] in records:raise ValueError("Duplicate card ID.")
            records[c["cardId"]]=c
        if not records:raise ValueError("Empty catalog.")
    return list(records.values())

def save_json(path,value):
    path.parent.mkdir(parents=True,exist_ok=True)
    fd,tmp=tempfile.mkstemp(dir=path.parent,prefix=".library-")
    try:
        with os.fdopen(fd,"w",encoding="utf-8") as f:
            json.dump(value,f,ensure_ascii=False,indent=2);f.flush();os.fsync(f.fileno())
        os.replace(tmp,path)
    finally:
        if os.path.exists(tmp):os.unlink(tmp)

class Library:
    def __init__(self,root):
        self.root=Path(root)
        self.index=self.root/"index.json"
        self.packages=self.root/"packages"
        self.state=json.loads(self.index.read_text(encoding="utf-8")) if self.index.exists() else {"schema":1,"cards":[],"packages":[]}
        if self.state.get("schema")!=1:raise ValueError("Unsupported library index.")

    def import_registrations(self,path):
        db=self.state.get("database_catalog",{})
        cards=db.get("cards",[])
        if not cards:raise ValueError("Load the resource database first.")
        ids=import_registration_ids(path,cards)
        records=[{**c,"artId":ids[c["cardId"]][0],"overframeBaseId":ids[c["cardId"]][1]} if c["cardId"] in ids else c for c in cards]
        state={**self.state,"database_catalog":{**db,"cards":records}}
        save_json(self.index,state);self.state=state
        return len(ids)

    def import_database(self,path):
        source=Path(path).resolve(strict=True)
        incoming=inspect_catalog(source)
        previous={c["cardId"]:c for c in self.state.get("database_catalog",{}).get("cards",[])}
        for card in incoming["cards"]:
            old=previous.get(card["cardId"])
            if old and old["bundle"]==card["bundle"]:
                for key in ("artId","overframeBaseId"):
                    if card.get(key) is None:card[key]=old.get(key)
                if not card.get("cardType") and old.get("cardType") and old["name"]==card["name"] and old.get("artId")==card.get("artId"):
                    card["cardType"]=old["cardType"]
        state={**self.state,"database_catalog":incoming,"database_source":str(source)}
        save_json(self.index,state);self.state=state
        return len(incoming["cards"])+len(incoming["resources"])

    def refresh_database(self):
        path=self.state.get("database_source")
        if not path:raise ValueError("Link a resource database first.")
        return self.import_database(path)

    def import_catalog(self,path):
        incoming=read_csv(path)
        existing={c["cardId"]:card_meta(c) for c in self.state["cards"]}
        for c in incoming:
            if c["cardId"] in existing and existing[c["cardId"]]!=c:
                raise ValueError("Conflicting catalog metadata for "+str(c["cardId"]))
            existing[c["cardId"]]=c
        state={**self.state,"cards":list(existing.values())}
        save_json(self.index,state);self.state=state
        return len(incoming)

    def import_package(self,path,category):
        path=Path(path)
        if category not in CATEGORIES or not path.is_file() or path.stat().st_size>MAX_ARCHIVE:raise ValueError("Invalid package.")
        suffix=".overframes" if category=="overframes" else ".zip"
        if path.suffix.lower()!=suffix:raise ValueError("Unexpected package extension.")
        # Copy to a private staging file before validating; source remains untouched.
        self.packages.mkdir(parents=True,exist_ok=True)
        fd,tmp=tempfile.mkstemp(dir=self.packages,prefix=".import-",suffix=suffix)
        os.close(fd);tmp=Path(tmp)
        try:
            shutil.copyfile(path,tmp)
            if tmp.stat().st_size>MAX_ARCHIVE:raise ValueError("Package too large.")
            with tmp.open("rb") as f:digest=hashlib.file_digest(f,"sha256").hexdigest()
            if any(p["sha256"]==digest and p["category"]==category for p in self.state["packages"]):return 0
            if category=="overframes":
                manifest=read_overframes(tmp)
                items=[{**card_meta(c),"hasEditLayer":c.get("hasEditLayer",False)} for c in manifest["cards"]]
            else:items=read_bundles(tmp)
            dest=self.packages/(digest+suffix)
            if dest.exists():
                with dest.open("rb") as f:
                    if hashlib.file_digest(f,"sha256").hexdigest()!=digest:raise ValueError("Existing local package is damaged.")
            else:os.replace(tmp,dest)
            record={"sha256":digest,"category":category,"name":path.stem,"items":items}
            state={**self.state,"packages":[*self.state["packages"],record]}
            save_json(self.index,state);self.state=state
            return len(items)
        finally:tmp.unlink(missing_ok=True)

    def package_path(self,p):
        digest=p["sha256"]
        if not DIGEST.fullmatch(digest) or p["category"] not in CATEGORIES:raise ValueError("Invalid library reference.")
        return self.packages/(digest+(".overframes" if p["category"]=="overframes" else ".zip"))

    def rows(self,category):
        result=[]
        database=self.state.get("database_catalog",{})
        if category=="cards":
            records={c["cardId"]:c for c in database.get("cards",[])}
            records.update({c["cardId"]:c for c in self.state["cards"]})
            for c in records.values():
                result.append({"name":c["name"],"id":str(c["cardId"]),"bundle":c["bundle"],"card":c,"package":None,"detail":"catalog_record" if c.get("artId") and c.get("overframeBaseId") else "identity_pending"})
        if category in ("sleeves","accessories"):
            for item in database.get("resources",[]):
                if (category=="sleeves")!=(item["kind"]=="sleeve"):continue
                result.append({"name":item["name"],"id":str(item["id"]),"bundle":", ".join(item["bundles"]),"card":None,"package":None,"detail":"catalog_record","kind":item["kind"]})
        for p in self.state["packages"]:
            if p["category"]=="overframes" and category in ("cards","overframes"):
                for c in p["items"]:
                    result.append({"name":c["name"],"id":str(c["cardId"]),"bundle":c["bundle"],"card":c,"package":p,"detail":"editable_source" if c.get("hasEditLayer") else "flat_source"})
            elif p["category"]==category:
                result.append({"name":p["name"],"id":p["sha256"][:12],"bundle":str(len(p["items"])),"package":p,"card":None,"detail":"local_package"})
        return sorted(result,key=lambda r:(r["name"].casefold(),r["id"]))
