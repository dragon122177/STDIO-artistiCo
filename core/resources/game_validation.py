"""Local compatibility probes; never write to game resources or export test bundles."""
from importlib.metadata import version,PackageNotFoundError
from version import VERSION
from pathlib import Path
import platform,sys,shutil
from datetime import datetime,timezone
from core.overframes.registration import KNOWN,PAIR,art_identity,unpack,mapping
from core.transactions.resource_transaction import profile,target,sha,valid_store
from core.transactions.restore_selection import history
from core.resources.bundle_writer import snapshot,digest,build_copy,target as texture_target
from core.overframes.overframe_apply import choose_gate,registry_object,script_bytes,rewrite_registry,card_texture
from core.catalog.game_catalog import read_payloads,decode_card_data
from core.imaging.frames_library import NAMES,discover

def dependencies():
    expected={"Pillow":"13.0.0","UnityPy":"1.25.4","tpk-ar":"0.2.4"}
    result={}
    for name,want in expected.items():
        try:actual=version(name)
        except PackageNotFoundError:actual=None
        result[name]={"expected":want,"installed":actual}
    return result

def diagnostic(locations,store,frames,cards=(),identifier=None,load=None,rebuild=build_copy,read_cards=True):
    from PIL import Image
    cards=list(cards)
    if len(cards)>3:raise ValueError("Select at most three live cards for compatibility probes.")
    checks=[];sources=[]
    report={"schema":1,"app":"VH Studio Art","version":VERSION,"created_utc":datetime.now(timezone.utc).isoformat(),
        "platform":platform.system(),"python":platform.python_version(),"checks":checks,"samples":[],"game_write_performed":False}
    def add(key,status,**details):
        checks.append({"check":key,"status":status,**details})
    def failed(key,e,**details):
        # No exception message, full path, username or database contents are exported.
        add(key,"fail",error_type=type(e).__name__,**details)
    deps=dependencies()
    add("dependencies","pass" if all(v["expected"]==v["installed"] for v in deps.values()) else "warn",versions=deps)
    try:
        paths=discover(frames)
        good=[]
        for p in paths:
            with Image.open(p) as im:
                im.verify()
            good.append(p.name)
        add("frames","pass" if set(good)==NAMES else "warn",count=len(good),missing=sorted(NAMES-set(good)))
    except Exception as e:failed("frames",e)
    if not locations:
        add("profile","skip",reason="not_connected")
        report["summary"]={s:sum(x["status"]==s for x in checks) for s in ("pass","warn","fail","skip")}
        return report
    try:
        root=profile(locations[0]);store=valid_store(store,root)
        add("profile","pass",fallback_configured=len(locations)>1)
    except Exception as e:
        failed("profile",e)
        report["summary"]={s:sum(x["status"]==s for x in checks) for s in ("pass","warn","fail","skip")}
        return report
    try:
        if (store/"operation.lock").exists():raise RuntimeError("Active transaction.")
        rows=history(root,store)
        interrupted=sum(r["state"]!="applied" for _,r in rows)
        add("history","fail" if interrupted else "pass",active=len(rows),interrupted=interrupted)
        ancestor=store
        while not ancestor.exists():ancestor=ancestor.parent
        add("backup_space","pass",free_bytes=shutil.disk_usage(ancestor).free)
    except Exception as e:failed("history_or_space",e)
    if load is None:
        try:
            import UnityPy
            load=UnityPy.load
        except Exception as e:
            failed("unity_import",e)
    gate=None
    if load is not None:
        try:
            gate,raw=choose_gate(root,identifier,load)
            _,asset=registry_object(load(raw));payload=script_bytes(asset)
            pairs=unpack(payload);active=mapping(pairs)
            if any(not a or not b for a,b in pairs):raise ValueError("Zero registration IDs.")
            sources.append((target(root,gate,gate),digest(raw)))
            add("registry_read","pass",bundle=gate,pairs=len(pairs),unique=len(active))
            # Temporary unused ID in an in-memory copy only. Never write or export it.
            used={v for pair in pairs for v in pair}
            probe=next((n for n in range(65535,0,-1) if n not in used),None)
            if probe is None or len(pairs)>=65536:add("registry_roundtrip","skip",reason="no_unused_id")
            else:
                try:
                    changed=rewrite_registry(raw,payload+PAIR.pack(probe,probe),load)
                    _,value=registry_object(load(changed))
                    if script_bytes(value)!=payload+PAIR.pack(probe,probe):raise ValueError("Probe mismatch.")
                    restored=rewrite_registry(changed,payload,load)
                    _,value=registry_object(load(restored))
                    if script_bytes(value)!=payload:raise ValueError("Reverse probe mismatch.")
                    add("registry_roundtrip","pass",memory_only=True)
                except Exception as e:failed("registry_roundtrip",e)
        except Exception as e:failed("registry_read",e)
    if read_cards:
        try:
            names,props=decode_card_data(read_payloads(locations))
            add("card_data","pass",decoded_names=len(names),property_records=len(props)//8-1)
        except Exception as e:failed("card_data",e)
    if not cards:add("texture_samples","skip",reason="no_selected_cards")
    for card in cards:
        item={"cardId":card["cardId"],"bundle":card["bundle"]}
        report["samples"].append(item)
        try:
            if load is None:raise RuntimeError("UnityPy unavailable.")
            ref=card["bundle"]
            if ref==gate or ref in KNOWN:raise ValueError("Reserved resource.")
            path=target(root,ref);raw=snapshot(path);sources.append((path,digest(raw)))
            env=load(raw)
            art=card.get("artId")
            if art is None:
                candidates=[]
                for obj in env.objects:
                    if obj.type.name!="Texture2D":continue
                    try:candidates.append(art_identity(str(obj.read().m_Name)))
                    except ValueError:continue
                if len(candidates)!=1:raise ValueError("Ambiguous artwork identity.")
                art=candidates[0]
            selection=card_texture(env,art)
            w,h=selection["width"],selection["height"]
            if not 0<w<=4096 or not 0<h<=4096 or w*h>8_000_000:raise ValueError("Unsupported sample size.")
            _,tex=texture_target(env,selection)
            image=tex.image.convert("RGBA")
            if image.size!=(w,h):raise ValueError("Decoded dimensions differ.")
            item.update(artId=art,size=[w,h])
            add("texture_read","pass",**item)
            try:
                result=rebuild(raw,selection,image)
                item["native_bytes"]=len(result)
                add("native_roundtrip","pass",cardId=item["cardId"])
                del result
            except Exception as e:failed("native_roundtrip",e,cardId=item["cardId"])
            try:
                # Distinctive synthetic pixels exercise resize, alpha and encoding.
                probe=Image.new("RGBA",(704,1024),(19,83,171,255))
                probe.paste((219,81,41,127),(20,30,120,130))
                probe.putpixel((703,1023),(1,2,3,0))
                result=rebuild(raw,selection,probe,overframe=True)
                item["overframe_bytes"]=len(result)
                add("overframe_roundtrip","pass",cardId=item["cardId"])
                del result
            except Exception as e:failed("overframe_roundtrip",e,cardId=item["cardId"])
        except Exception as e:failed("texture_read",e,**item)
    try:
        if any(sha(path)!=expected for path,expected in sources):raise ValueError("Sources changed.")
        add("source_integrity","pass" if sources else "skip",checked=len(sources))
    except Exception as e:failed("source_integrity",e)
    report["summary"]={s:sum(x["status"]==s for x in checks) for s in ("pass","warn","fail","skip")}
    return report
