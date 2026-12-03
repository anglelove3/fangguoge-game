#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
文案巡检：扫 data 下对白/朋友圈/聊天/闲笔等玩家可见文本。
用法：python tools/text_scan.py          # 只报告
      python tools/text_scan.py --fix    # 报告 + 就地修正无歧义项（半角标点/重复标点/多余空格）
"""
import json, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
os.chdir(ROOT)

TARGET_DIRS = ["data/dialogues", "data/chat", "data/flavor", "data/notes", "data/text"]
TARGET_FILES = ["data/moments.json", "data/story_clock.json"]

CJK = r"\u4e00-\u9fff"
HALF_MAP = {",": "，", ".": "。", "!": "！", "?": "？", ";": "；", ":": "："}

def is_text_key(k):
    return k in ("text", "content", "title", "label", "desc", "description",
                 "hint", "body", "caption", "name", "prompt", "question")

def collect(obj, path, out):
    if isinstance(obj, dict):
        for k, v in obj.items():
            if isinstance(v, str) and is_text_key(k):
                out.append((path + "/" + k, v))
            else:
                collect(v, path + "/" + k, out)
    elif isinstance(obj, list):
        for i, v in enumerate(obj):
            collect(v, f"{path}[{i}]", out)

def check(s):
    issues = []
    # 半角标点贴中文
    for m in re.finditer(rf"[{CJK}][,.!?;:]|[,.!?;:][{CJK}]|[，。！？；：][,.!?;:]", s):
        issues.append(f"半角标点@{m.start()}:{m.group()!r}")
    # 重复标点（!!/?? 单独在后面人工看，这里只报 。，、；：的重复与...）
    for m in re.finditer(r"[。，、；：]{2,}|\.{3,}|。{2,}", s):
        issues.append(f"重复标点:{m.group()!r}")
    for m in re.finditer(r"!{2,}|\?{2,}|！{2,}|？{2,}", s):
        issues.append(f"感叹问号叠用(人工看):{m.group()!r}")
    # 引号/括号配平
    for a, b in [("「", "」"), ("“", "”"), ("‘", "’"), ("（", "）"), ("《", "》")]:
        if s.count(a) != s.count(b):
            issues.append(f"配平异常 {a}{b}: {s.count(a)}/{s.count(b)}")
    # 空格问题
    if "  " in s:
        issues.append("双空格")
    if re.search(rf"\s+[{ '，。！？；：、' }]", s):
        issues.append("标点前空格")
    if s != s.strip():
        issues.append("首尾空格")
    # 疑似叠字 typo
    for m in re.finditer(r"(的的|了了|是是|在在|地地|得得|他他|她她|我我|你你|这这|那那|就就|都都|也也|还还|又又|很很)", s):
        issues.append(f"疑似叠字:{m.group()!r}")
    # 单个破折号（非 ——）
    if re.search(r"(?<!—)—(?!—)", s):
        issues.append("单个破折号")
    # 英文句点式省略号
    if "..." in s or "…" in s and "……" not in s:
        issues.append("省略号样式")
    return issues

def fix(s):
    t = s.strip()
    t = re.sub(r" {2,}", " ", t)
    t = re.sub(rf"\s+([，。！？；：、])", r"\1", t)
    # 半角标点贴中文 -> 全角
    def rep(m):
        g = m.group()
        c = g[1] if len(g) == 2 and g[1] in HALF_MAP else g[0]
        return g.replace(c, HALF_MAP[c])
    t = re.sub(rf"[{CJK}][,.!?;:]|[,.!?;:][{CJK}]", rep, t)
    t = re.sub(r"[。，、；：]{2,}", lambda m: m.group()[0], t)
    t = t.replace("...", "……").replace("…", "……")
    t = re.sub(r"(?<!—)—(?!—)", "——", t)
    return t

def main():
    do_fix = "--fix" in sys.argv
    files = []
    for d in TARGET_DIRS:
        if os.path.isdir(d):
            for f in sorted(os.listdir(d)):
                if f.endswith(".json"):
                    files.append(os.path.join(d, f))
    files += [f for f in TARGET_FILES if os.path.exists(f)]

    total, with_issues, long_lines = 0, 0, []
    report = []
    for path in files:
        with open(path, encoding="utf-8") as fh:
            data = json.load(fh)
        entries = []
        collect(data, "", entries)
        changed = False
        for loc, s in entries:
            total += 1
            if len(s) >= 78:
                long_lines.append((len(s), path, s[:40]))
            iss = check(s)
            if iss:
                with_issues += 1
                report.append(f"{path}{loc}\n  {s[:80]}\n  -> {'; '.join(iss)}")
            if do_fix:
                ns = fix(s)
                if ns != s:
                    # 回写：按 loc 路径定位
                    keys = re.findall(r"/([^/\[\]]+)|\[(\d+)\]", loc)
                    node = data
                    seq = [a or b for a, b in keys]
                    for k in seq[:-1]:
                        node = node[int(k)] if k.isdigit() else node[k]
                    last = seq[-1]
                    if last.isdigit():
                        node[int(last)] = ns
                    else:
                        node[last] = ns
                    changed = True
        if do_fix and changed:
            with open(path, "w", encoding="utf-8") as fh:
                json.dump(data, fh, ensure_ascii=False, indent=2)
                fh.write("\n")
            report.append(f"[已修正] {path}")

    print(f"共 {total} 条文本，{with_issues} 条有疑似问题")
    for r in report:
        print(r)
    print(f"\n长句(>=78字) {len(long_lines)} 条：")
    for n, p, s in sorted(long_lines, reverse=True)[:15]:
        print(f"  {n}字 {p} {s}...")

if __name__ == "__main__":
    main()
