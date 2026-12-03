"""Local, independently written UI translations."""
import json, os, tempfile, re
from string import Formatter
from pathlib import Path
ROOT=Path(__file__).resolve().parent
LANGUAGES=("es-ES","en-US")
LOCALE_CODE=re.compile(r"[a-z]{2,3}-[A-Z]{2}")

def available_languages():
    return tuple(dict.fromkeys((*LANGUAGES,*(p.stem for p in sorted((ROOT/"locales").glob("*.json")) if LOCALE_CODE.fullmatch(p.stem) and p.is_file()))))
def preference():
    return Path(os.environ.get("LOCALAPPDATA") or Path.home()/".local/share")/"VHStudioArt"/"language.txt"
def load_language():
    try:value=preference().read_text(encoding="utf-8").strip()
    except OSError:value="es-ES"
    return value if value in available_languages() else "es-ES"
def save_language(value):
    if value not in available_languages():raise ValueError("Unsupported language")
    path=preference();path.parent.mkdir(parents=True,exist_ok=True)
    fd,tmp=tempfile.mkstemp(dir=path.parent)
    try:
        with os.fdopen(fd,"w",encoding="utf-8") as f:f.write(value)
        os.replace(tmp,path)
    finally:
        if os.path.exists(tmp):os.unlink(tmp)
def messages(language):
    if language not in available_languages():language="es-ES"
    base=json.loads((ROOT/"locales"/"en-US.json").read_text(encoding="utf-8"))
    if language=="en-US":return base
    try:custom=json.loads((ROOT/"locales"/(language+".json")).read_text(encoding="utf-8"))
    except (OSError,ValueError):return base
    if not isinstance(custom,dict):return base
    def fields(value):return sorted(str(name) for _,name,_,_ in Formatter().parse(value) if name is not None)
    for key,value in custom.items():
        if key not in base or not isinstance(value,str):continue
        try:
            if fields(value)==fields(base[key]):base[key]=value
        except ValueError:continue
    return base
