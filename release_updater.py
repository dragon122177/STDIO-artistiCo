"""Versioned Windows release updater. No Git or external Python required."""
import hashlib,json,os,re,subprocess,sys,tempfile
from pathlib import Path
from urllib.request import Request,urlopen
from urllib.parse import urlsplit
import updater
from version import VERSION

ASSET="VH-Studio-Art.exe"
MAX_SIZE=512*1024*1024
VERSION_RE=re.compile(r"v?(\d+)\.(\d+)\.(\d+)")
DIGEST_RE=re.compile(r"[0-9a-f]{64}")

def version_tuple(value):
    match=VERSION_RE.fullmatch(value)
    if not match:raise ValueError("Invalid release version.")
    return tuple(map(int,match.groups()))

def store(source):
    key=hashlib.sha256(updater.normalize_source(source).lower().encode()).hexdigest()[:24]
    return updater.settings_path().parent/"releases"/key

def request(url):
    return urlopen(Request(url,headers={"User-Agent":"VH-Studio-Art","Accept":"application/vnd.github+json"}),timeout=45)

def release_info(source,fetch=request):
    source=updater.normalize_source(source)
    with fetch("https://api.github.com/repos/"+source+"/releases/latest") as response:
        raw=response.read(2*1024*1024+1)
    if len(raw)>2*1024*1024:raise ValueError("Release metadata exceeds limit.")
    data=json.loads(raw)
    if data.get("draft") or data.get("prerelease"):raise ValueError("Only published stable releases are accepted.")
    tag=data["tag_name"]
    version_tuple(tag)
    if not tag.startswith("v"):raise ValueError("Invalid release tag.")
    assets=[a for a in data.get("assets",[]) if a.get("name")==ASSET]
    if len(assets)!=1:raise ValueError("Release must contain exactly one Windows executable.")
    asset=assets[0];digest=asset.get("digest") or "";size=asset.get("size")
    if not digest.startswith("sha256:") or not DIGEST_RE.fullmatch(digest[7:]):raise ValueError("GitHub release is missing its SHA-256 digest.")
    if type(size) is not int or not 0<size<=MAX_SIZE:raise ValueError("Invalid release asset size.")
    expected=f"https://github.com/{source}/releases/download/{tag}/{ASSET}"
    if asset.get("browser_download_url","").lower()!=expected.lower():raise ValueError("Unexpected release asset URL.")
    return {"version":tag[1:],"sha256":digest[7:],"size":size,"url":expected}

def check(source):
    remote=release_info(source)["version"]
    return VERSION,remote if version_tuple(remote)>version_tuple(VERSION) else VERSION

def digest_file(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream,"sha256").hexdigest()

def path_for(source,record):
    if not re.fullmatch(r"\d+\.\d+\.\d+",record["version"]):raise ValueError("Invalid stored version.")
    if not DIGEST_RE.fullmatch(record["sha256"]):raise ValueError("Invalid release digest.")
    return store(source)/(record["version"]+"-"+record["sha256"][:16])/ASSET

def validated_path(source,record):
    path=path_for(source,record)
    if path.is_symlink() or not path.is_file() or path.stat().st_size!=record["size"] or digest_file(path)!=record["sha256"]:
        raise ValueError("Installed executable failed integrity verification.")
    return path

def installed(source):
    try:
        path=store(source)/"current.json"
        if path.stat().st_size>4096:return None
        record=json.loads(path.read_text(encoding="utf-8"))
        if version_tuple(record["version"])<=version_tuple(VERSION):return None
        return validated_path(source,record)
    except (OSError,ValueError,KeyError,TypeError):return None

def child_env(base=None):
    env=dict(os.environ if base is None else base)
    env["PYINSTALLER_RESET_ENVIRONMENT"]="1"
    return env

def download(source,record,fetch=request):
    dest=path_for(source,record);dest.parent.mkdir(parents=True,exist_ok=True)
    try:return validated_path(source,record)
    except (OSError,ValueError):pass
    fd,name=tempfile.mkstemp(prefix="download-",suffix=".tmp",dir=dest.parent)
    tmp=Path(name)
    try:
        h=hashlib.sha256();count=0
        with os.fdopen(fd,"wb") as output,fetch(record["url"]) as response:
            endpoint=urlsplit(response.geturl())
            if endpoint.scheme!="https" or endpoint.hostname not in ("github.com","release-assets.githubusercontent.com","objects.githubusercontent.com"):
                raise ValueError("Unexpected release download host.")
            while True:
                chunk=response.read(1024*1024)
                if not chunk:break
                count+=len(chunk)
                if count>record["size"]:raise ValueError("Release asset exceeds expected size.")
                h.update(chunk);output.write(chunk)
        if count!=record["size"] or h.hexdigest()!=record["sha256"]:raise ValueError("Release download integrity check failed.")
        os.replace(tmp,dest)
        return dest
    finally:tmp.unlink(missing_ok=True)

def update(source):
    source=updater.normalize_source(source)
    record=release_info(source)
    if version_tuple(record["version"])<=version_tuple(VERSION):return None
    root=store(source);root.mkdir(parents=True,exist_ok=True)
    lock=root/"update.lock"
    fd=os.open(lock,os.O_CREAT|os.O_EXCL|os.O_WRONLY);os.close(fd)
    try:
        path=download(source,record)
        p=subprocess.run([str(path),"--package-check",record["version"]],env=child_env(),timeout=180)
        if p.returncode:raise RuntimeError("Downloaded executable failed startup validation.")
        if updater.load_source().casefold()!=source.casefold():raise ValueError("Update source changed.")
        validated_path(source,record)
        updater.write_setting(root/"current.json",json.dumps(record))
        return record["version"]
    finally:lock.unlink(missing_ok=True)

def forward_to_installed():
    try:path=installed(updater.load_source())
    except (OSError,ValueError):return False
    if not path:return False
    try:subprocess.Popen([str(path),*sys.argv[1:]],env=child_env(),cwd=path.parent)
    except OSError:return False
    return True

def restart(env):
    path=installed(updater.load_source())
    if path is None:raise OSError("No verified newer executable is available.")
    return subprocess.Popen([str(path)],env=child_env(env),cwd=path.parent)

def package_check(root):
    """Exercise bundled imports, frame integrity and isolated GUI startup."""
    try:
        if len(sys.argv)>2 and sys.argv[2]!=VERSION:return 1
        import UnityPy,onnxruntime,numpy
        from core.resources.native_reader import check_native
        check_native(Path(root)/"native"/"fixtures")
        from PIL import Image
        from core.imaging.frames_library import NAMES,discover
        from i18n import messages
        from studio import Studio
        root=Path(root)
        paths=discover(root/"frames")
        if {p.name for p in paths}!=NAMES:return 1
        for path in paths:
            with Image.open(path) as image:image.verify()
        if set(messages("en-US"))!=set(messages("es-ES")):return 1
        with tempfile.TemporaryDirectory() as temp:
            os.environ.update(LOCALAPPDATA=temp,VH_STUDIO_SKIP_CHECK="1",VH_STUDIO_SKIP_GAME="1")
            app=Studio()
            try:
                app.update()
                if len(app.editor.frame_paths)!=len(NAMES):return 1
                if not app.check_button.winfo_exists():return 1
            finally:app.destroy()
        return 0
    except Exception:
        import traceback
        try:
            log=os.environ.get("VH_PACKAGE_CHECK_LOG")
            if log:Path(log).write_text(traceback.format_exc(),encoding="utf-8")
        except OSError:pass
        return 1
