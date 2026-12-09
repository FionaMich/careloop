#!/usr/bin/env python3
"""Render a terminal transcript as a JPG for the README: terminal-shot.py <title> <in.txt> <out.jpg>."""
import sys
from PIL import Image, ImageDraw, ImageFont

title, src, out = sys.argv[1:4]
lines = open(src).read().rstrip("\n").split("\n")
font = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSansMono.ttf", 15)
pad, lh = 18, 22
width = max(760, min(1400, max(font.getlength(l) for l in lines + [title]) + 2 * pad))
img = Image.new("RGB", (int(width), 42 + pad * 2 + lh * len(lines)), (24, 26, 32))
d = ImageDraw.Draw(img)
d.rectangle([0, 0, width, 42], fill=(38, 41, 50))
for i, c in enumerate([(255, 95, 86), (255, 189, 46), (39, 201, 63)]):
    d.ellipse([14 + i * 22, 14, 28 + i * 22, 28], fill=c)
d.text((90, 12), title, font=font, fill=(200, 204, 212))
y = 42 + pad
for l in lines:
    colour = (120, 220, 140) if ("succeeded" in l or "Passed" in l or "docker-ok" in l) else (255, 120, 110) if ("failed: " in l and not l.strip().endswith(": 0")) or "| Failed" in l else (214, 218, 226)
    if l.startswith("$ "):
        colour = (130, 170, 255)
    d.text((pad, y), l, font=font, fill=colour)
    y += lh
img.save(out, "JPEG", quality=90)
print(out)
