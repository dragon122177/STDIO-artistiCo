"""Master Duel marker decoding and topmost artwork overlay.

CARD_Prop record layout and direction bit order.
Active geometry fitted to the shipped Link template by link_geometry.
"""
import struct
from core.imaging.compositor import SIZE
from core.catalog.game_catalog import read_payloads,decode_card_data
from core.catalog.card_types import infer_type

DIRECTIONS=("↖","↑","↗","←","→","↙","↓","↘")
def validate_mask(mask):
    if type(mask) is not int or not 0<=mask<=255:raise ValueError("Invalid Link marker mask.")
    return mask

def parse_link_markers(props):
    if len(props)<8 or len(props)%8:raise ValueError("Invalid CARD_Prop stride.")
    records={}
    for ident,face,secondary,packed in struct.iter_unpack("<HBBI",props[8:]):
        if not ident:continue
        value=(packed>>9)&255 if infer_type(face,secondary)=="Link" else None
        if ident in records and records[ident]!=value:raise ValueError("Ambiguous CARD_Prop identity.")
        records[ident]=value
    return {ident:value for ident,value in records.items() if value is not None}

def load_card_markers(locations,card_id,overrides=None):
    names,props=decode_card_data(read_payloads(locations,overrides))
    if card_id not in names:raise ValueError("Card ID not found in verified CARD data.")
    markers=parse_link_markers(props)
    if card_id not in markers:raise ValueError("No Link marker record for this card ID.")
    return markers[card_id]

def link_overlay(style,mask):
    validate_mask(mask)
    if style not in ("Link","OfGradientLink") or not mask:return None
    from core.imaging.link_geometry import render_markers
    return render_markers(mask)
