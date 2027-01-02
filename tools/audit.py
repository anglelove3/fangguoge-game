#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
静态审计（第十六章起重建，2026-10-21）

检查项：
  1. data 下全部 JSON 可解析
  2. .cs / .tscn / .json 里的 res:// 引用全部存在（排除运行时拼接的动态路径；
     可选 Live2D 本机件缺失只 [WARN]，不断开 CI）
  3. 对白 key：代码里 PlaySequence/showChoice 引用的 key 必须在该章 dialogues json 里存在
  4. 章末卡：「—— 第X章 完 ——」的章号必须与文件名 NN 一致，且每章都要有
  5. 节点契约：章节代码 GetNode 路径必须存在于对应 tscn
  6. 心声引用：sequences 里的 heartChoice 必须在同文件 hearts 里
  7. 回顾条目：demo_review 的每条 choice 必须解析得出选项文字、无重复
  8. 回廊封面：gallery.json 的 bg 文件必须存在、章号无重复
  9. 朋友圈门控：posts 的 requiresChoice 必须解析得出，afterChapter 在范围内
  10. UI 文案 key：代码里 DataStore.Text("...") 的 key 必须在 ui_text.json 里
  11. 朋友圈门控（上）
  12. 文案巡检：text_scan 的硬性问题（半角标点/引号配平/误叠字等）；
      「感叹问号叠用（人工看）」是人物声口，豁免不报

