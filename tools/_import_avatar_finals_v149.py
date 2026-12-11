# -*- coding: utf-8 -*-
"""One-shot: 美术打磨头像定稿 → runtime chat/portraits PNGs."""
from __future__ import annotations

from pathlib import Path

from PIL import Image

base = Path(r"D:\游戏创作\开始懂了（基于放过哥的故事）")
src_jie = base / r"美术打磨\角色\江晚萤\头像定稿_约会妆_v1.jpg"
src_lx = base / r"美术打磨\角色\陆洵\头像定稿_v1.jpg"
src_jg = base / r"美术打磨\角色\金艮\头像定稿_v1.jpg"
chat = base / r"assets\art\chat"
portraits = base / r"assets\portraits"
archive = base / r"美术打磨\_runtime_backup_before_v149"
archive.mkdir(parents=True, exist_ok=True)


def backup(path: Path) -> None:
    if path.exists():
        dest = archive / path.name
        if not dest.exists():
            dest.write_bytes(path.read_bytes())
            print(f"backup {path.name}")


def face_square(im: Image.Image, top_bias: float = 0.05) -> Image.Image:
    w, h = im.size
    side = min(w, h)
    left = (w - side) // 2
    top = max(0, int((h - side) * top_bias))
    if top + side > h:
        top = h - side
    return im.crop((left, top, left + side, top + side))


def save_rgba(im: Image.Image, path: Path, size: tuple[int, int] | None = None) -> None:
    out = im
    if size:
        out = im.resize(size, Image.Resampling.LANCZOS)
    if out.mode != "RGBA":
        out = out.convert("RGBA")
    out.save(path, "PNG")
    print(f"wrote {path.relative_to(base)} {out.size}")


def cover_fit(im: Image.Image, target: tuple[int, int], top_bias: float = 0.125) -> Image.Image:
    panel = im.convert("RGBA")
    scale = max(target[0] / panel.width, target[1] / panel.height)
    nw, nh = int(panel.width * scale), int(panel.height * scale)
    resized = panel.resize((nw, nh), Image.Resampling.LANCZOS)
    left = (nw - target[0]) // 2
    top = max(0, int((nh - target[1]) * top_bias))
    if top + target[1] > nh:
        top = nh - target[1]
    return resized.crop((left, top, left + target[0], top + target[1]))


def main() -> None:
    jie = Image.open(src_jie)
    jie_sq = face_square(jie, top_bias=0.02)
    # 仅江晚萤微信头像；勿动 her_avatar_v1（宝宝/朋友圈旧图）
    p = chat / "avatar_jie.png"
    backup(p)
    save_rgba(jie_sq, p, (256, 256))

    for name in ["jie_smile.png", "jie_cold_smile.png"]:
        p = portraits / name
        backup(p)
        save_rgba(jie_sq, p, (1024, 1024))

    lx = Image.open(src_lx)
    w, h = lx.size
    left_panel = lx.crop((0, 0, w // 2, h))
    lx_front_sq = face_square(left_panel, top_bias=0.0)

    p = chat / "mc_avatar_v1.png"
    backup(p)
    save_rgba(lx_front_sq, p, (512, 512))

    for name in ["luxun_cold_soft.png", "luxun_cold_smile.png"]:
        p = portraits / name
        backup(p)
        cropped = cover_fit(left_panel, (640, 720), top_bias=0.08)
        cropped.save(p, "PNG")
        print(f"wrote {p.relative_to(base)} {cropped.size}")

    jg = Image.open(src_jg)
    w, h = jg.size
    jg_left = jg.crop((0, 0, w // 2, h))
    jg_sq = face_square(jg_left, top_bias=0.0)
    p = chat / "avatar_jingen.png"
    backup(p)
    save_rgba(jg_sq, p, (512, 512))

    print("DONE")


if __name__ == "__main__":
    main()
