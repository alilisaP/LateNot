#!/usr/bin/env python3
"""Draws the app icons (a clock on warm amber) into public/. Run from frontend/: python3 scripts/make-icons.py

The generated PNGs are committed, so this only needs to run when the design changes. Needs Pillow.
"""
import math
from pathlib import Path

from PIL import Image, ImageDraw

HONEY = (232, 145, 45, 255)       # #E8912D
CREAM = (255, 248, 240, 255)      # #FFF8F0
TERRACOTTA = (180, 71, 42, 255)   # #B4472A
SS = 4                            # supersampling for smooth edges


def draw_icon(size: int, *, maskable: bool) -> Image.Image:
    s = size * SS
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    if maskable:
        d.rectangle([0, 0, s, s], fill=HONEY)          # full bleed: the OS applies its own mask
        scale = 0.56                                   # keep the clock inside the safe zone
    else:
        d.rounded_rectangle([0, 0, s - 1, s - 1], radius=int(s * 0.22), fill=HONEY)
        scale = 0.68

    cx = cy = s / 2
    r = s * scale / 2
    ring = r * 0.16
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=CREAM)
    d.ellipse([cx - r + ring, cy - r + ring, cx + r - ring, cy + r - ring], fill=HONEY)

    def hand(angle_deg: float, length: float, width: float, color):
        a = math.radians(angle_deg - 90)
        x, y = cx + math.cos(a) * length, cy + math.sin(a) * length
        d.line([cx, cy, x, y], fill=color, width=int(width))
        d.ellipse([x - width / 2, y - width / 2, x + width / 2, y + width / 2], fill=color)

    hand(0, r * 0.62, ring * 0.9, CREAM)        # minute hand at 12
    hand(120, r * 0.40, ring * 0.9, CREAM)      # hour hand at 4
    dot = ring * 0.8
    d.ellipse([cx - dot, cy - dot, cx + dot, cy + dot], fill=TERRACOTTA)

    return img.resize((size, size), Image.LANCZOS)


out = Path(__file__).resolve().parent.parent / "public"
draw_icon(192, maskable=False).save(out / "pwa-192.png")
draw_icon(512, maskable=False).save(out / "pwa-512.png")
draw_icon(512, maskable=True).save(out / "pwa-maskable-512.png")
draw_icon(180, maskable=False).save(out / "apple-touch-icon.png")
print("icons written to", out)
