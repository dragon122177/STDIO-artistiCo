"""Read-only installation diagnostics, without accessing game or private data."""
import argparse,importlib,importlib.util,json,platform,shutil,sys
from pathlib import Path
from importlib.metadata import version,PackageNotFoundError
from version import VERSION
ROOT=Path(__file__).resolve().parent

def report(root=ROOT):
    root=Path(root);checks=[]
    def add(name,status,**details):
        checks.append({"check":name,"status":status,**details})
    def run(name,fn):
        try:add(name,"pass",**fn())
        except Exception as exc:add(name,"fail",error_type=type(exc).__name__)
    add("python","pass" if sys.version_info[:2] in ((3,12),(3,13)) else "warn",version=platform.python_version(),tested="3.12 / 3.13")
    try:
        pins=dict(line.split("==",1) for line in (root/"requirements.txt").read_text(encoding="utf-8").splitlines() if line.strip() and not line.startswith("#"))
        if not pins:raise ValueError("Empty requirements")
        for name,pin in pins.items():
            try:actual=version(name)
            except PackageNotFoundError:actual=None
            add("package:"+name,"pass" if actual==pin else "fail",expected=pin,installed=actual)
    except Exception as exc:add("requirements","fail",error_type=type(exc).__name__)
    def imports():
        for name in ("PIL.Image","UnityPy","tkinter","studio"):importlib.import_module(name)
        return {}
    run("startup_imports",imports)
    def frames():
        from PIL import Image
        from core.imaging.frames_library import NAMES,discover
        paths=discover(root/"frames")
        for path in paths:
            with Image.open(path) as im:im.verify()
        if {p.name for p in paths}!=NAMES:raise ValueError("Missing or invalid frame")
        return {"count":len(paths)}
    run("frames",frames)
    def languages():
        from string import Formatter
        a,b=[json.loads((root/"locales"/(lang+".json")).read_text(encoding="utf-8")) for lang in ("en-US","es-ES")]
        if not isinstance(a,dict) or not isinstance(b,dict) or not a or set(a)!=set(b):raise ValueError("Invalid locale keys")
        def fields(s):return sorted(str(k) for _,k,_,_ in Formatter().parse(s) if k is not None)
        if any(not isinstance(a[k],str) or not isinstance(b[k],str) or fields(a[k])!=fields(b[k]) for k in a):raise ValueError("Invalid translation placeholders")
        return {"languages":2,"keys":len(a)}
    run("locales",languages)
    add("git","pass" if shutil.which("git") and (root/".git").is_dir() else "warn",clone=(root/".git").is_dir())
    for name in ("numpy","onnxruntime","torch","transformers","sam2"):
        try:present=importlib.util.find_spec(name) is not None
        except (ImportError,ValueError):present=False
        add("optional:"+name,"available" if present else "optional_missing")
    return {"schema":1,"app":"VH Studio Art","version":VERSION,"platform":platform.system(),"checks":checks,"ready":not any(c["status"]=="fail" for c in checks),"real_models_validated":False,"game_validated":False}

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--json",action="store_true")
    args=parser.parse_args();result=report()
    if args.json:print(json.dumps(result,indent=2))
    else:
        print("VH Studio Art "+VERSION+" startup check")
        for c in result["checks"]:print(c["status"].upper()+": "+c["check"])
        print("READY" if result["ready"] else "REPAIR REQUIRED")
    return 0 if result["ready"] else 1

if __name__=="__main__":raise SystemExit(main())
