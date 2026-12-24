#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""枚举主线选项好感/勇气，核对四结局可达，并确认双重结算已拆除。"""
from __future__ import annotations

import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def load(rel):
    return json.loads((ROOT / rel).read_text(encoding="utf-8"))


def choice_groups():
    groups = []
    for p in sorted((ROOT / "data/dialogues").glob("*.json")):
        data = json.loads(p.read_text(encoding="utf-8"))
        for gid, g in (data.get("choices") or {}).items():
            opts = g.get("options") or []
            groups.append((p.stem, gid, opts))
    return groups


def ending(aff, cou, hidden, e):
    if hidden >= 4 and aff < e["hiddenAffectionMax"]:
        return "hidden"
    if aff >= e["sunnyAffection"] and cou >= e["sunnyCourage"]:
        return "sunny"
    if aff >= e["southAffection"] and cou >= e["southCourage"]:
        return "south"
    return "hermit"


def audit_double_count():
    problems = []
    checks = {
        "scripts/chapters/Ch05.cs": r"OnGoodnightChosen[\s\S]{0,400}AddCourage",
        "scripts/chapters/Ch08.cs": r"OnRiverChosen[\s\S]{0,250}AddCourage",
        "scripts/chapters/Ch11.cs": r"OnExWechatChosen[\s\S]{0,250}AddAffection",
    }
    for rel, pat in checks.items():
        text = (ROOT / rel).read_text(encoding="utf-8")
        if re.search(pat, text):
            problems.append(f"double-count still in {rel}")
    return problems


def main():
    numeric = load("data/numeric/numeric.json")
    e = numeric["endings"]
    groups = choice_groups()
    min_aff = max_aff = 50
    min_cou = max_cou = 50
    min_path = []
    max_path = []
    for ch, gid, opts in groups:
        affs = [int(o.get("affection") or 0) for o in opts]
        cous = [int(o.get("courage") or 0) for o in opts]
        min_aff += min(affs)
        max_aff += max(affs)
        min_cou += min(cous)
        max_cou += max(cous)
        min_path.append(f"{ch}_{gid}:{min(affs):+d}")
        max_path.append(f"{ch}_{gid}:{max(affs):+d}")

    # 约会冷场固定加好感：S+4 / A+3 / B+2
    battle = {"S": 4, "A": 3, "B": 2}
    report = {
        "choice_groups": len(groups),
        "affection_min_choices": min_aff,
        "affection_max_choices": max_aff,
        "courage_min_choices": min_cou,
        "courage_max_choices": max_cou,
        "thresholds": e,
        "paths": {},
        "double_count_problems": audit_double_count(),
    }

    # 克制路线：全选最低好感 + B 级冷场 + 四隐藏
    restrained_aff = min_aff + battle["B"]
    restrained_cou = min_cou + 1
    report["paths"]["restrained_hidden"] = {
        "affection": restrained_aff,
        "courage": restrained_cou,
        "ending": ending(restrained_aff, restrained_cou, 4, e),
        "ok": ending(restrained_aff, restrained_cou, 4, e) == "hidden",
    }
    # 克制但冷场打出 S，仍应能进隐藏
    restrained_s = min_aff + battle["S"]
    report["paths"]["restrained_hidden_even_if_S"] = {
        "affection": restrained_s,
        "ending": ending(restrained_s, restrained_cou, 4, e),
        "ok": ending(restrained_s, restrained_cou, 4, e) == "hidden",
    }
    # 高好感高勇气 + 未集齐隐藏 → 晴天
    sunny_aff = max(e["sunnyAffection"], 70)
    sunny_cou = max(e["sunnyCourage"], 65)
    report["paths"]["sunny"] = {
        "ending": ending(sunny_aff, sunny_cou, 0, e),
        "ok": ending(80, 80, 0, e) == "sunny" and max_aff >= e["sunnyAffection"] and max_cou >= e["sunnyCourage"],
    }
    report["paths"]["south"] = {
        "ending": ending(55, 55, 0, e),
        "ok": ending(55, 55, 0, e) == "south",
    }
    report["paths"]["hermit"] = {
        "ending": ending(40, 40, 0, e),
        "ok": ending(40, 40, 0, e) == "hermit" and (min_aff < e["southAffection"] or min_cou < e["southCourage"]),
    }
    # 隐藏优先于晴天：高数值但若好感仍低于隐藏线且集齐，走隐藏
    report["paths"]["hidden_beats_sunny"] = {
        "ok": ending(60, 80, 4, e) == "hidden",
    }

    growth = numeric["growth"]
    order = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 18, 14, 15, 16, 19, 20, 21, 17]
    total = 0
    for ch in order:
        total += growth["chapterAwards"].get(str(ch), growth["chapterAwardDefault"])
    last = growth["stages"][-1]["min"]
    report["growth"] = {
        "chapter_total": total,
        "with_B": total + growth["battleAwardB"],
        "last_stage": last,
        "reachable_main_story": total >= last,
    }

    ok = (
        report["paths"]["restrained_hidden"]["ok"]
        and report["paths"]["restrained_hidden_even_if_S"]["ok"]
        and report["paths"]["sunny"]["ok"]
        and report["paths"]["south"]["ok"]
        and report["paths"]["hermit"]["ok"]
        and report["growth"]["reachable_main_story"]
        and not report["double_count_problems"]
    )
    report["ok"] = ok
    print(json.dumps(report, ensure_ascii=False, indent=2))
    out = Path("/opt/cursor/artifacts/ending_reachability.json")
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    raise SystemExit(0 if ok else 1)


if __name__ == "__main__":
    main()
