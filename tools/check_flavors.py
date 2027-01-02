#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
闲笔点位完整性检查（"点万物有回应"）

交叉核对：
  1. data/flavor/*.json 可解析，spots 字段齐全
  2. 每个热点 id 非空、同文件不重复
  3. x/y/w/h 落在画面比例内，宽高为正
  4. lines 非空，每句有 text
  5. FlavorSpots.WiredStems 与活动 JSON 一一对应（_archive 不计）
  6. 章节脚本里的 FlavorSpots.Create / MakeFlavorLayer stem 都能落到文件
  7. 活动 JSON 没有孤儿（有文件却没接线）
  8. 对应章节场景 scenes/chapters 存在

跑法：python3 tools/check_flavors.py
"""
from __future__ import annotations

import json
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
os.chdir(ROOT)

FLAVOR_DIR = "data/flavor"
CHAPTER_SCRIPT_DIR = "scripts/chapters"
CHAPTER_SCENE_DIR = "scenes/chapters"
FLAVOR_SPOTS_CS = "scripts/ui/FlavorSpots.cs"

problems: list[str] = []


def fail(msg: str) -> None:
    problems.append(msg)


def load_json(path: str):
    try:
        with open(path, encoding="utf-8") as fh:
            return json.load(fh)
    except Exception as exc:
        fail(f"[JSON] {path} 解析失败: {exc}")
        return None


def parse_wired_stems() -> list[str]:
    text = open(FLAVOR_SPOTS_CS, encoding="utf-8").read()
    match = re.search(r"WiredStems\s*=\s*\{(.*?)\};", text, re.S)
    if not match:
        fail(f"[WIRE] {FLAVOR_SPOTS_CS} 找不到 WiredStems")
        return []
    return re.findall(r'"([^"]+)"', match.group(1))


def chapter_id_from_script(text: str) -> str | None:
    match = re.search(r'const string ChapterId\s*=\s*"([^"]+)"', text)
    return match.group(1) if match else None


def collect_script_stems() -> dict[str, list[str]]:
    """stem -> 引用它的脚本路径列表"""
    found: dict[str, list[str]] = {}
    for name in sorted(os.listdir(CHAPTER_SCRIPT_DIR)):
        if not name.endswith(".cs"):
            continue
        path = os.path.join(CHAPTER_SCRIPT_DIR, name)
        text = open(path, encoding="utf-8").read()
        stems: list[str] = []
        stems += re.findall(r'FlavorSpots\.Create\([^,\n]+,\s*"([^"]+)"\)', text)
        stems += re.findall(r'MakeFlavorLayer\((?:[^,\n]+,\s*)?"([^"]+)"\)', text)
        if re.search(r"FlavorSpots\.Create\([^,\n]+,\s*ChapterId\)", text):
            chapter_id = chapter_id_from_script(text)
            if chapter_id:
                stems.append(chapter_id)
            else:
                fail(f"[WIRE] {path} 用 ChapterId 接线，但找不到 const string ChapterId")
        for stem in stems:
            found.setdefault(stem, []).append(path)
    return found


def scene_path_for_stem(stem: str) -> str | None:
    if stem == "prologue":
        return os.path.join(CHAPTER_SCENE_DIR, "prologue", "prologue.tscn")
    match = re.match(r"ch(\d{2})", stem)
    if not match:
        return None
    num = match.group(1)
    return os.path.join(CHAPTER_SCENE_DIR, f"ch{num}", f"ch{num}.tscn")


def check_spot(path: str, index: int, spot: dict, seen_ids: set[str]) -> None:
    loc = f"{path} spots[{index}]"
    if not isinstance(spot, dict):
        fail(f"[SPOT] {loc} 不是对象")
        return

    spot_id = spot.get("id")
    if not isinstance(spot_id, str) or not spot_id.strip():
        fail(f"[SPOT] {loc} 缺少非空 id")
    elif spot_id in seen_ids:
        fail(f"[SPOT] {path} 重复 id: {spot_id}")
    else:
        seen_ids.add(spot_id)

    for key in ("x", "y", "w", "h"):
        if key not in spot:
            fail(f"[SPOT] {loc} 缺少 {key}")
            return
        value = spot[key]
        if not isinstance(value, (int, float)):
            fail(f"[SPOT] {loc} {key} 不是数字")
            return

    x, y, w, h = float(spot["x"]), float(spot["y"]), float(spot["w"]), float(spot["h"])
    if w <= 0 or h <= 0:
        fail(f"[SPOT] {loc} 宽高必须为正: w={w} h={h}")
    if x < 0 or y < 0 or x > 1 or y > 1:
        fail(f"[SPOT] {loc} 起点越界: x={x} y={y}")
    if x + w > 1.05 or y + h > 1.05:
        fail(f"[SPOT] {loc} 矩形超出画面: x+w={x + w:.3f} y+h={y + h:.3f}")

    lines = spot.get("lines")
    if not isinstance(lines, list) or not lines:
        fail(f"[SPOT] {loc} lines 为空")
        return
    for line_i, line in enumerate(lines):
        if not isinstance(line, dict):
            fail(f"[SPOT] {loc} lines[{line_i}] 不是对象")
            continue
        text = line.get("text")
        if not isinstance(text, str) or not text.strip():
            fail(f"[SPOT] {loc} lines[{line_i}] 缺少 text")


def check_flavor_file(path: str) -> None:
    data = load_json(path)
    if data is None:
        return
    if not isinstance(data, dict):
        fail(f"[JSON] {path} 根节点不是对象")
        return
    spots = data.get("spots")
    if not isinstance(spots, list) or not spots:
        fail(f"[JSON] {path} 缺少非空 spots")
        return
    seen_ids: set[str] = set()
    for i, spot in enumerate(spots):
        check_spot(path, i, spot, seen_ids)


def main() -> int:
    if not os.path.isdir(FLAVOR_DIR):
        fail(f"[PATH] 找不到 {FLAVOR_DIR}")
        print_report()
        return 1

    active_files = sorted(
        name for name in os.listdir(FLAVOR_DIR) if name.endswith(".json")
    )
    active_stems = [os.path.splitext(name)[0] for name in active_files]

    for name in active_files:
        check_flavor_file(os.path.join(FLAVOR_DIR, name))

    wired = parse_wired_stems()
    wired_set = set(wired)
    active_set = set(active_stems)
    script_map = collect_script_stems()
    script_set = set(script_map)

    if len(wired) != len(wired_set):
        fail("[WIRE] WiredStems 有重复 stem")

    for stem in wired:
        path = os.path.join(FLAVOR_DIR, f"{stem}.json")
        if not os.path.isfile(path):
            fail(f"[MISS] WiredStems 有 {stem}，但缺少 {path}")

    for stem in active_stems:
        if stem not in wired_set:
            fail(f"[ORPHAN] {FLAVOR_DIR}/{stem}.json 不在 WiredStems 里")

    for stem in wired:
        if stem not in script_set:
            fail(f"[WIRE] WiredStems 有 {stem}，但章节脚本没有 FlavorSpots.Create / MakeFlavorLayer")

    for stem, paths in sorted(script_map.items()):
        path = os.path.join(FLAVOR_DIR, f"{stem}.json")
        if not os.path.isfile(path):
            fail(f"[BROKEN] {', '.join(paths)} 接线 {stem}，但缺少 {path}")
        if stem not in wired_set:
            fail(f"[WIRE] {', '.join(paths)} 接线 {stem}，但不在 WiredStems 里")
        scene = scene_path_for_stem(stem)
        if scene is None:
            fail(f"[SCENE] 无法从 stem {stem} 推断章节场景")
        elif not os.path.isfile(scene):
            fail(f"[SCENE] {stem} 对应场景不存在: {scene}")

    expected_scripts = ["Prologue.cs"] + [f"Ch{n:02d}.cs" for n in range(1, 22)]
    for name in expected_scripts:
        path = os.path.join(CHAPTER_SCRIPT_DIR, name)
        if not os.path.isfile(path):
            fail(f"[CHAPTER] 缺少章节脚本 {path}")
            continue
        text = open(path, encoding="utf-8").read()
        if "FlavorSpots.Create" not in text and "MakeFlavorLayer" not in text:
            fail(f"[CHAPTER] {path} 没有挂上点万物有回应")
        if name == "Ch17.cs" and "ApplyEndingHomeArt();" in text.split("OnChapterReady")[1].split("RestoreChapterProgress")[0]:
            fail("[CHAPTER] Ch17.cs 进章就换结局 CG，小屋闲笔会被关掉")

    print_report(active_stems, wired, script_map)
    return 1 if problems else 0


def print_report(active_stems=None, wired=None, script_map=None) -> None:
    if problems:
        print(f"flavor check failed: {len(problems)} problem(s)")
        for item in problems:
            print(f"  - {item}")
        return
    n_files = len(active_stems or [])
    n_wired = len(wired or [])
    n_script = len(script_map or {})
    print(
        f"flavor check passed: {n_files} active json, "
        f"{n_wired} wired stems, {n_script} script stems, 0 orphaned, 0 broken"
    )


if __name__ == "__main__":
    sys.exit(main())
