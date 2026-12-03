"""Explicit canonical Pendulum art conversion; native bytes remain untouched."""
from core.catalog.card_types import normalized_type
from PIL import Image

NATIVE=(512,1024)
CANONICAL=(512,683)

def eligible(card,selection):
    return bool(card and normalized_type(card.get("cardType","")).startswith("Pendulum")
                and (selection["width"],selection["height"])==NATIVE)

def to_canonical(image):
    if image.size!=NATIVE:raise ValueError("Expected native 512 × 1024 Pendulum canvas.")
    return image.convert("RGBA").resize(CANONICAL,Image.Resampling.LANCZOS)

def to_native(image):
    if image.size!=CANONICAL:raise ValueError("Expected canonical 512 × 683 Pendulum illustration.")
    return image.convert("RGBA").resize(NATIVE,Image.Resampling.LANCZOS)
