"""Fast availability index. Does not infer whether installed files are modified."""
from core.resources.asset_reader import locate
from core.catalog.library import save_json
from pathlib import Path

def scan_refs(rows,locations):
    refs=set()
    for row in rows:
        if row.get("package"):continue
        refs.update(r.strip().lower() for r in row["bundle"].split(",") if r.strip())
    if len(refs)>150000:raise ValueError("Too many resource references.")
    result={}
    for ref in sorted(refs):
        try:
            p=locate(ref,locations)
            result[ref]="resource_local" if Path(locations[0]).resolve() in p.parents else "resource_fallback"
        except FileNotFoundError:result[ref]="resource_missing"
        except (ValueError,OSError):result[ref]="resource_invalid"
    return result

def row_status(row,index):
    if row.get("package"):return "resource_not_checked"
    refs=[r.strip().lower() for r in row["bundle"].split(",") if r.strip()]
    if not refs:return "resource_no_ref"
    states=[index.get(ref,"resource_not_checked") for ref in refs]
    for state in ("resource_invalid","resource_missing","resource_not_checked","resource_fallback"):
        if state in states:return state
    return "resource_local"
