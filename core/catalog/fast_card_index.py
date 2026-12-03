"""Fast local illustration candidates; hash paths, never write game data."""
import zlib
from core.resources.asset_reader import locate

def illustration_refs(ident):
    if type(ident) is not int or not 1<=ident<=65535:raise ValueError("Invalid card ID.")
    return tuple(dict.fromkeys(f"{zlib.crc32(f'Card/Images/Illust/{region}/{ident}'.encode('utf-8')) & 0xffffffff:08x}" for region in ("tcg","common")))

def fast_card_index(locations,names,progress=None,locate_fn=locate):
    cards=[];ambiguous=invalid=0;total=len(names)
    if progress:progress("direct",0,0,total)
    for n,(ident,name) in enumerate(sorted(names.items()),1):
        refs=[]
        for ref in illustration_refs(ident):
            try:locate_fn(ref,locations);refs.append(ref)
            except FileNotFoundError:pass
            except (OSError,ValueError):invalid+=1
        if len(refs)==1:
            cards.append({"cardId":ident,"artId":ident,"overframeBaseId":None,"name":name,"bundle":refs[0],"cardType":"","catalogMethod":"direct_path"})
        elif len(refs)>1:ambiguous+=1
        if progress and n%100==0:progress("direct",n,len(cards),total)
    # Reject path collisions across card IDs rather than arbitrarily picking one.
    counts={}
    for card in cards:counts[card["bundle"]]=counts.get(card["bundle"],0)+1
    unique=[card for card in cards if counts[card["bundle"]]==1]
    ambiguous+=len(cards)-len(unique)
    if progress:progress("direct",total,len(unique),total)
    return unique,{"method":"direct","visited":total,"decoded_names":total,"matched":len(unique),"ambiguous":ambiguous,"checked":total,"unreadable":invalid}
