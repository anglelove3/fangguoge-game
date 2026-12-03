#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
美术替换进度对照：美术打磨下各「替换前」备份 vs 游戏内现行文件，逐个比哈希。
  相同 = 游戏里还是旧图（未替换）；不同 = 已换新图；找不到 = 游戏内无此文件。
输出：美术打磨/替换进度对照表.md   用法：python tools/art_check.py
"""
import hashlib, os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
os.chdir(ROOT)

TRACKS = ["脸型统一_替换前", "卡祖笛位置_替换前", "场景/替换前", "角色/替换前头像"]
IMG_EXT = (".png", ".jpg", ".jpeg", ".webp")

def sha(p):
    h = hashlib.sha256()
    with open(p, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()

# 游戏内全部图片（文件名 -> 路径）
live = {}
for dirpath, _, files in os.walk("assets"):
    for fn in files:
        if fn.lower().endswith(IMG_EXT):
            live.setdefault(fn, os.path.join(dirpath, fn))

lines = ["# 美术替换进度对照表", "",
         "> 由 `tools/art_check.py` 生成：拿「替换前」备份与游戏内同名文件比哈希。", ""]
total = done = 0
for track in TRACKS:
    folder = os.path.join("美术打磨", *track.split("/"))
    if not os.path.isdir(folder):
        continue
    rows = []
    for fn in sorted(os.listdir(folder)):
        if not fn.lower().endswith(IMG_EXT):
            continue
        total += 1
        backup = os.path.join(folder, fn)
        target = live.get(fn)
        if target is None:
            status = "❓ 游戏内无此文件"
        elif sha(backup) == sha(target):
            status = "⬜ 未替换（游戏内仍是旧图）"
        else:
            status = "✅ 已替换"
            done += 1
        rows.append(f"| {fn} | {target or '—'} | {status} |")
    lines += [f"## {track}（{len(rows)} 张）", "",
              "| 备份文件 | 游戏内现行文件 | 状态 |", "|---|---|---|"] + rows + [""]

lines.insert(3, f"**总进度：{done} / {total} 已替换**")
lines.append("")
lines.append("说明：同一张图可能在多个轨里各有一份备份（不同轮次的打磨），以「脸型统一」轨为最终口径。")
out = os.path.join("美术打磨", "替换进度对照表.md")
with open(out, "w", encoding="utf-8") as f:
    f.write("\n".join(lines))
print(f"{done}/{total} 已替换 -> {out}")
