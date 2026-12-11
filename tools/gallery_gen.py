#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""生成 data/text/gallery.json：章号 -> {bg: 背景图, caption: 一句文案}。
bg 取自各章 .tscn 里 Background 节点的贴图。用法：python tools/gallery_gen.py"""
import json, os, re

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
os.chdir(ROOT)

ORDER = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 18, 14, 15, 16, 19, 20, 21, 17]

CAPTIONS = {
    0: "深夜的实验室，《开始懂了》循环到副歌。",
    1: "川渝人家的菜单摊在桌子中间，油亮亮的。",
    2: "一千公里以外，有个人在等一句晚安。",
    3: "天平两端，一边是过去，一边是现在。",
    4: "星月底下，她转身走进灯柱的光里。",
    5: "那句晚安，打在输入框里，又删了。",
    6: "凌晨三点，手一滑，心先动了。",
    7: "雨停的时候，湖边的路灯拖出很长的光。",
    8: "夜摊的灯一盏盏亮着，先放过自己吧。",
    9: "三点水落进杯子里，涟漪还没散。",
    10: "婚宴散场，他说，还想再见。",
    11: "置顶的那一栏，从此只住一个人。",
    12: "389 公里，一条国道直着往南。",
    13: "十里长亭，她说，下次。",
    14: "她把 389 公里反过来走完，站在校门口。",
    15: "网咖通宵，那束光落在两个人脸上。",
    16: "台风过境之后，天会晴的。",
    17: "谁也没放下自己的事。人还是在这一张桌上。",
    18: "玻璃房子里，只有两个人，和一桌冷场要守。",
    19: "四个小时的车程，往南昌去。",
    20: "赣江的夜，风把白天的委屈吹散了。",
    21: "日子过好了，哪儿都是海边。",
}

# 个别章的开场图不够代表性，手动指定封面（键 = 章号）
OVERRIDES = {
    1: "res://assets/art/backgrounds/ch01_restaurant_v6.jpg",
    9: "res://assets/art/backgrounds/ch09_wanjiang_v4.jpg",
    10: "res://assets/art/backgrounds/ch10_wedding_v4.jpg",
    11: "res://assets/art/backgrounds/ch11_river_v3.jpg",
    12: "res://assets/art/backgrounds/ch12_road_v2.jpg",
    19: "res://assets/art/backgrounds/ch19_station_v4.jpg",
    20: "res://assets/art/backgrounds/ch20_wheel_night_v4.jpg",
    21: "res://assets/art/backgrounds/ch21_beach_day_v4.jpg",
}

def scene_path(ch):
    return "scenes/chapters/prologue/prologue.tscn" if ch == 0 else f"scenes/chapters/ch{ch:02d}/ch{ch:02d}.tscn"

entries = []
for ch in ORDER:
    p = scene_path(ch)
    text = open(p, encoding="utf-8").read()
    ext = dict(re.findall(r'\[ext_resource[^]]*path="([^"]+)"[^]]*id="([^"]+)"\]', text))
    ext = {v: k for k, v in ext.items()}
    m = re.search(r'\[node name="Background"[^\]]*\][^\[]*?texture = ExtResource\("([^"]+)"\)', text, re.S)
    bg = ext.get(m.group(1), "") if m else ""
    if not bg:
        # 兜底：第一个 backgrounds 贴图
        cands = [v for v in ext.values() if "/backgrounds/" in v]
        bg = cands[0] if cands else ""
    bg = OVERRIDES.get(ch, bg)
    # 缩略图：回廊一口气摆 22 张卡，全部加载原图会卡且吃显存。
    # 生成 520 宽的小图供卡片用，点开大图时才加载原图。
    thumb = ""
    src = bg.replace("res://", "")
    if src and os.path.exists(src):
        from PIL import Image
        os.makedirs("assets/art/gallery_thumbs", exist_ok=True)
        out = f"assets/art/gallery_thumbs/ch{ch:02d}.jpg"
        im = Image.open(src).convert("RGB")
        im.thumbnail((520, 520))
        im.save(out, quality=82)
        thumb = "res://" + out
    entries.append({"chapter": ch, "bg": bg, "thumb": thumb, "caption": CAPTIONS[ch]})
    print(ch, bg, "->", thumb)

os.makedirs("data/text", exist_ok=True)
with open("data/text/gallery.json", "w", encoding="utf-8") as f:
    json.dump({"entries": entries}, f, ensure_ascii=False, indent=2)
    f.write("\n")
print("written", len(entries))
