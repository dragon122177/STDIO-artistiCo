"""Local Steam profile detection; never silently select an account."""
from pathlib import Path
import os,re
from core.resources.asset_reader import IDENT

APP="1449850"
GAME="Yu-Gi-Oh! Master Duel"
TOKEN=re.compile(r'"((?:\\.|[^"\\])*)"')

def steam_candidates():
    home=Path.home()
    choices=[home/".steam/steam",home/".local/share/Steam",home/".var/app/com.valvesoftware.Steam/.local/share/Steam"]
    for key in ("ProgramFiles(x86)","ProgramFiles"):
        if os.environ.get(key):choices.append(Path(os.environ[key])/"Steam")
    if os.name=="nt":
        import winreg
        for hive,key in ((winreg.HKEY_CURRENT_USER,r"Software\Valve\Steam"),(winreg.HKEY_LOCAL_MACHINE,r"SOFTWARE\WOW6432Node\Valve\Steam")):
            try:
                with winreg.OpenKey(hive,key) as reg:
                    for name in ("SteamPath","InstallPath"):
                        try:choices.append(Path(winreg.QueryValueEx(reg,name)[0]))
                        except OSError:pass
            except OSError:pass
    return choices

def vdf_pairs(file):
    with Path(file).open("rb") as stream:raw=stream.read(4*1024**2+1)
    if len(raw)>4*1024**2:raise ValueError("Steam metadata exceeds size limit.")
    text=raw.decode("utf-8-sig",errors="strict")
    return [(a.replace("\\\\","\\"),b.replace("\\\\","\\")) for a,b in re.findall(r'(?m)^\s*"((?:\\.|[^"\\])*)"\s+"((?:\\.|[^"\\])*)"\s*$',text)]

def library_paths(steam):
    roots=[Path(steam)]
    try:
        for k,v in vdf_pairs(Path(steam)/"steamapps"/"libraryfolders.vdf"):
            if k.casefold()=="path" or (k.isdigit() and Path(v).is_absolute()):
                p=Path(v)
                if p.is_absolute():roots.append(p)
    except (OSError,ValueError):pass
    return roots

def game_paths(steam_roots=None):
    seen=set()
    for steam in steam_candidates() if steam_roots is None else steam_roots:
        for library in library_paths(steam):
            apps=library/"steamapps"
            names=[GAME]
            try:
                metadata=dict(vdf_pairs(apps/("appmanifest_"+APP+".acf")))
                name=metadata.get("installdir")
                if name and name not in (".","..") and "/" not in name and "\\" not in name:names.insert(0,name)
            except (OSError,ValueError):pass
            for name in names:
                path=(apps/"common"/name).resolve()
                if path in seen:continue
                seen.add(path)
                if (path/"masterduel_Data"/"data.unity3d").is_file() and (path/"LocalData").is_dir():yield path

def profile_candidates(installs):
    seen=set();result=[]
    for install in installs:
        install=Path(install).resolve()
        local=install/"LocalData"
        if not (install/"masterduel_Data"/"data.unity3d").is_file() or not local.is_dir():continue
        fallback=install/"masterduel_Data"/"StreamingAssets"/"AssetBundle"
        for directory in sorted(local.iterdir()):
            if directory.name.lower()=="00000000" or not IDENT.fullmatch(directory.name.lower()) or directory.is_symlink():continue
            primary=directory/"0000"
            if not primary.is_dir() or primary.resolve()!=primary:continue
            if not any(p.is_dir() and re.fullmatch("[0-9a-fA-F]{2}",p.name) for p in primary.iterdir()):continue
            if primary in seen:continue
            seen.add(primary)
            result.append({"primary":primary,"fallback":fallback if fallback.is_dir() else None,"install":install})
    return result
