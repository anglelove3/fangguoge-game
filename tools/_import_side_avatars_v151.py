# -*- coding: utf-8 -*-
"""Crop front view from 三视图 sheets → WeChat avatars (v1.51)."""
from __future__ import annotations

from pathlib import Path

import numpy as np
from PIL import Image

base = Path(r"d:\游戏创作\开始懂了（基于放过哥的故事）")
archive = base / r"美术打磨\_runtime_backup_before_v151"
archive.mkdir(parents=True, exist_ok=True)
chat = base / r"assets\art\chat"

JOBS = [
    (r"美术打磨\角色\俊杰\三视图.jpg", "avatar_junjie.png"),
    (r"美术打磨\角色\小米师妹\三视图.jpg", "avatar_xiaomi.png"),
    (r"美术打磨\角色\诚哥\三视图.jpg", "avatar_chengge.png"),
    (r"美术打磨\角色\三金师兄\三视图.jpg", "avatar_sanjin.png"),
]


def backup(path: Path) -> None:
    if path.exists() and not (archive / path.name).exists():
        (archive / path.name).write_bytes(path.read_bytes())
        print(f"backup {path.name}")


def face_from_three_view(sheet: Image.Image) -> Image.Image:
    w, h = sheet.size
    panel_w = w // 3
    panel = np.array(sheet.crop((0, 0, panel_w, h)))
    gray = panel.mean(axis=2)
    mask = gray < 210
    ys, xs = np.where(mask)
    if len(xs) < 100:
        # fallback: geometric upper square
        side = min(panel_w, int(h * 0.32))
        left = (panel_w - side) // 2
        top = int(h * 0.02)
        return sheet.crop((left, top, left + side, top + side))

    ctop, cbot = int(ys.min()), int(ys.max())
    cleft, cright = int(xs.min()), int(xs.max())
    chead_bot = ctop + int((cbot - ctop) * 0.24)
    pad = 20
    hx0 = max(0, cleft - pad)
    hx1 = min(panel_w - 1, cright + pad)
    hy0 = max(0, ctop - 10)
    hy1 = min(h - 1, chead_bot + pad)
    cx = (hx0 + hx1) // 2
    cy = (hy0 + hy1) // 2
    side = int(max(hx1 - hx0, hy1 - hy0) * 1.1)
    side = max(side, 240)
    left = max(0, cx - side // 2)
    top = max(0, cy - side // 2)
    if left + side > panel_w:
        left = max(0, panel_w - side)
    if top + side > h:
        top = h - side
    return sheet.crop((left, top, left + side, top + side))


def cover_fit(im: Image.Image, tw: int, th: int) -> Image.Image:
    scale = max(tw / im.width, th / im.height)
    nw, nh = int(im.width * scale), int(im.height * scale)
    resized = im.resize((nw, nh), Image.Resampling.LANCZOS)
    left = (nw - tw) // 2
    top = (nh - th) // 2
    return resized.crop((left, top, left + tw, top + th))


def main() -> None:
    for src_rel, dest_name in JOBS:
        src = Image.open(base / src_rel).convert("RGB")
        face = face_from_three_view(src).resize((512, 512), Image.Resampling.LANCZOS)
        dest = chat / dest_name
        backup(dest)
        face.convert("RGBA").save(dest, "PNG")
        print(f"wrote {dest_name}")

    # 约会场景 → ch18 背景 v3
    scene = Image.open(base / r"美术打磨\角色\约会场景_全身稿_v1.jpg").convert("RGB")
    out = cover_fit(scene, 1920, 1080)
    bg = base / r"assets\art\backgrounds\ch18_date_v3.jpg"
    if (base / r"assets\art\backgrounds\ch18_date_v2.jpg").exists():
        bak = archive / "ch18_date_v2.jpg"
        if not bak.exists():
            bak.write_bytes((base / r"assets\art\backgrounds\ch18_date_v2.jpg").read_bytes())
    out.save(bg, "JPEG", quality=92)
    print(f"wrote ch18_date_v3.jpg {out.size}")

    # 同框配色也升一版备用（可选章内静帧）
    duo = Image.open(base / r"美术打磨\角色\约会穿搭_同框配色_v3.jpg").convert("RGB")
    duo_out = cover_fit(duo, 1920, 1080)
    duo_path = base / r"assets\art\backgrounds\ch18_date_outfit_v3.jpg"
    duo_out.save(duo_path, "JPEG", quality=92)
    print(f"wrote ch18_date_outfit_v3.jpg {duo_out.size}")


if __name__ == "__main__":
    main()
