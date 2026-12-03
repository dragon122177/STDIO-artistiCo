"""Prepare overframe artwork and a minimal additive registry update.
No mutations until every reconstructed bundle has passed validation.
"""
import io,zipfile
from pathlib import Path
from core.resources.bundle_writer import snapshot,digest,identity,inventory,build_copy
from core.overframes.registration import PAIR,KNOWN,unpack,mapping,plan_additions,art_identity
from core.transactions.resource_transaction import profile,target,apply_prepared,sha,MAX_TOTAL
from core.catalog.library import read_overframes,archive_entries,png,card_meta
from core.resources.asset_reader import LIMIT

def registry_object(env):
    found=[]
    for obj in env.objects:
        if obj.type.name=="TextAsset":
            value=obj.read()
            if value.m_Name=="of_card_asset":found.append((obj,value))
    if len(found)!=1:raise ValueError("Expected one named registration TextAsset.")
    return found[0]

def script_bytes(value):
    s=value.m_Script
    return s.encode("utf-8","surrogateescape") if isinstance(s,str) else bytes(s)

def merge_registry(raw,cards,load):
    env=load(raw)
    obj,value=registry_object(env)
    original=script_bytes(value)
    pairs=unpack(original)
    plan=plan_additions(pairs,cards)
    if plan["conflicts"]:raise ValueError("Registration conflict; existing mappings will not be overwritten.")
    additions=plan["additions"]
    if not additions:return raw,plan
    payload=original+b"".join(PAIR.pack(*pair) for pair in additions)
    return rewrite_registry(raw,payload,load),plan

def rewrite_registry(raw,payload,load):
    mapping(unpack(payload))
    env=load(raw)
    obj,value=registry_object(env)
    if script_bytes(value)==payload:return raw
    key=identity(obj);prior=inventory(env,key)
    value.m_Script=payload.decode("utf-8","surrogateescape") if isinstance(value.m_Script,str) else payload
    value.save()
    result=env.file.save(packer="none")
    if not isinstance(result,bytes) or not result.startswith(b"UnityFS\0") or len(result)>LIMIT:
        raise ValueError("Invalid registration bundle output.")
    checked=load(result)
    other,new=registry_object(checked)
    if identity(other)!=key or script_bytes(new)!=payload or inventory(checked,key)!=prior:
        raise ValueError("Registration reconstruction verification failed.")
    return result

def card_texture(env,art):
    found=[]
    for index,obj in enumerate(env.objects):
        if obj.type.name!="Texture2D":continue
        data=obj.read()
        try:actual=art_identity(str(data.m_Name))
        except ValueError:continue
        if actual==art:
            found.append({"index":index,"path_id":str(obj.path_id),"name":str(data.m_Name)[:200],"width":int(data.m_Width),"height":int(data.m_Height)})
    if len(found)!=1:raise ValueError("Expected one texture matching art ID "+str(art))
    return found[0]

def choose_gate(root,explicit,load):
    errors=[]
    for ref in (explicit,) if explicit else KNOWN:
        try:
            path=target(root,ref,ref)
            raw=snapshot(path)
            _,data=registry_object(load(raw))
            mapping(unpack(script_bytes(data)))
            return ref,raw
        except Exception as e:errors.append(str(e))
    raise ValueError("No verified local registration bundle. "+"; ".join(errors))

def prepare(package,root,identifier=None,load=None,rebuild=build_copy):
    from PIL import Image
    if load is None:
        import UnityPy
        load=UnityPy.load
    root=profile(root)
    package=Path(package).resolve(strict=True)
    if package.suffix.lower()!=".overframes" or package.stat().st_size>MAX_TOTAL:
        raise ValueError("Expected a compatible .overframes archive.")
    package_sha=sha(package)
    manifest=read_overframes(package)
    cards=[card_meta(c) for c in manifest["cards"]]
    gate,gate_raw=choose_gate(root,identifier,load)
    if any(c["bundle"]==gate or c["bundle"] in KNOWN for c in cards):raise ValueError("Card overlaps a registration resource.")
    gate_new,plan=merge_registry(gate_raw,cards,load)
    changes=[];total=len(gate_new)
    with zipfile.ZipFile(package) as z:
        entries=archive_entries(z)
        for card,record in zip(cards,manifest["cards"]):
            raw=snapshot(target(root,card["bundle"]))
            selection=card_texture(load(raw),card["artId"])
            with Image.open(io.BytesIO(png(z,entries,record["appliedPng"],True))) as im:
                image=im.convert("RGBA")
            changed=rebuild(raw,selection,image,overframe=True)
            total+=len(changed)
            if total>MAX_TOTAL:raise ValueError("Prepared output exceeds 2 GiB.")
            changes.append((card["bundle"],digest(raw),changed))
    if sha(package)!=package_sha:raise ValueError("Package changed during preparation.")
    changes.append((gate,digest(gate_raw),gate_new))
    return {"root":str(root),"gate":gate,"package_hash":package_sha,"label":package.name,
            "count":len(cards),"added":len(plan["additions"]),"existing":len(plan["existing"]),"changes":changes}

def apply_report(report,store):
    return apply_prepared(report["root"],store,report["gate"],report["changes"],report["label"])
