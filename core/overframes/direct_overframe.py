"""Keep an immutable local copy before preparing any live changes."""
from pathlib import Path
from tempfile import TemporaryDirectory
from core.catalog.library import write_overframe,card_meta,selected_overframe
from core.transactions.resource_transaction import sha
from core.overframes.overframe_apply import prepare

def retain_and_prepare(lib,card,image,root,gate=None,prepare_fn=prepare):
    meta=card_meta(card)
    lib.root.mkdir(parents=True,exist_ok=True)
    with TemporaryDirectory(prefix=".of-draft-",dir=lib.root) as tmp:
        path=Path(tmp)/(str(meta["cardId"])+"-Custom.overframes")
        write_overframe(path,meta,image)
        digest=sha(path)
        lib.import_package(path,"overframes")
    matches=[p for p in lib.state["packages"] if p["category"]=="overframes" and p["sha256"]==digest]
    if len(matches)!=1:raise ValueError("Cannot verify retained local package.")
    saved=lib.package_path(matches[0])
    if sha(saved)!=digest:raise ValueError("Retained package changed.")
    return prepare_fn(saved,root,gate)

def prepare_saved(lib,row,root,gate=None,prepare_fn=prepare):
    package=row.get("package")
    card=row.get("card")
    if not package or package.get("category")!="overframes" or not card:
        raise ValueError("Select one saved overframe card.")
    source=lib.package_path(package)
    if sha(source)!=package["sha256"]:raise ValueError("Saved package failed integrity check.")
    with TemporaryDirectory(prefix=".of-reapply-",dir=lib.root) as tmp:
        dest=Path(tmp)/(str(card["cardId"])+"-Saved.overframes")
        selected_overframe(source,card["cardId"],dest)
        return prepare_fn(dest,root,gate)
