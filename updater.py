"""Explicit Git update with a tested candidate and no destructive reset."""
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import uuid

REPOSITORY = "dragon122177/STDIO-artistiCo"
REMOTE = f"https://github.com/{REPOSITORY}.git"
ALLOWED_ORIGINS = (REMOTE, REMOTE[:-4], f"git@github.com:{REPOSITORY}.git")
SHA = re.compile(r"[0-9a-f]{40}")
SOURCE = re.compile(r"([A-Za-z0-9][A-Za-z0-9-]{0,38})/([A-Za-z0-9_.-]{1,100})", re.ASCII)

def normalize_source(value):
    value=value.strip()
    if value.startswith("https://github.com/"):value=value[len("https://github.com/"):]
    value=value.rstrip("/")
    if value.endswith(".git"):value=value[:-4]
    if not SOURCE.fullmatch(value) or value.split("/")[1] in (".",".."):
        raise ValueError("Use a GitHub owner/repository or https://github.com/owner/repository.")
    return value

def source_path():
    return settings_path().with_name("update-source.txt")

def load_source():
    try:value=source_path().read_text(encoding="utf-8")
    except FileNotFoundError:return REPOSITORY
    return normalize_source(value)

def source_url(source):
    return f"https://github.com/{normalize_source(source)}.git"

def origin_urls(source):
    url=source_url(source)
    return (url,url[:-4],f"git@github.com:{normalize_source(source)}.git")

def save_source(value):
    source=normalize_source(value)
    # A different trust root always requires manual re-enabling of automatic updates.
    save_auto(False)
    write_setting(source_path(),source+"\n")
    return source

def git(root, *args):
    env = dict(os.environ, GIT_TERMINAL_PROMPT="0", GCM_INTERACTIVE="Never")
    p = subprocess.run(["git", *args], cwd=root, env=env, text=True,
                       capture_output=True, timeout=120,
                       creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    if p.returncode:
        raise RuntimeError("Git "+args[0]+": "+(p.stderr.strip() or p.stdout.strip() or "operation failed"))
    return p.stdout.strip()

def checkout(root,source=None):
    source=load_source() if source is None else normalize_source(source)
    root = Path(root).resolve()
    if not (root / ".git").is_dir():
        raise ValueError("Updates require a Git clone, not a downloaded ZIP.")
    origin = git(root, "remote", "get-url", "origin")
    if origin not in ALLOWED_ORIGINS+origin_urls(source):
        raise ValueError("Unexpected repository origin.")
    if git(root, "branch", "--show-current") != "main":
        raise ValueError("Switch to main before updating.")
    sha = git(root, "rev-parse", "--verify", "HEAD")
    if not SHA.fullmatch(sha):
        raise ValueError("Invalid local commit.")
    return sha

def clean(root):
    if git(root, "status", "--porcelain", "--untracked-files=all"):
        raise ValueError("Local edits or untracked files exist. Back them up before updating.")
    if any((root / ".git" / name).exists() for name in
           ("MERGE_HEAD", "CHERRY_PICK_HEAD", "REVERT_HEAD", "rebase-apply", "rebase-merge")):
        raise ValueError("A Git operation is already in progress.")

def parse_head(output):
    parts = output.split()
    if len(parts)!=2 or not SHA.fullmatch(parts[0]) or parts[1]!="refs/heads/main":
        raise ValueError("Invalid remote main response.")
    return parts[0]

def check(root):
    if getattr(sys,"frozen",False):
        from release_updater import check
        return check(load_source())
    source=load_source()
    local=checkout(root,source)
    remote=parse_head(git(root,"ls-remote","--exit-code",source_url(source),"refs/heads/main"))
    return local,remote

def require_fast_forward(root,local,target):
    """Reject rewritten or unrelated history without changing the checkout."""
    try:
        git(root,"merge-base","--is-ancestor",local,target)
    except RuntimeError as exc:
        raise ValueError("Cannot verify a fast-forward update. Keep this checkout and install a fresh verified clone if the repository has moved or its history was rewritten. No local files were changed.") from exc

def update(root):
    if getattr(sys,"frozen",False):
        from release_updater import update
        return update(load_source())
    root=Path(root).resolve()
    # Cooperative lock shared by all updater instances in this checkout.
    lock=root/".git"/"vh-update.lock"
    try:
        fd=os.open(lock,os.O_CREAT|os.O_EXCL|os.O_WRONLY)
    except FileExistsError:
        raise RuntimeError("Another update may be active. Check before removing a stale .git/vh-update.lock.")
    os.close(fd)
    try:
        source=load_source()
        local=checkout(root,source)
        clean(root)
        git(root,"fetch","--no-tags","--no-recurse-submodules",source_url(source),"refs/heads/main")
        target=git(root,"rev-parse","--verify","FETCH_HEAD^{commit}")
        if not SHA.fullmatch(target): raise ValueError("Invalid update candidate.")
        if target==local: return None
        require_fast_forward(root,local,target)
        with tempfile.TemporaryDirectory(prefix="vh-update-") as temp:
            candidate=Path(temp)/"candidate"
            attached=False
            try:
                git(root,"worktree","add","--detach",str(candidate),target)
                attached=True
                for args in (["-m","py_compile","studio.py","catalog.py","updater.py"],
                             ["-m","unittest","discover","-v"]):
                    p=subprocess.run([sys.executable,*args],cwd=candidate,text=True,capture_output=True,
                                     timeout=180,creationflags=getattr(subprocess,"CREATE_NO_WINDOW",0))
                    if p.returncode:
                        raise RuntimeError("Candidate checks failed:\n"+(p.stderr or p.stdout)[-4000:])
                if load_source()!=source: raise ValueError("Update source changed; retry manually.")
                if checkout(root,source)!=local: raise ValueError("Checkout changed during update.")
                clean(root)
                # Protect even ignored files (custom icons, work files) from overwrite.
                git(root,"merge","--ff-only","--no-overwrite-ignore",target)
                return target
            finally:
                if attached:
                    git(root,"worktree","remove","--force",str(candidate))
    finally:
        lock.unlink(missing_ok=True)

def restart(root, resource_path, full=False):
    # New process only after candidate tests and fast-forward succeed.
    env=dict(os.environ,VH_STUDIO_RESOURCE=resource_path,VH_STUDIO_FULL="1" if full else "0",
             VH_STUDIO_SKIP_CHECK="1")
    if getattr(sys,"frozen",False):
        from release_updater import restart
        return restart(env)
    return subprocess.Popen([sys.executable,str(Path(root)/"studio.py")],cwd=root,env=env)

def settings_path():
    return Path(os.environ.get("LOCALAPPDATA") or Path.home()/".local/share")/"VHStudioArt"/"auto-update.txt"

def auto_enabled():
    try:return settings_path().read_text(encoding="utf-8").strip()=="1"
    except OSError:return bool(getattr(sys,"frozen",False))

def save_auto(enabled):
    write_setting(settings_path(),"1" if enabled else "0")

def write_setting(path,value):
    path.parent.mkdir(parents=True,exist_ok=True)
    tmp=path.with_name(path.name+"-"+uuid.uuid4().hex+".tmp")
    try:
        tmp.write_text(value,encoding="utf-8")
        os.replace(tmp,path)
    finally:tmp.unlink(missing_ok=True)
