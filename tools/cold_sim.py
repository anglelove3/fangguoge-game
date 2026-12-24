#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""冷场保卫战离线模拟：按 live JSON 复现五波战斗，统计 S/A/B。

用法:
  python3 tools/cold_sim.py
  python3 tools/cold_sim.py --runs 450 --seed 7 --label before
"""
from __future__ import annotations

import argparse
import json
import math
import random
from collections import Counter
from copy import deepcopy
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def load_json(rel: str):
    with open(ROOT / rel, encoding="utf-8") as fh:
        return json.load(fh)


def round_int(v: float) -> int:
    return int(math.floor(v + 0.5)) if v >= 0 else int(math.ceil(v - 0.5))


class Card:
    def __init__(self, d):
        self.id = d["id"]
        self.name = d.get("name", d["id"])
        self.row = d.get("row", "any")
        self.atk = int(d.get("atk", 0))
        self.hp = int(d.get("hp", 1))
        self.cost = int(d.get("cost", 1))
        self.gen = int(d.get("gen", 0))
        self.on_place = d.get("onPlace", "") or ""
        self.on_death = d.get("onDeath", "") or ""


class Inst:
    def __init__(self, card: Card):
        self.card = card
        self.hp = card.hp
        self.level = 1

    @property
    def max_hp(self):
        return self.card.hp + (self.level - 1) * 2

    @property
    def atk_now(self):
        return self.card.atk + (self.level - 1) // 2


def enemy_stats(ec, wave, kind, easy=False):
    mul = {
        "mini": ec["miniMul"],
        "heavy": ec["heavyMul"],
        "boss": ec["bossMul"],
        "rusher": ec["rusherMul"],
    }.get(kind, ec["normalMul"])
    hp = max(1, round_int((ec["hpBase"] + ec["hpPerWave"] * (wave - 1)) * mul))
    atk_f = ec["atkBase"] + ec["atkPerWave"] * (wave - 1)
    if kind == "mini":
        atk_f *= ec["miniAtkMul"]
    elif kind == "rusher":
        atk_f *= ec["rusherAtkMul"]
    atk = max(1, round_int(atk_f))
    if easy:
        hp = max(1, round_int(hp * 0.75))
        atk = max(1, round_int(atk * 0.8))
    guard = int(math.floor(ec["guardPerWave"] * (wave - 1))) + (
        ec["bossGuardAdd"] if kind == "boss" else 0
    )
    return hp, atk, guard


class Battle:
    def __init__(self, cards, cold, numeric, rng: random.Random, style: str, growth: int, shop: bool):
        self.rng = rng
        self.style = style
        self.growth = growth
        self.formula = numeric["formula"]
        self.ec = numeric["enemyCurve"]
        self.score_cfg = numeric["score"]
        self.econ = numeric["economy"]
        self.cold = cold
        self.cards = {c.id: c for c in cards}
        self.waves = cold["waves"]
        self.combos = cold.get("combos") or []
        self.actions = cold.get("actions") or []
        self.max_atmo = int(cold.get("atmosphere", 24))
        self.atmosphere = self.max_atmo
        self.warmth = int(cold.get("startWarmth", 4))
        stages = numeric["growth"]["stages"]
        stage = 0
        for i, s in enumerate(stages):
            if growth >= s["min"]:
                stage = i
        if stage >= 4:
            self.warmth += 2
        elif stage >= 2:
            self.warmth += 1
        self.crit_bonus = self.formula["critStageBonus"] if stage >= 3 else 0.0
        self.extra_draw = stage >= 2
        pool_ids = list(self.cards)
        if not shop:
            pool_ids = [i for i in pool_ids if not i.startswith("shop_")]
        if style == "beginner":
            base = {"kazoo", "earphone", "hot_cup", "ticket", "beads", "window", "moon", "glass", "soup"}
            pool_ids = [i for i in pool_ids if i in base]
        self.deck = [self.cards[i] for i in pool_ids]
        rng.shuffle(self.deck)
        self.hand: list[Card] = []
        self.front = [None, None, None]
        self.back = [None, None, None]
        self.wave = 1
        self.damage = 0
        self.kills = 0
        self.waves_cleared = 0
        self.boss_down = False
        self.warmth_spent = 0
        self.next_atk = False
        self.next_shield = False
        self.next_hp_cut = 0
        self.atk_wave = False
        self.shield_wave = False
        self.combo_atk = False
        self.combo_crit = False
        self._open_hand()

    def _open_hand(self):
        for cid in ("kazoo", "hot_cup", "window"):
            for i, c in enumerate(self.deck):
                if c.id == cid:
                    self.hand.append(self.deck.pop(i))
                    break
        self.draw(1)
        if self.extra_draw:
            self.draw(1)

    def draw(self, n):
        for _ in range(n):
            if not self.deck:
                return
            self.hand.append(self.deck.pop(0))

    def board_ids(self):
        ids = set()
        for inst in self.front + self.back:
            if inst:
                ids.add(inst.card.id)
        return ids

    def board_gen(self):
        return sum(inst.card.gen for inst in self.back if inst)

    def deploy(self, enemies):
        warmth_budget = self.warmth
        # keep a little warmth for later waves unless optimized dumping
        reserve = 0 if self.style == "beginner" else 1
        playable = True
        guard = 0
        while playable and guard < 12:
            guard += 1
            playable = False
            best = None
            for card in list(self.hand):
                cost = max(1, card.cost)
                if cost > self.warmth - (0 if self.style == "optimized" else 0):
                    continue
                if self.warmth - cost < reserve and self.wave < 5 and self.style != "beginner":
                    # still allow if board is empty
                    occupied = sum(1 for x in self.front + self.back if x)
                    if occupied >= 2:
                        continue
                slots = []
                if card.row in ("front", "any"):
                    slots += [("front", i) for i in range(3) if self.front[i] is None]
                if card.row in ("back", "any"):
                    slots += [("back", i) for i in range(3) if self.back[i] is None]
                if not slots:
                    continue
                for row, lane in slots:
                    score = self._slot_score(card, row, lane, enemies)
                    if best is None or score > best[0]:
                        best = (score, card, row, lane, cost)
            if best is None:
                break
            _, card, row, lane, cost = best
            if self.style == "beginner" and self.rng.random() < 0.28:
                # beginner sometimes dumps randomly
                options = []
                for c in self.hand:
                    cst = max(1, c.cost)
                    if cst > self.warmth:
                        continue
                    sl = []
                    if c.row in ("front", "any"):
                        sl += [("front", i) for i in range(3) if self.front[i] is None]
                    if c.row in ("back", "any"):
                        sl += [("back", i) for i in range(3) if self.back[i] is None]
                    for r, ln in sl:
                        options.append((c, r, ln, cst))
                if options:
                    card, row, lane, cost = self.rng.choice(options)
            self.hand.remove(card)
            inst = Inst(card)
            if row == "front":
                self.front[lane] = inst
            else:
                self.back[lane] = inst
            self.warmth -= cost
            self.warmth_spent += cost
            if card.on_place == "heal2":
                self.atmosphere = min(self.max_atmo, self.atmosphere + 2)
            elif card.on_place == "buffAtkAll":
                self.next_atk = True
            elif card.on_place == "draw":
                self.draw(1)
            playable = True

    def _slot_score(self, card: Card, row: str, lane: int, enemies):
        enemy = enemies[lane]
        score = 0.0
        if self.style == "beginner":
            score += self.rng.random()
            if row == "front":
                score += 0.4
            return score
        # average / optimized
        if enemy:
            if row == "front":
                score += 3.0 + card.atk * 1.4 + card.hp * 0.15
            else:
                score += 1.2 + card.gen * 1.6 + card.atk * 0.8
            if enemy["kind"] == "rusher" and row == "back":
                score -= 1.5
            if enemy["kind"] == "boss" and row == "front":
                score += 2.0
        else:
            if row == "back":
                score += 2.0 + card.gen * 1.8
            else:
                score += 0.4 + card.hp * 0.05
        if self.style == "optimized":
            ids = self.board_ids() | {card.id}
            for combo in self.combos:
                pair = {combo["a"], combo["b"]}
                if card.id in pair and len(pair & ids) == 2:
                    score += 4.5
                elif card.id in pair and len(pair & ids) == 1:
                    score += 1.2
            if card.on_place == "draw":
                score += 1.1
            if card.cost >= 3 and self.wave <= 2:
                score -= 0.6
        else:
            score += card.atk * 0.3 + card.gen * 0.4
        return score

    def spawn(self):
        enemies = [None, None, None]
        wave_def = self.waves[self.wave - 1]
        for e in wave_def["enemies"]:
            hp, atk, guard = enemy_stats(self.ec, self.wave, e.get("kind", "normal"))
            enemies[e["lane"]] = {
                "name": e.get("name", ""),
                "kind": e.get("kind", "normal"),
                "hp": hp,
                "atk": atk,
                "guard": guard,
            }
        if self.next_hp_cut:
            for en in enemies:
                if en:
                    en["hp"] = max(1, en["hp"] - self.next_hp_cut)
            self.next_hp_cut = 0
        return enemies

    def check_combos(self):
        ids = self.board_ids()
        self.combo_atk = self.combo_crit = False
        for combo in self.combos:
            if combo["a"] in ids and combo["b"] in ids:
                eff = combo.get("effect")
                if eff == "atkWave":
                    self.combo_atk = True
                elif eff == "critWave":
                    self.combo_crit = True
                elif eff == "healCards2":
                    for inst in self.front + self.back:
                        if inst:
                            inst.hp = min(inst.max_hp, inst.hp + 2)
                elif eff == "atmo3":
                    self.atmosphere = min(self.max_atmo, self.atmosphere + 3)
                elif eff == "warmth3":
                    self.warmth += 3
                elif eff == "draw1":
                    self.draw(1)

    def fight(self, enemies):
        f = self.formula
        max_ticks = int(self.cold.get("maxTicksPerWave", 6))
        warmth_pool = 0
        combo_streak = 0
        interrupt_used = False
        next_hit_cut = 0
        back_shield = False
        self.atk_wave = self.next_atk
        self.next_atk = False
        self.shield_wave = self.next_shield
        self.next_shield = False
        self.check_combos()
        per = max(1, int(self.econ.get("warmthPerAtmosphere", 4)))
        for _tick in range(max_ticks):
            gen = self.board_gen()
            if gen:
                warmth_pool += gen
                heal = warmth_pool // per
                if heal:
                    warmth_pool -= heal * per
                    self.atmosphere = min(self.max_atmo, self.atmosphere + heal)
            atmo_factor = (
                f["atmosphereHighFactor"]
                if self.atmosphere >= f["atmosphereHigh"]
                else f["atmosphereMidFactor"]
                if self.atmosphere >= f["atmosphereMid"]
                else f["atmosphereLowFactor"]
            )
            combo_factor = min(f["comboCap"], 1.0 + combo_streak * f["comboStep"])
            tick_hit = False
            for lane in range(3):
                enemy = enemies[lane]
                if not enemy:
                    continue
                for inst in (self.front[lane], self.back[lane]):
                    if not inst or enemy["hp"] <= 0:
                        continue
                    base = max(
                        f["minDamage"],
                        inst.atk_now + (1 if self.atk_wave or self.combo_atk else 0) - enemy["guard"],
                    )
                    crit_p = f["critChance"] + self.crit_bonus + (0.25 if self.combo_crit else 0)
                    crit = self.rng.random() < crit_p
                    dmg = max(
                        f["minDamage"],
                        round_int(base * atmo_factor * combo_factor * (f["critFactor"] if crit else 1.0)),
                    )
                    real = min(dmg, enemy["hp"])
                    enemy["hp"] -= real
                    self.damage += real
                    tick_hit = True
                    if enemy["hp"] <= 0:
                        self.kills += 1
                        if enemy["name"] == "冷场王" or enemy["kind"] == "boss":
                            self.boss_down = True
                        enemies[lane] = None
                        break
            combo_streak = combo_streak + 1 if tick_hit else 0
            if not interrupt_used and any(enemies):
                interrupt_used = True
                if self.style == "optimized":
                    next_hit_cut = 2
                elif self.style == "average" and self.rng.random() < 0.55:
                    self.atmosphere = min(self.max_atmo, self.atmosphere + 2)
                # beginner skips interrupt
            for lane in range(3):
                enemy = enemies[lane]
                if not enemy or enemy["hp"] <= 0:
                    continue
                target = None
                target_back = False
                if enemy["kind"] == "rusher" and self.back[lane] is not None:
                    target = self.back[lane]
                    target_back = True
                elif self.front[lane] is not None:
                    target = self.front[lane]
                elif self.back[lane] is not None:
                    target = self.back[lane]
                    target_back = True
                if target:
                    dmg = enemy["atk"]
                    if next_hit_cut:
                        dmg = max(0, dmg - next_hit_cut)
                        next_hit_cut = 0
                    if target_back and back_shield:
                        dmg = (dmg + 1) // 2
                    target.hp -= dmg
                    if target.hp <= 0:
                        if target.card.on_death == "giftOpen":
                            self.warmth += 2
                            self.draw(1)
                        if target_back:
                            self.back[lane] = None
                        else:
                            self.front[lane] = None
                else:
                    dmg = enemy["atk"]
                    if next_hit_cut:
                        dmg = max(0, dmg - next_hit_cut)
                        next_hit_cut = 0
                    if self.shield_wave:
                        dmg = (dmg + 1) // 2
                    self.atmosphere = max(0, self.atmosphere - dmg)
            back_shield = False
            if not any(enemies):
                break
        cleared = not any(enemies)
        if cleared:
            self.waves_cleared += 1
        else:
            left = 0
            for en in enemies:
                if en:
                    atk = en["atk"]
                    if self.shield_wave:
                        atk = (atk + 1) // 2
                    left += atk
                    enemies[enemies.index(en)] = None
            self.atmosphere = max(0, self.atmosphere - left)
        self.atk_wave = self.shield_wave = False
        for inst in self.front + self.back:
            if inst:
                inst.level += 1
                inst.hp = min(inst.max_hp, inst.hp + 2)

    def pick_action(self):
        pool = list(self.actions)
        self.rng.shuffle(pool)
        choices = pool[:3]
        if not choices:
            return
        if self.style == "beginner":
            action = self.rng.choice(choices)
        elif self.style == "average":
            action = max(choices, key=lambda a: {"heal4": 3, "energy3": 2, "healCards2": 2, "atkBuff": 2, "shield": 1, "weaken": 2}.get(a.get("effect"), 0) + self.rng.random())
        else:
            def opt_score(a):
                eff = a.get("effect")
                if self.atmosphere < 12 and eff == "heal4":
                    return 6
                if eff == "weaken":
                    return 5
                if eff == "atkBuff":
                    return 4
                if eff == "energy3":
                    return 3
                if eff == "healCards2":
                    return 3
                return 1
            action = max(choices, key=opt_score)
        eff = action.get("effect")
        if eff == "heal4":
            self.atmosphere = min(self.max_atmo, self.atmosphere + 4)
        elif eff == "atkBuff":
            self.next_atk = True
        elif eff == "energy3":
            self.warmth += 3
        elif eff == "shield":
            self.next_shield = True
        elif eff == "healCards2":
            for inst in self.front + self.back:
                if inst:
                    inst.hp = min(inst.max_hp, inst.hp + 2)
        elif eff == "weaken":
            self.next_hp_cut = 3

    def run(self):
        for wave in range(1, len(self.waves) + 1):
            self.wave = wave
            enemies = self.spawn()
            self.deploy(enemies)
            self.fight(enemies)
            if wave < len(self.waves):
                self.draw(1)
                self.pick_action()
                self.warmth += int(self.cold.get("waveWarmth", 3)) + self.board_gen()
        sc = self.score_cfg
        total = (
            self.damage * sc["damageWeight"]
            + self.kills * sc["killWeight"]
            + self.waves_cleared * sc["waveClearWeight"]
            + self.atmosphere * sc["atmosphereWeight"]
            + (sc["bossWeight"] if self.boss_down else 0)
        )
        if (
            total >= sc["gradeSScore"]
            and self.atmosphere >= sc["gradeSAtmosphere"]
            and ((not sc["gradeSRequiresBoss"]) or self.boss_down)
        ):
            grade = "S"
        elif total >= sc["gradeAScore"]:
            grade = "A"
        else:
            grade = "B"
        return grade, total, self.atmosphere, self.boss_down


def load_cards():
    cold = load_json("data/cards/ch18_cold.json")
    shop = load_json("data/cards/shop_cold.json")
    cards = [Card(c) for c in cold["cards"]]
    for c in shop.get("cards") or []:
        cards.append(Card(c))
    return cards, cold


def simulate(runs: int, seed: int):
    cards, cold = load_cards()
    numeric = load_json("data/numeric/numeric.json")
    styles = [
        ("beginner", 40, False),
        ("average", 90, False),
        ("optimized", 140, True),
    ]
    per = runs // 3
    extra = runs - per * 3
    report = {}
    all_grades = Counter()
    rng_master = random.Random(seed)
    for i, (style, growth, shop) in enumerate(styles):
        n = per + (1 if i < extra else 0)
        grades = Counter()
        scores = []
        for _ in range(n):
            rng = random.Random(rng_master.randrange(1 << 30))
            battle = Battle(cards, cold, numeric, rng, style, growth, shop)
            grade, total, atmo, boss = battle.run()
            grades[grade] += 1
            all_grades[grade] += 1
            scores.append(total)
        report[style] = {
            "n": n,
            "S": grades["S"],
            "A": grades["A"],
            "B": grades["B"],
            "S_pct": round(100.0 * grades["S"] / n, 1),
            "A_pct": round(100.0 * grades["A"] / n, 1),
            "B_pct": round(100.0 * grades["B"] / n, 1),
            "avg_score": round(sum(scores) / n, 1),
        }
    total_n = sum(v["n"] for v in report.values())
    summary = {
        "runs": total_n,
        "S": all_grades["S"],
        "A": all_grades["A"],
        "B": all_grades["B"],
        "S_pct": round(100.0 * all_grades["S"] / total_n, 1),
        "A_pct": round(100.0 * all_grades["A"] / total_n, 1),
        "B_pct": round(100.0 * all_grades["B"] / total_n, 1),
        "by_style": report,
        "thresholds": {
            "S": numeric["score"]["gradeSScore"],
            "A": numeric["score"]["gradeAScore"],
            "S_atmo": numeric["score"]["gradeSAtmosphere"],
        },
    }
    return summary


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--runs", type=int, default=450)
    ap.add_argument("--seed", type=int, default=20261224)
    ap.add_argument("--label", default="run")
    ap.add_argument("--out", default="")
    args = ap.parse_args()
    summary = simulate(args.runs, args.seed)
    text = json.dumps(summary, ensure_ascii=False, indent=2)
    print(f"=== Cold table simulation ({args.label}) ===")
    print(text)
    out = args.out or f"/tmp/cold_sim_{args.label}.json"
    Path(out).parent.mkdir(parents=True, exist_ok=True)
    Path(out).write_text(text + "\n", encoding="utf-8")
    print(f"wrote {out}")


if __name__ == "__main__":
    main()
