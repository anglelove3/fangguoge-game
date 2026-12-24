#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""存档兼容：v6 / Module 1 老档缺 chapterProgress 仍可解析；新档能 round-trip。"""
from __future__ import annotations

import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def parse_save(payload: dict) -> dict:
    # 模拟 System.Text.Json 缺字段默认值
    return {
        "version": payload.get("version", 0),
        "affection": payload.get("affection", 50),
        "courage": payload.get("courage", 50),
        "currentChapter": payload.get("currentChapter", 0),
        "economy": payload.get("economy"),
        "chapterProgress": payload.get("chapterProgress"),
        "minigames": payload.get("minigames"),
        "albumUnlocked": payload.get("albumUnlocked"),
    }


def resume_from(save: dict) -> str:
    progress = save.get("chapterProgress")
    if not progress:
        return "chapter_start"
    if progress.get("chapter") != save.get("currentChapter"):
        return "chapter_start"
    if progress.get("sequenceId") or progress.get("phase") or progress.get("lineIndex"):
        return "mid_chapter"
    return "chapter_start"


def main():
    v6 = {
        "version": 6,
        "affection": 58,
        "courage": 61,
        "currentChapter": 10,
        "hiddenItemsFound": 2,
    }
    module1 = dict(v6)
    module1["economy"] = {
        "livingAllowance": 80,
        "ownedShop": ["shop_thermos"],
        "walletInited": True,
        "jobDay": "s1027",
    }
    module2 = dict(module1)
    module2["chapterProgress"] = {
        "chapter": 10,
        "phase": 3,
        "sequenceId": "wedding_arrive",
        "lineIndex": 4,
        "choiceGroupId": "",
        "flags": {"candyTaken": 1, "signSeen": 1},
    }

    results = {
        "v6": resume_from(parse_save(v6)),
        "module1": resume_from(parse_save(module1)),
        "module2": resume_from(parse_save(module2)),
        "v6_keeps_affection": parse_save(v6)["affection"] == 58,
        "module1_keeps_wallet": parse_save(module1)["economy"]["livingAllowance"] == 80,
        "module2_line": parse_save(module2)["chapterProgress"]["lineIndex"] == 4,
        "v6_minigames_missing_ok": parse_save(v6)["minigames"] is None,
        "module1_minigames_missing_ok": parse_save(module1)["minigames"] is None,
        "module2_minigames_missing_ok": parse_save(module2)["minigames"] is None,
        "v6_album_missing_ok": parse_save(v6)["albumUnlocked"] is None,
        "module1_album_missing_ok": parse_save(module1)["albumUnlocked"] is None,
        "module2_album_missing_ok": parse_save(module2)["albumUnlocked"] is None,
    }
    module3 = dict(module2)
    module3["minigames"] = {"barBest": 0, "letters": []}
    results["module3_minigames_ok"] = parse_save(module3)["minigames"]["barBest"] == 0
    results["module3_album_missing_ok"] = parse_save(module3)["albumUnlocked"] is None
    module4 = dict(module3)
    module4["albumUnlocked"] = ["ch01_restaurant", "ch02_cat"]
    results["module4_album_roundtrip"] = parse_save(module4)["albumUnlocked"] == ["ch01_restaurant", "ch02_cat"]
    results["ok"] = (
        results["v6"] == "chapter_start"
        and results["module1"] == "chapter_start"
        and results["module2"] == "mid_chapter"
        and results["v6_keeps_affection"]
        and results["module1_keeps_wallet"]
        and results["module2_line"]
        and results["v6_minigames_missing_ok"]
        and results["module1_minigames_missing_ok"]
        and results["module2_minigames_missing_ok"]
        and results["v6_album_missing_ok"]
        and results["module1_album_missing_ok"]
        and results["module2_album_missing_ok"]
        and results["module3_minigames_ok"]
        and results["module3_album_missing_ok"]
        and results["module4_album_roundtrip"]
    )
    print(json.dumps(results, ensure_ascii=False, indent=2))
    out = Path("/opt/cursor/artifacts/save_compat_check.json")
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(results, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    raise SystemExit(0 if results["ok"] else 1)


if __name__ == "__main__":
    main()