跑法：python tools/audit.py
"""
import json
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
os.chdir(ROOT)

CN = "零一二三四五六七八九十"


def cn_num(n: int) -> str:
    """1..99 转中文（够到第十七章）"""
    if n <= 10:
        return "十" if n == 10 else CN[n]
    if n < 20:
        return "十" + CN[n % 10]
    tens, ones = divmod(n, 10)
    return CN[tens] + "十" + (CN[ones] if ones else "")


problems = []
warnings = []

# Live2D 正式角色模型与 Cubism Core 是本机投放件：GitHub / CI 不入库，
# 游戏侧无文件时回退水彩 L2 / 静帧。缺这些只警告，其它断链仍红。
OPTIONAL_LIVE2D_REFS = {
    "res://assets/live2d/jie/Jie.model3.json",
    "res://assets/live2d/luxun/Luxun.model3.json",
    "res://addons/gd_cubism/bin/windows/x86_64/Live2DCubismCore.dll",
    "res://addons/gd_cubism/bin/macos/libLive2DCubismCore.dylib",
    "res://addons/gd_cubism/bin/linux/x86_64/libLive2DCubismCore.so",
}
OPTIONAL_LIVE2D_PREFIXES = (
    "assets/live2d/jie/",
    "assets/live2d/luxun/",
    "addons/gd_cubism/bin/",
)


def is_optional_live2d_ref(ref: str) -> bool:
    """正式角色模型 / Cubism Core 本机件：仓库里可以没有。"""
    if ref in OPTIONAL_LIVE2D_REFS:
        return True
    rel = ref.replace("res://", "").replace("\\", "/")
    return rel.startswith(OPTIONAL_LIVE2D_PREFIXES)

# ---------- 1. JSON ----------
json_files = []
for dirpath, _, files in os.walk("data"):
    for f in files:
        if f.endswith(".json"):
            json_files.append(os.path.join(dirpath, f))

for p in json_files:
    try:
        with open(p, encoding="utf-8") as fh:
            json.load(fh)
    except Exception as e:
        problems.append(f"[JSON] {p} 解析失败: {e}")

# ---------- 2. res:// 引用 ----------
ref_re = re.compile(r'res://[^"\')\s]+')
skip_re = re.compile(r'\{|=|%')  # 动态拼接的跳过
checked = 0
for dirpath, _, files in os.walk("."):
    if ".git" in dirpath or ".godot" in dirpath:
        continue
    for f in files:
        if not f.endswith((".cs", ".tscn", ".json", ".cfg", ".godot")):
            continue
        p = os.path.join(dirpath, f)
        try:
            text = open(p, encoding="utf-8").read()
        except Exception:
            continue
        for ref in ref_re.findall(text):
            if skip_re.search(ref) or ref.endswith("/"):
                continue
            rel = ref.replace("res://", "")
            if not os.path.exists(rel):
                if is_optional_live2d_ref(ref):
                    msg = f"[WARN] optional Live2D asset not present in repo: {ref} (from {p})"
                    if msg not in warnings:
                        warnings.append(msg)
                else:
                    problems.append(f"[REF] {p} → {ref} 不存在")
            checked += 1

# ---------- 3. 对白 key ----------
seq_re = re.compile(r'PlaySequence\(\s*ChapterId\s*,\s*\$?"([^"]+)"')
choice_re = re.compile(r'ShowChoice\(\s*ChapterId\s*,\s*"([^"]+)"')
key_checked = 0
for dirpath, _, files in os.walk("scripts"):
    for f in files:
        if not f.endswith(".cs"):
            continue
        p = os.path.join(dirpath, f)
        text = open(p, encoding="utf-8").read()
        missing = []
        for key in seq_re.findall(text) + choice_re.findall(text):
            if "{" in key:
                continue  # 动态 key 跳过
            missing.append(key)
        if not missing:
            continue
        # 找这章的 dialogues json（脚本名 ChNN.cs → data/dialogues/chNN.json）
        m = re.match(r"Ch(\d+)\.cs$", f)
        if not m:
            continue
        jp = f"data/dialogues/ch{m.group(1)}.json"
        if not os.path.exists(jp):
            problems.append(f"[KEY] {p} 找不到 {jp}")
            continue
        data = json.load(open(jp, encoding="utf-8"))
        names = set(data.get("sequences", {}).keys()) | set(data.get("choices", {}).keys()) | set(
            data.get("hearts", {}).keys())
        for k in missing:
            if k not in names:
                problems.append(f"[KEY] {p} 引用的 key「{k}」不在 {jp}")
            key_checked += 1

# ---------- 3.5 序列类型（2026-10-21 血泪：sequences 值必须是数组） ----------
for p in json_files:
    if not re.search(r"dialogues[/\\]ch\d+\.json$", p):
        continue
    d = json.load(open(p, encoding="utf-8"))
    for name, val in (d.get("sequences") or {}).items():
        if not isinstance(val, list):
            problems.append(f"[SEQ] {p} 的 sequences.{name} 不是数组（DialogueManager 会静默找不到序列）")

# ---------- 4. 章末卡 ----------
card_re = re.compile(r"—— 第([零一二三四五六七八九十]+)章 完 ——")
card_checked = 0
for dirpath, _, files in os.walk("data/dialogues"):
    for f in sorted(files):
        m = re.match(r"ch(\d+)\.json$", f)
        if not m:
            continue
        n = int(m.group(1))
        p = os.path.join(dirpath, f)
        raw = open(p, encoding="utf-8").read()
        if n >= 18:
            # 18 是约会插章，19/20 是第十七章之后的旅行篇：标题与章末卡都不带章号，只写「完」
            if "—— 完 ——" not in raw:
                problems.append(f"[CARD] {p} 缺章末卡（插章/旅行篇应为「—— 完 ——」）")
            card_checked += 1
            continue
        found = card_re.findall(raw)
        if not found:
            problems.append(f"[CARD] {p} 缺章末卡")
            continue
        want = cn_num(n)
        for got in found:
            if got != want:
                problems.append(f"[CARD] {p} 章末卡写的是「第{got}章」，应为「第{want}章」")
        card_checked += 1

# ---------- 5. 节点契约（2026-10-22 新增）：代码 GetNode 路径必须存在于 tscn ----------
# 血泪：ch16 漏了 ChapterTitle 节点 → titleLabel=null → TweenProperty 报 rp_target null。
# 做法：把本章 tscn 的节点树解析成路径集合，再核对 .cs 里所有 GetNode<...>("A/B") 的路径。
import glob as _glob

tscn_re = re.compile(r'\[node name="([^"]+)" type="[^"]*"(?: parent="([^"]+)")?')
getnode_re = re.compile(r'GetNode(?:OrNull)?<[^>]+>\(\s*"([^"]+)"')

def tscn_paths(path):
    """返回 tscn 里所有节点的路径集合（相对根），如 Hotspots/QteBtn"""
    nodes = {}   # 节点名 -> 父路径
    for line in open(path, encoding='utf-8'):
        m = tscn_re.match(line.strip())
        if not m:
            continue
        name, parent = m.group(1), m.group(2)
        if parent is None:
            nodes[name] = ""          # 根
        elif parent == ".":
            nodes[name] = ""          # 直接挂在根下
        else:
            nodes[name] = parent
    # 组装完整路径
    full = set()
    for name, parent in nodes.items():
        if parent == "":
            full.add(name)
        else:
            # 父路径可能本身是嵌套（Panel/VBox）
            full.add(f"{parent}/{name}")
    # 逐层补全（把 parent 的祖先也拼出来）
    out = set()
    for f in full:
        parts = f.split("/")
        for i in range(1, len(parts) + 1):
            out.add("/".join(parts[:i]))
    return out

node_checked = 0
# 全局动态节点名：HotspotGlow 这类组件会在运行时给别的节点挂子节点（如 SoftGlow），
# 它们不在任何 tscn 里，但 GetNode 是合法的——按全库 Name 赋值收集，避免误报。
global_built = set()
for _cs in _glob.glob("scripts/**/*.cs", recursive=True):
    global_built |= set(re.findall(r'Name\s*=\s*"([^"]+)"', open(_cs, encoding="utf-8").read()))

for cs in sorted(_glob.glob("scripts/chapters/Ch*.cs")):
    m = re.search(r"Ch(\d+)\.cs$", cs)
    if not m:
        continue
    tscn = f"scenes/chapters/ch{m.group(1)}/ch{m.group(1)}.tscn"
    if not os.path.exists(tscn):
        problems.append(f"[NODE] {cs} 找不到对应场景 {tscn}")
        continue
    paths = tscn_paths(tscn)
    src = open(cs, encoding="utf-8").read()
    # 代码里 new 出来并命名过的节点（如 new RainWindow { Name = "RainWindowFx" }）——
    # 这类节点不在 tscn 里，是运行时自建的，不算契约缺失
    self_built = set(re.findall(r'Name\s*=\s*"([^"]+)"', src))
    for ref in getnode_re.findall(src):
        if "{" in ref:
            continue  # 动态路径跳过
        node_checked += 1
        if ref not in paths and ref not in self_built and ref not in global_built:
            problems.append(f"[NODE] {cs} 找不到节点「{ref}」（场景 {tscn}）")

print(f"节点契约：{node_checked} 处 GetNode 已核对")

# ---------- 6. 心声引用：sequences 里的 heartChoice 必须在同文件 hearts 里 ----------
heart_checked = 0
dialogues = {}
for p in json_files:
    m = re.search(r"dialogues[/\\](\w+)\.json$", p)
    if m:
        dialogues[m.group(1)] = json.load(open(p, encoding="utf-8"))

def walk_lines(obj):
    if isinstance(obj, dict):
        yield obj
        for v in obj.values():
            yield from walk_lines(v)
    elif isinstance(obj, list):
        for v in obj:
            yield from walk_lines(v)

for stem, d in dialogues.items():
    hearts = d.get("hearts") or {}
    for node in walk_lines(d.get("sequences") or {}):
        hc = node.get("heartChoice")
        if hc:
            heart_checked += 1
            if hc not in hearts:
                problems.append(f"[HEART] dialogues/{stem}.json 的 heartChoice「{hc}」在 hearts 里不存在")

print(f"心声引用：{heart_checked} 处")

# ---------- 7. 选择 id 解析（回顾条目 / 朋友圈门控共用） ----------
recorded_literals = set()
for dirpath, _, files in os.walk("scripts"):
    for f in files:
        if f.endswith(".cs"):
            recorded_literals |= set(re.findall(
                r'RecordChoice\(\s*"([^"]+)"', open(os.path.join(dirpath, f), encoding="utf-8").read()))

def choice_resolvable(choice_id):
    """{章}_{组} 能在该章 dialogues 的 choices/hearts 里找到，或是代码里记账的运行时 id"""
    if choice_id in recorded_literals:
        return True
    for stem, d in dialogues.items():
        if choice_id.startswith(stem + "_"):
            group = choice_id[len(stem) + 1:]
            if group.startswith("heart_"):
                return group[6:] in (d.get("hearts") or {})
            return group in (d.get("choices") or {}) or group in (d.get("hearts") or {})
    return False

# ---------- 8. 回顾条目：choice 必须解析得出选项文字 ----------
review_checked = 0
review_path = "data/text/demo_review.json"
if os.path.exists(review_path):
    items = json.load(open(review_path, encoding="utf-8")).get("items", [])
    seen_ids = set()
    for it in items:
        review_checked += 1
        cid = it.get("choice", "")
        if cid in seen_ids:
            problems.append(f"[REVIEW] demo_review 条目重复：{cid}")
        seen_ids.add(cid)
        if not choice_resolvable(cid):
            problems.append(f"[REVIEW] demo_review 的「{cid}」在 dialogues 里找不到对应选项组")

print(f"回顾条目：{review_checked} 条")

# ---------- 9. 回廊封面：bg 文件必须存在，章号不重复 ----------
gallery_checked = 0
gallery_path = "data/text/gallery.json"
if os.path.exists(gallery_path):
    entries = json.load(open(gallery_path, encoding="utf-8")).get("entries", [])
    seen_ch = set()
    for e in entries:
        gallery_checked += 1
        if e.get("chapter") in seen_ch:
            problems.append(f"[GALLERY] gallery 章号重复：{e.get('chapter')}")
        seen_ch.add(e.get("chapter"))
        bg = (e.get("bg") or "").replace("res://", "")
        if not bg or not os.path.exists(bg):
            problems.append(f"[GALLERY] 第{e.get('chapter')}章封面不存在：{e.get('bg')}")
        thumb = (e.get("thumb") or "").replace("res://", "")
        if thumb and not os.path.exists(thumb):
            problems.append(f"[GALLERY] 第{e.get('chapter')}章缩略图不存在：{e.get('thumb')}")

print(f"回廊封面：{gallery_checked} 张")

# ---------- 10. 朋友圈门控：requiresChoice 必须解析得出，afterChapter 不能离谱 ----------
moment_checked = 0
moments_path = "data/moments.json"
if os.path.exists(moments_path):
    posts = json.load(open(moments_path, encoding="utf-8")).get("posts", [])
    for post in posts:
        moment_checked += 1
        rc = post.get("requiresChoice") or post.get("RequiresChoice") or ""
        if rc and not choice_resolvable(rc):
            problems.append(f"[MOMENT] 动态 {post.get('id')} 的 requiresChoice「{rc}」解析不出")
        ac = post.get("afterChapter", post.get("AfterChapter", 0)) or 0
        if ac < 0 or ac > 21:
            problems.append(f"[MOMENT] 动态 {post.get('id')} 的 afterChapter={ac} 超出范围")

print(f"朋友圈门控：{moment_checked} 条")

# ---------- 11. UI 文案 key：代码里 DataStore.Text("...") 必须在 ui_text.json 里 ----------
uitext_checked = 0
uitext_path = "data/text/ui_text.json"
if os.path.exists(uitext_path):
    ui_keys = set(json.load(open(uitext_path, encoding="utf-8")).keys())
    for dirpath, _, files in os.walk("scripts"):
        for f in files:
            if not f.endswith(".cs"):
                continue
            p = os.path.join(dirpath, f)
            for key in re.findall(r'DataStore\.Text\(\s*"([^"]+)"', open(p, encoding="utf-8").read()):
                uitext_checked += 1
                if key not in ui_keys:
                    problems.append(f"[UITEXT] {p} 引用的文案 key「{key}」不在 ui_text.json")

print(f"UI 文案 key：{uitext_checked} 处")

# ---------- 12. 文案巡检：半角标点再混进来，审计直接红 ----------
sys.path.insert(0, os.path.join(ROOT, "tools"))
import text_scan as _ts

scan_checked = 0
scan_files = []
for _d in _ts.TARGET_DIRS:
    if os.path.isdir(_d):
        for _f in sorted(os.listdir(_d)):
            if _f.endswith(".json"):
                scan_files.append(os.path.join(_d, _f))
scan_files += [_f for _f in _ts.TARGET_FILES if os.path.exists(_f)]
for _p in scan_files:
    _data = json.load(open(_p, encoding="utf-8"))
    _entries = []
    _ts.collect(_data, "", _entries)
    for _loc, _s in _entries:
        scan_checked += 1
        for _iss in _ts.check(_s):
            if _iss.startswith("感叹问号叠用"):
                continue  # 人物声口（！！/？？），人工确认保留，不进审计红线
            problems.append(f"[TEXT] {_p}{_loc}: {_iss} ← {_s[:40]}")

print(f"文案巡检：{scan_checked} 条")

# ---------- 汇总 ----------
print("=" * 56)
print(f"JSON 文件：{len(json_files)} 个")
print(f"res:// 引用：{checked} 条")
print(f"对白 key：{key_checked} 处")
print(f"章末卡：{card_checked} 章")
print("=" * 56)
if warnings:
    print(f"\n{len(warnings)} 条可选资源警告（不阻断 CI）：")
    for x in warnings:
        print("  " + x)
if problems:
    print(f"\n发现 {len(problems)} 个问题：")
    for x in problems:
        print("  " + x)
    sys.exit(1)
print("0 问题 ✓")
