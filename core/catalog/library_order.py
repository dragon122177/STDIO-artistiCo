"""Deterministic ordering of filtered library records, before pagination."""
MODES=("sort_name_asc","sort_name_desc","sort_id_asc","sort_id_desc")

def ordered_rows(rows,mode):
    if mode not in MODES:raise ValueError("Unknown library sort.")
    def name(row):
        return str(row.get("name","")).casefold()
    def identity(row):
        value=str(row.get("id",""))
        return (0,int(value),"") if value.isascii() and value.isdecimal() else (1,0,value.casefold())
    def tie(row):
        package=row.get("package") or {}
        return (str(row.get("bundle","")),str(package.get("sha256","")))
    result=sorted(rows,key=lambda row:(name(row),identity(row),tie(row)))
    if mode=="sort_name_desc":result.sort(key=name,reverse=True)
    elif mode.startswith("sort_id"):result.sort(key=identity,reverse=mode=="sort_id_desc")
    return result
