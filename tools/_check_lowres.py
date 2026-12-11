#!/usr/bin/env python3
from pathlib import Path
from PIL import Image
import re

root = Path("assets/art/backgrounds")
scene_imgs = set()
for p in Path("scenes").rglob("*.tscn"):
    for m in re.findall(r"backgrounds/([^\"']+)", p.read_text(encoding="utf-8")):
        scene_imgs.add(m)
low = []
for name in sorted(scene_imgs):
    fp = root / name
    if not fp.exists():
        low.append((name, "MISSING"))
        continue
    im = Image.open(fp)
    w, h = im.size
    if w < 1900 or h < 1000:
        low.append((name, f"{w}x{h}"))
print("scene low-res remaining", len(low))
for x in low:
    print(x)
