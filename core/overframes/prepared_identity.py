"""Resolve a prepared composition's card identity without decoding or replacing pixels."""
from core.overframes.registration import KNOWN,art_identity,resolve_card,unpack
from core.transactions.resource_transaction import profile,target,sha
from core.resources.bundle_writer import snapshot,digest
from core.overframes.overframe_apply import choose_gate,registry_object,script_bytes

def resolve_prepared(root,card,catalog,identifier=None,load=None):
    if load is None:
        import UnityPy
        load=UnityPy.load
    root=profile(root);ref=card["bundle"]
    gate,raw=choose_gate(root,identifier,load)
    if ref in KNOWN or ref==gate:raise ValueError("Reserved registry resource.")
    path=target(root,ref);source=snapshot(path)
    candidates=[]
    environment=load(source)
    if card.get("catalogMethod")=="direct_path":
        from core.catalog.game_catalog import illustration_ids
        if card.get("artId") not in illustration_ids(environment):raise ValueError("Candidate is not a verified illustration.")
    for obj in environment.objects:
        if obj.type.name!="Texture2D":continue
        tex=obj.read()
        try:art=art_identity(str(tex.m_Name))
        except ValueError:continue
        if card.get("artId") in (None,art):candidates.append({"name":str(tex.m_Name)})
    if len(candidates)!=1:raise ValueError("Cannot uniquely identify artwork. Select the texture manually.")
    _,asset=registry_object(load(raw))
    pairs=unpack(script_bytes(asset))
    if any(not a or not b for a,b in pairs):raise ValueError("Invalid registry IDs.")
    meta,registered=resolve_card(card,candidates[0],pairs)
    for other in catalog:
        if other["cardId"]!=meta["cardId"] and (other["bundle"]==ref or other.get("artId")==meta["artId"]):
            raise ValueError("Known shared artwork identity; review manually.")
    if sha(path)!=digest(source) or sha(target(root,gate,gate))!=digest(raw):raise ValueError("Resources changed during identity check.")
    return {**meta,"cardType":card.get("cardType","")},registered
