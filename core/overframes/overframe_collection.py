"""Build a multi-card collection without flattening original editable layers."""
import copy, json, tempfile, zipfile, hashlib
from pathlib import Path
from datetime import datetime,timezone
from core.catalog.library import read_overframes,card_meta,archive_entries,safe_output,MAX_ARCHIVE

def collect(selections,destination):
    selections=list(selections)
    if not 1<=len(selections)<=5000:raise ValueError("Select between 1 and 5000 cards.")
    destination=Path(destination)
    if destination.suffix.lower()!=".overframes":raise ValueError("Expected .overframes destination.")
    if destination.exists():raise FileExistsError("Choose a new collection filename.")
    manifests={};selected=[];ids=set();arts=set();bundles=set()
    for source,card_id in selections:
        source=Path(source).resolve(strict=True)
        if source not in manifests:manifests[source]=read_overframes(source)
        match=next((c for c in manifests[source]["cards"] if card_meta(c)["cardId"]==card_id),None)
        if match is None:raise ValueError("Selected card not found.")
        meta=card_meta(match)
        if meta["cardId"] in ids or meta["artId"] in arts or meta["bundle"] in bundles:
            raise ValueError("Duplicate card, art or bundle across selected collections.")
        ids.add(meta["cardId"]);arts.add(meta["artId"]);bundles.add(meta["bundle"])
        selected.append((source,match,meta))
    manifest={"formatVersion":1,"exportedAtUtc":datetime.now(timezone.utc).isoformat(),
              "exporterVersion":"VH Studio Art 0.1.9","cards":[]}
    with tempfile.TemporaryDirectory(prefix="vh-overframes-",dir=destination.parent) as d:
        stage=Path(d)/"collection.overframes";total=0
        with zipfile.ZipFile(stage,"x",zipfile.ZIP_DEFLATED,compresslevel=3) as out:
            for source,original,meta in selected:
                record=copy.deepcopy(original)
                prefix="cards/"+str(meta["cardId"])+"/"
                with zipfile.ZipFile(source) as src:
                    entries=archive_entries(src)
                    def transfer(old,new):
                        nonlocal total
                        item=entries[old]
                        total+=item.file_size
                        if total>MAX_ARCHIVE:raise ValueError("Collection exceeds 2 GiB.")
                        # Copy exactly, not via an image encoder.
                        raw=src.read(item)
                        out.writestr(new,raw)
                        return new
                    record["appliedPng"]=transfer(original["appliedPng"],prefix+"applied.png")
                    if record.get("hasEditLayer"):
                        for key in ("subjectPng","subjectMaskPng","backgroundPng"):
                            if record["editLayer"].get(key):
                                record["editLayer"][key]=transfer(original["editLayer"][key],prefix+key+".png")
                manifest["cards"].append(record)
            out.writestr("manifest.json",json.dumps(manifest,ensure_ascii=False,indent=2))
        result=read_overframes(stage)
        if len(result["cards"])!=len(selected):raise ValueError("Collection validation failed.")
        def publish(out):
            import shutil
            with stage.open("rb") as inp:shutil.copyfileobj(inp,out)
        safe_output(destination,publish)
    return len(selected)
