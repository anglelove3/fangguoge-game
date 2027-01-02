#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""《开始懂了》四结局可达性 + 成长曲线 + 冷场保卫战数值审计。

按实装口径复现：
  起点 StatStart=50，好感/勇气夹在 0–100；
  章节顺序 0 → 1..13 → 18 → 14..16 → 19..21 → 17；
  结局判定与 GameManager.GetEndingType 一致。

用法:
  python3 tools/sim_balance.py
  python3 tools/sim_balance.py --runs 240 --seed 20270102
"""
from __future__ import annotations

import argparse
import json
import math
import random
import sys
from collections import Counter, defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CHAPTER_ORDER = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 18, 14, 15, 16, 19, 20, 21, 17]
STAT_START = 50
STAT_MIN, STAT_MAX = 0, 100

# 剧情外、但主线必经或常见的数值（与章节脚本对齐）
HARD_EVENTS = {
    4: [{"id": "ch04_tug_release", "affection": 0, "courage": 4, "optional": False},
        {"id": "ch04_tug_slip", "affection": 0, "courage": 2, "optional": False, "alt": True}],
    8: [{"id": "ch08_river_timeout", "affection": 0, "courage": 4, "optional": True}],
    9: [{"id": "ch09_billiard_win", "affection": 0, "courage": 2, "optional": True},
        {"id": "ch09_billiard_tie", "affection": 0, "courage": 1, "optional": True, "alt": True},
        {"id": "ch09_billiard_lose", "affection": 0, "courage": 0, "optional": True, "alt": True}],
    15: [{"id": "ch15_qte_win", "affection": 0, "courage": 2, "optional": False},
         {"id": "ch15_qte_lose", "affection": 0, "courage": 1, "optional": False, "alt": True}],
}

BATTLE_STATS = {
    "S": {"affection": 4, "courage": 3, "growth_key": "battleAwardS"},
    "A": {"affection": 3, "courage": 2, "growth_key": "battleAwardA"},
    "B": {"affection": 2, "courage": 1, "growth_key": "battleAwardB"},
}

CHAT_FILES = {
    2: "data/chat/ch02_phone.json",
    9: "data/chat/ch09_jie.json",
    10: "data/chat/ch10_jie.json",
}

DIALOGUE_FILES = {
    0: "data/dialogues/prologue.json",
    **{i: f"data/dialogues/ch{i:02d}.json" for i in range(1, 22)},
}


def load(rel: str):
    return json.loads((ROOT / rel).read_text(encoding="utf-8"))


def clamp_stat(v: int) -> int:
    return max(STAT_MIN, min(STAT_MAX, v))


def ending_of(aff: int, cou: int, hidden: int, hidden_total: int, e: dict) -> str:
    if hidden >= hidden_total and aff < e["hiddenAffectionMax"]:
        return "hidden"
    if aff >= e["sunnyAffection"] and cou >= e["sunnyCourage"]:
        return "sunny"
    if aff >= e["southAffection"] and cou >= e["southCourage"]:
        return "south"
    return "hermit"


def chapter_award(growth_cfg: dict, chapter: int) -> int:
    return int(growth_cfg["chapterAwards"].get(str(chapter), growth_cfg["chapterAwardDefault"]))


def stage_of(growth: int, stages: list) -> dict:
    idx = 0
    for i, s in enumerate(stages):
        if growth >= s["min"]:
            idx = i
    return {"index": idx, **stages[idx]}


def load_choice_groups() -> dict[int, list]:
    groups: dict[int, list] = defaultdict(list)
    for chapter, rel in DIALOGUE_FILES.items():
        path = ROOT / rel
        if not path.exists():
            continue
        data = json.loads(path.read_text(encoding="utf-8"))
        for gid, g in (data.get("choices") or {}).items():
            opts = []
            for i, o in enumerate(g.get("options") or []):
                opts.append({
                    "index": i,
                    "text": o.get("text", ""),
                    "affection": int(o.get("affection") or 0),
                    "courage": int(o.get("courage") or 0),
                })
            if opts:
                groups[chapter].append({"id": gid, "options": opts})
    return groups


def load_chat_groups() -> dict[int, list]:
    groups: dict[int, list] = defaultdict(list)
    for chapter, rel in CHAT_FILES.items():
        data = load(rel)
        replies = data.get("quickReplies") or []
        opts = []
        for i, o in enumerate(replies):
            opts.append({
                "index": i,
                "text": o.get("text", ""),
                "affection": int(o.get("affection") or 0),
                "courage": int(o.get("courage") or 0),
            })
        if opts:
            groups[chapter].append({"id": f"chat_{chapter}", "options": opts, "optional": True})
    return groups


def cultivate_growth_budget() -> dict:
    data = load("data/cultivate/cultivate.json")
    episodes = load("data/cultivate/episodes.json")
    total = 0
    parts = []
    for task in data.get("bitterTasks") or []:
        if task.get("reward") in ("courage", "growth"):
            v = int(task.get("rewardValue") or 0)
            if task.get("reward") == "courage":
                v = max(1, v)
            total += v
            parts.append(("bitter", task.get("id"), v))
    for act in data.get("activities") or []:
        v = int(act.get("growth") or 0) + max(0, int(act.get("courage") or 0))
        if v:
            total += v
            parts.append(("activity", act.get("id"), v))
    for habit in data.get("habits") or []:
        v = int(habit.get("growth") or 0) + max(0, int(habit.get("courage") or 0))
        if v:
            total += v
            parts.append(("habit", habit.get("id"), v))
    for daily in data.get("dailyTasks") or []:
        if daily.get("action") == "growth":
            total += 2
            parts.append(("daily", daily.get("id"), 2))
    for ep in episodes.get("episodes") or []:
        for node in ep.get("nodes") or ep.get("beats") or []:
            for ch in node.get("choices") or []:
                v = int(ch.get("growth") or 0) + max(0, int(ch.get("courage") or 0))
                if v:
                    total += v
                    parts.append(("episode", ep.get("id"), v))
    return {"one_shot_sum": total, "parts": len(parts)}


def pick_option(options: list, style: str, rng: random.Random, aff: int = 50, cou: int = 50) -> dict:
    if style == "high_both":
        return max(options, key=lambda o: (o["affection"] + o["courage"], o["affection"], o["courage"]))
    if style == "high_affection":
        return max(options, key=lambda o: (o["affection"], o["courage"]))
    if style == "high_courage":
        return max(options, key=lambda o: (o["courage"], o["affection"]))
    if style == "hesitant":
        return min(options, key=lambda o: (o["affection"] + o["courage"], o["affection"], o["courage"]))
    if style == "avoidant":
        return min(options, key=lambda o: (o["affection"], -o["courage"], o["courage"]))
    if style == "restrained":
        # 克制：优先压低好感，勇气可以留一点，方便隐藏线落在好感带里
        return min(options, key=lambda o: (o["affection"], o["courage"]))
    if style == "balanced":
        return min(options, key=lambda o: (abs(o["affection"]) + abs(o["courage"]), abs(o["affection"] - o["courage"])))
    if style == "sunny_seek":
        return max(options, key=lambda o: (min(o["affection"], o["courage"]), o["affection"] + o["courage"]))
    if style == "south_seek":
        # 南风：两轴都留在中位带以上，但把勇气压在晴天线下（好感可以偏高）
        best = None
        for o in options:
            na = clamp_stat(aff + o["affection"])
            nc = clamp_stat(cou + o["courage"])
            key = (
                0 if na >= 50 else 1,
                0 if nc >= 50 else 1,
                0 if nc <= 64 else 1,
                nc,
                o["index"],
            )
            if best is None or key < best[0]:
                best = (key, o)
        return best[1]
    return rng.choice(options)


def apply_hard_events(chapter: int, style: str, state: dict) -> None:
    events = HARD_EVENTS.get(chapter) or []
    if not events:
        return
    if chapter == 4:
        ev = events[0] if style in ("high_both", "high_courage", "sunny_seek", "balanced") else events[1]
        state["courage"] = clamp_stat(state["courage"] + ev["courage"])
        state["log"].append(ev["id"])
        return
    if chapter == 8:
        if style in ("hesitant", "avoidant", "restrained"):
            ev = events[0]
            state["courage"] = clamp_stat(state["courage"] + ev["courage"])
            state["log"].append(ev["id"])
        return
    if chapter == 9:
        if style in ("high_both", "high_courage", "sunny_seek"):
            ev = events[0]
        elif style == "balanced":
            ev = events[1]
        else:
            ev = events[2]
        state["courage"] = clamp_stat(state["courage"] + ev["courage"])
        state["log"].append(ev["id"])
        return
    if chapter == 15:
        ev = events[0] if style not in ("hesitant", "avoidant") else events[1]
        state["courage"] = clamp_stat(state["courage"] + ev["courage"])
        state["log"].append(ev["id"])


def simulate_run(style: str, battle: str, hidden: bool, cultivate: bool, chat: bool,
                 numeric: dict, choices: dict, chats: dict, hidden_total: int,
                 rng: random.Random) -> dict:
    e = numeric["endings"]
    gcfg = numeric["growth"]
    state = {
        "affection": STAT_START,
        "courage": STAT_START,
        "growth": 0,
        "hidden": hidden_total if hidden else 0,
        "curve": [],
        "log": [],
        "picks": [],
    }
    for chapter in CHAPTER_ORDER:
        for group in choices.get(chapter, []):
            opt = pick_option(group["options"], style, rng, state["affection"], state["courage"])
            state["affection"] = clamp_stat(state["affection"] + opt["affection"])
            state["courage"] = clamp_stat(state["courage"] + opt["courage"])
            state["picks"].append(f"{chapter}:{group['id']}[{opt['index']}]")
        if chat:
            for group in chats.get(chapter, []):
                opt = pick_option(group["options"], style, rng, state["affection"], state["courage"])
                state["affection"] = clamp_stat(state["affection"] + opt["affection"])
                state["courage"] = clamp_stat(state["courage"] + opt["courage"])
                state["picks"].append(f"{chapter}:{group['id']}[{opt['index']}]")
        apply_hard_events(chapter, style, state)
        if chapter == 18:
            b = BATTLE_STATS[battle]
            state["affection"] = clamp_stat(state["affection"] + b["affection"])
            state["courage"] = clamp_stat(state["courage"] + b["courage"])
            state["growth"] += int(gcfg[b["growth_key"]])
            state["log"].append(f"cold_{battle}")
        state["growth"] += chapter_award(gcfg, chapter)
        if cultivate:
            # 养成不进结局轴，只推成长。按章摊一点，模拟“边走边养成”。
            state["growth"] += 3
        stage = stage_of(state["growth"], gcfg["stages"])
        state["curve"].append({
            "chapter": chapter,
            "affection": state["affection"],
            "courage": state["courage"],
            "growth": state["growth"],
            "stage": stage["title"],
        })
    ending = ending_of(state["affection"], state["courage"], state["hidden"], hidden_total, e)
    return {
        "style": style,
        "battle": battle,
        "hidden": hidden,
        "cultivate": cultivate,
        "chat": chat,
        "affection": state["affection"],
        "courage": state["courage"],
        "growth": state["growth"],
        "stage": stage_of(state["growth"], gcfg["stages"])["title"],
        "ending": ending,
        "curve": state["curve"],
        "picks": state["picks"],
    }


def envelope(choices: dict, chats: dict, include_chat: bool) -> dict:
    min_aff = max_aff = STAT_START
    min_cou = max_cou = STAT_START
    groups = 0
    for chapter in CHAPTER_ORDER:
        pools = list(choices.get(chapter, []))
        if include_chat:
            pools += list(chats.get(chapter, []))
        for group in pools:
            affs = [o["affection"] for o in group["options"]]
            cous = [o["courage"] for o in group["options"]]
            min_aff = clamp_stat(min_aff + min(affs))
            max_aff = clamp_stat(max_aff + max(affs))
            min_cou = clamp_stat(min_cou + min(cous))
            max_cou = clamp_stat(max_cou + max(cous))
            groups += 1
        # 硬事件取宽包络
        if chapter == 4:
            min_cou = clamp_stat(min_cou + 2)
            max_cou = clamp_stat(max_cou + 4)
        if chapter == 8:
            max_cou = clamp_stat(max_cou + 4)
        if chapter == 9:
            max_cou = clamp_stat(max_cou + 2)
        if chapter == 15:
            min_cou = clamp_stat(min_cou + 1)
            max_cou = clamp_stat(max_cou + 2)
        if chapter == 18:
            min_aff = clamp_stat(min_aff + 2)
            max_aff = clamp_stat(max_aff + 4)
            min_cou = clamp_stat(min_cou + 1)
            max_cou = clamp_stat(max_cou + 3)
    return {
        "groups": groups,
        "affection_min": min_aff,
        "affection_max": max_aff,
        "courage_min": min_cou,
        "courage_max": max_cou,
    }


def dead_zones(env: dict, e: dict) -> list[str]:
    problems = []
    if env["affection_max"] < e["sunnyAffection"] or env["courage_max"] < e["sunnyCourage"]:
        problems.append("sunny thresholds sit above the reachable envelope")
    if env["affection_max"] < e["southAffection"] or env["courage_max"] < e["southCourage"]:
        problems.append("south band sits above the reachable envelope")
    if env["affection_min"] >= e["southAffection"] and env["courage_min"] >= e["southCourage"]:
        problems.append("hermit unreachable: even the lowest path stays in the south band")
    if env["affection_min"] >= e["hiddenAffectionMax"]:
        problems.append("hidden unreachable: even the lowest affection stays at/above hiddenAffectionMax")
    # 晴天线与隐藏线上沿之间应留出南风/克制空间
    if e["hiddenAffectionMax"] <= e["southAffection"]:
        problems.append("hiddenAffectionMax collapsed onto the south floor")
    if e["sunnyAffection"] <= e["hiddenAffectionMax"]:
        problems.append("sunny affection threshold does not sit above the hidden cap")
    return problems


# ---------- 冷场保卫战（与 tools/cold_sim.py / ColdTable 同口径） ----------

def round_int(v: float) -> int:
    return int(math.floor(v + 0.5)) if v >= 0 else int(math.ceil(v - 0.5))


def enemy_table(numeric: dict) -> list[dict]:
    cold = load("data/cards/ch18_cold.json")
    ec = numeric["enemyCurve"]
    rows = []
    for wave_i, wave in enumerate(cold["waves"], start=1):
        for enemy in wave["enemies"]:
            kind = enemy.get("kind", "normal")
            mul = {
                "mini": ec["miniMul"],
                "heavy": ec["heavyMul"],
                "boss": ec["bossMul"],
                "rusher": ec["rusherMul"],
            }.get(kind, ec["normalMul"])
            hp = max(1, round_int((ec["hpBase"] + ec["hpPerWave"] * (wave_i - 1)) * mul))
            atk_f = ec["atkBase"] + ec["atkPerWave"] * (wave_i - 1)
            if kind == "mini":
                atk_f *= ec["miniAtkMul"]
            elif kind == "rusher":
                atk_f *= ec["rusherAtkMul"]
            atk = max(1, round_int(atk_f))
            guard = int(math.floor(ec["guardPerWave"] * (wave_i - 1))) + (
                ec["bossGuardAdd"] if kind == "boss" else 0
            )
            rows.append({
                "wave": wave_i,
                "name": enemy.get("name", ""),
                "kind": kind,
                "hp": hp,
                "atk": atk,
                "guard": guard,
            })
    return rows


def cold_battle_report(runs: int, seed: int) -> dict:
    sys.path.insert(0, str(ROOT / "tools"))
    import cold_sim  # noqa: WPS433  — 复用已对齐实装的战斗模拟
    summary = cold_sim.simulate(runs, seed)
    grades = {k: summary[k] for k in ("S", "A", "B", "S_pct", "A_pct", "B_pct")}
    reachable = {
        "S": summary["S"] > 0,
        "A": summary["A"] > 0,
        "B": summary["B"] > 0,
    }
    punishing = summary["by_style"]["optimized"]["S_pct"] < 8.0 and summary["by_style"]["optimized"]["A_pct"] < 20.0
    trivial = summary["by_style"]["beginner"]["S_pct"] > 85.0
    return {
        "summary": summary,
        "grades_seen": grades,
        "reachable": reachable,
        "punishing": punishing,
        "trivial": trivial,
        "ok": all(reachable.values()) and not punishing and not trivial,
    }


def growth_report(numeric: dict, cultivate_budget: dict) -> dict:
    gcfg = numeric["growth"]
    story = 0
    curve = []
    for ch in CHAPTER_ORDER:
        story += chapter_award(gcfg, ch)
        curve.append({"chapter": ch, "growth": story, "stage": stage_of(story, gcfg["stages"])["title"]})
    last = gcfg["stages"][-1]["min"]
    with_b = story + gcfg["battleAwardB"]
    with_s = story + gcfg["battleAwardS"]
    cultivate_heavy = with_s + min(80, cultivate_budget["one_shot_sum"])
    return {
        "chapter_total": story,
        "story_only_no_battle": story,
        "with_B": with_b,
        "with_S": with_s,
        "cultivate_heavy_cap": cultivate_heavy,
        "last_stage": last,
        "story_reaches_last": story >= last,
        "with_B_reaches_last": with_b >= last,
        "curve": curve,
        "ok": with_b >= last,
    }


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--runs", type=int, default=240)
    ap.add_argument("--seed", type=int, default=20270102)
    ap.add_argument("--out", default="")
    args = ap.parse_args()

    numeric = load("data/numeric/numeric.json")
    hidden_items = load("data/hidden_items.json")["items"]
    hidden_total = len(hidden_items)
    choices = load_choice_groups()
    chats = load_chat_groups()
    e = numeric["endings"]
    rng = random.Random(args.seed)

    env = envelope(choices, chats, include_chat=True)
    env_no_chat = envelope(choices, chats, include_chat=False)
    zones = dead_zones(env, e)

    archetypes = [
        ("high_both", "S", False, False, True),
        ("high_affection", "S", False, False, True),
        ("high_courage", "A", False, False, True),
        ("sunny_seek", "S", False, True, True),
        ("south_seek", "B", False, False, False),
        ("south_seek", "A", False, False, True),
        ("balanced", "A", False, False, True),
        ("balanced", "B", False, False, False),
        ("hesitant", "B", False, False, True),
        ("avoidant", "B", False, False, True),
        ("restrained", "B", True, False, False),
        ("restrained", "S", True, False, False),
        ("restrained", "B", True, True, True),
        ("high_both", "S", True, True, True),
        ("avoidant", "B", True, False, False),
        ("balanced", "A", False, True, True),
        ("hesitant", "B", False, True, False),
    ]

    runs = []
    ending_hits = Counter()
    for style, battle, hidden, cultivate, chat in archetypes:
        result = simulate_run(style, battle, hidden, cultivate, chat, numeric, choices, chats, hidden_total, rng)
        runs.append({k: result[k] for k in (
            "style", "battle", "hidden", "cultivate", "chat",
            "affection", "courage", "growth", "stage", "ending",
        )})
        ending_hits[result["ending"]] += 1

    # 随机抽样：确认四结局都能在合法选择组合里出现，且没有“怎么选都掉进同一结局”的死区
    random_endings = Counter()
    random_stats = []
    styles = ["high_both", "high_affection", "high_courage", "south_seek", "balanced", "hesitant", "avoidant", "restrained", "random"]
    for i in range(args.runs):
        style = styles[i % len(styles)]
        battle = rng.choice(("S", "A", "B"))
        hidden = rng.random() < 0.28 or style == "restrained"
        cultivate = rng.random() < 0.5
        chat = rng.random() < 0.7
        result = simulate_run(style, battle, hidden, cultivate, chat, numeric, choices, chats, hidden_total, rng)
        random_endings[result["ending"]] += 1
        random_stats.append((result["affection"], result["courage"], result["ending"]))

    # 定向搜索：每个结局至少构造一条干净路径
    seekers = {
        "sunny": simulate_run("sunny_seek", "S", False, False, True, numeric, choices, chats, hidden_total, rng),
        "south": simulate_run("south_seek", "B", False, False, False, numeric, choices, chats, hidden_total, rng),
        "hermit": simulate_run("avoidant", "B", False, False, True, numeric, choices, chats, hidden_total, rng),
        "hidden": simulate_run("restrained", "B", True, False, False, numeric, choices, chats, hidden_total, rng),
    }
    # 若 balanced 没落到南风，再试一条“中位但不冲晴天”的勇气线
    if seekers["south"]["ending"] != "south":
        alt = simulate_run("high_courage", "B", False, False, False, numeric, choices, chats, hidden_total, rng)
        if alt["ending"] == "south":
            seekers["south"] = alt
        else:
            alt2 = simulate_run("balanced", "B", False, False, True, numeric, choices, chats, hidden_total, rng)
            if alt2["ending"] == "south":
                seekers["south"] = alt2
    if seekers["hermit"]["ending"] != "hermit":
        alt = simulate_run("avoidant", "B", False, False, True, numeric, choices, chats, hidden_total, rng)
        if alt["ending"] == "hermit":
            seekers["hermit"] = alt
    if seekers["hidden"]["ending"] != "hidden":
        alt = simulate_run("restrained", "S", True, False, False, numeric, choices, chats, hidden_total, rng)
        if alt["ending"] == "hidden":
            seekers["hidden"] = alt

    constructed = {
        name: {
            "ok": seekers[name]["ending"] == name,
            "affection": seekers[name]["affection"],
            "courage": seekers[name]["courage"],
            "growth": seekers[name]["growth"],
            "stage": seekers[name]["stage"],
            "ending": seekers[name]["ending"],
            "style": seekers[name]["style"],
            "battle": seekers[name]["battle"],
            "hidden": seekers[name]["hidden"],
        }
        for name in ("sunny", "south", "hermit", "hidden")
    }

    growth = growth_report(numeric, cultivate_growth_budget())
    battle = cold_battle_report(max(90, args.runs), args.seed)
    enemies = enemy_table(numeric)

    # 敌人曲线：Boss 应明显高于杂兵，但不该一波打不穿（对照基础牌攻击）
    boss = next(r for r in enemies if r["kind"] == "boss")
    wave1 = [r for r in enemies if r["wave"] == 1]
    enemy_notes = []
    if boss["hp"] < 12:
        enemy_notes.append("boss hp looks trivial")
    if boss["hp"] > 36:
        enemy_notes.append("boss hp looks overly punishing")
    if any(r["hp"] <= 0 or r["atk"] <= 0 for r in enemies):
        enemy_notes.append("non-positive enemy stat")

    all_four_constructed = all(v["ok"] for v in constructed.values())
    all_four_sampled = all(random_endings[k] > 0 for k in ("sunny", "south", "hermit", "hidden"))
    ok = (
        all_four_constructed
        and all_four_sampled
        and not zones
        and growth["ok"]
        and battle["ok"]
        and not enemy_notes
        and hidden_total == 4
    )

    report = {
        "ok": ok,
        "seed": args.seed,
        "chapter_order": CHAPTER_ORDER,
        "thresholds": e,
        "hidden_total": hidden_total,
        "envelope_with_chat": env,
        "envelope_story_only": env_no_chat,
        "dead_zones": zones,
        "constructed_endings": constructed,
        "archetype_runs": runs,
        "archetype_ending_counts": dict(ending_hits),
        "random_runs": args.runs,
        "random_ending_counts": dict(random_endings),
        "growth": {k: growth[k] for k in growth if k != "curve"},
        "growth_curve": growth["curve"],
        "cold_table": {
            "ok": battle["ok"],
            "reachable": battle["reachable"],
            "punishing": battle["punishing"],
            "trivial": battle["trivial"],
            "grades": battle["grades_seen"],
            "by_style": battle["summary"]["by_style"],
            "thresholds": battle["summary"]["thresholds"],
        },
        "enemy_curve": enemies,
        "enemy_notes": enemy_notes,
        "formula": numeric["formula"],
    }

    text = json.dumps(report, ensure_ascii=False, indent=2)
    print("=== sim_balance ===")
    print(f"ok={ok}  endings constructed={all_four_constructed} sampled={all_four_sampled}")
    print("constructed:")
    for name, row in constructed.items():
        print(f"  {name:7} aff={row['affection']:3} cou={row['courage']:3} growth={row['growth']:3} "
              f"stage={row['stage']} via {row['style']}/{row['battle']} hidden={row['hidden']} -> {row['ending']}")
    print("random ending counts:", dict(random_endings))
    print("growth story", growth["chapter_total"], "with_B", growth["with_B"], "last", growth["last_stage"])
    print("cold S/A/B", battle["grades_seen"], "ok", battle["ok"])
    if zones:
        print("DEAD ZONES:", zones)
    if enemy_notes:
        print("ENEMY NOTES:", enemy_notes)

    out = Path(args.out) if args.out else Path("/opt/cursor/artifacts/sim_balance.json")
    try:
        out.parent.mkdir(parents=True, exist_ok=True)
        out.write_text(text + "\n", encoding="utf-8")
        print(f"wrote {out}")
    except OSError:
        fallback = ROOT / "tools" / "_sim_balance_last.json"
        fallback.write_text(text + "\n", encoding="utf-8")
        print(f"wrote {fallback}")
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
