#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""旅行章 v3 场景：车站用实拍立面，江岸用未进章的双人江边，其余新画独立画面。"""
from __future__ import annotations

import os
import random
from PIL import Image, ImageDraw, ImageEnhance, ImageFilter, ImageOps

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BG = os.path.join(ROOT, "assets", "art", "backgrounds")
PHOTO = r"C:\Users\gy123\.cursor\projects\d\assets"
DRAFT = PHOTO
W, H = 1920, 1080


def cover(im: Image.Image, w=W, h=H) -> Image.Image:
    im = im.convert("RGB")
    scale = max(w / im.width, h / im.height)
    nw, nh = max(w, int(im.width * scale) + 1), max(h, int(im.height * scale) + 1)
    im = im.resize((nw, nh), Image.Resampling.LANCZOS)
    left = (nw - w) // 2
    top = max(0, (nh - h) // 2)
    return im.crop((left, top, left + w, top + h))


def inner_photo(im: Image.Image) -> Image.Image:
    im = im.convert("RGB")
    px = im.load()

    def col_photo(x):
        samples = [px[x, y] for y in range(0, im.height, 6)]
        gray = sum(1 for r, g, b in samples if abs(r - g) < 10 and abs(g - b) < 10 and 150 < r < 230)
        return gray < len(samples) * 0.7

    xs = [x for x in range(im.width) if col_photo(x)]
    if not xs:
        return im
    return im.crop((xs[0], 0, xs[-1] + 1, im.height))


def paper(im: Image.Image, amt=0.05) -> Image.Image:
    im = im.convert("RGB")
    noise = Image.effect_noise(im.size, 18).convert("RGB")
    mixed = Image.blend(im, noise, amt)
    mixed = ImageEnhance.Contrast(mixed).enhance(1.05)
    return mixed


def save(im: Image.Image, name: str) -> None:
    path = os.path.join(BG, name)
    im.convert("RGB").save(path, quality=92)
    print(name, im.size)


def station_facade() -> Image.Image:
    im = inner_photo(Image.open(os.path.join(PHOTO, "image-342331ca-516f-4612-9c71-b47850e5215a.jpg")))
    w, h = im.size
    # 只留站房立面。右上角桌宠、前景拍立得和手都不进画面。
    facade = im.crop((int(w * 0.02), int(h * 0.06), int(w * 0.80), int(h * 0.50)))
    plaza = im.crop((int(w * 0.02), int(h * 0.78), int(w * 0.30), int(h * 0.97)))
    top = cover(facade, W, int(H * 0.80))
    ground = cover(plaza, W, H - top.height)
    canvas = Image.new("RGB", (W, H))
    canvas.paste(top, (0, 0))
    canvas.paste(ground, (0, top.height))
    canvas = canvas.filter(ImageFilter.UnsharpMask(radius=1.8, percent=160, threshold=2))
    canvas = ImageEnhance.Contrast(canvas).enhance(1.10)
    canvas = ImageEnhance.Color(canvas).enhance(1.08)
    return paper(canvas, 0.02)


def wheel_night() -> Image.Image:
    im = inner_photo(Image.open(os.path.join(PHOTO, "image-2b899a02-7e70-426d-9798-79e18c818115.jpg")))
    # 去掉右上角桌宠，保留轮子、灯带和左侧小亭的顶。
    im = im.crop((0, int(im.height * 0.04), int(im.width * 0.90), im.height))
    out = cover(im)
    out = out.filter(ImageFilter.UnsharpMask(radius=1.2, percent=110, threshold=2))
    return paper(out, 0.025)


def night_station() -> Image.Image:
    im = inner_photo(Image.open(os.path.join(PHOTO, "image-63cd7135-6fca-4112-aaa4-202b6ffb828e.jpg")))
    # 右上角桌宠裁掉，车站红星和立面留下。
    im = im.crop((0, int(im.height * 0.04), int(im.width * 0.78), int(im.height * 0.96)))
    out = cover(im)
    out = out.filter(ImageFilter.UnsharpMask(radius=1.2, percent=120, threshold=2))
    return paper(out, 0.02)


def cabin(window: Image.Image, dusk=False) -> Image.Image:
    wall = (92, 78, 68) if dusk else (214, 198, 176)
    floor = (62, 52, 46) if dusk else (156, 138, 118)
    seat = (74, 62, 56) if dusk else (168, 92, 72)
    cabin_im = Image.new("RGB", (W, H), wall)
    draw = ImageDraw.Draw(cabin_im)
    draw.rectangle((0, 760, W, H), fill=floor)
    draw.rounded_rectangle((70, 70, 1280, 760), radius=28, fill=(28, 24, 22))
    win = cover(window, 1148, 640)
    if dusk:
        win = ImageEnhance.Brightness(win).enhance(0.55)
        win = ImageEnhance.Color(win).enhance(0.7)
        win = Image.blend(win, Image.new("RGB", win.size, (48, 36, 64)), 0.28)
    cabin_im.paste(win, (100, 96))
    draw.rounded_rectangle((1360, 430, 1860, 760), radius=18, fill=seat)
    draw.rounded_rectangle((1400, 780, 1840, 1010), radius=14, fill=(210, 196, 172) if not dusk else (120, 104, 90))
    draw.rounded_rectangle((1450, 850, 1600, 940), radius=4, fill=(244, 236, 220))
    draw.rounded_rectangle((1620, 858, 1770, 948), radius=4, fill=(232, 218, 196))
    draw.line((1464, 874, 1586, 874), fill=(110, 78, 58), width=3)
    draw.line((1634, 882, 1756, 882), fill=(110, 78, 58), width=3)
    if dusk:
        draw.ellipse((1700, 120, 1820, 240), fill=(236, 196, 120))
    return paper(cabin_im, 0.035)


def bowl(draw, x, y, rim, soup):
    draw.ellipse((x, y + 70, x + 260, y + 150), fill=(90, 70, 54))
    draw.ellipse((x, y, x + 260, y + 120), fill=rim, outline=(120, 96, 74), width=3)
    draw.ellipse((x + 28, y + 22, x + 232, y + 100), fill=soup)
    for i in range(8):
        yy = y + 40 + i * 6
        draw.arc((x + 48, yy, x + 210, yy + 28), 200, 340, fill=(236, 214, 150), width=3)


def powder_shop() -> Image.Image:
    """夜市桌面：未进章的夜市稿，桌上换成两碗粉。"""
    base = cover(Image.open(os.path.join(DRAFT, "snack_street_v1.jpg")))
    return paper(base, 0.02)


def powder_shop_flat() -> Image.Image:
    im = Image.new("RGB", (W, H), (214, 168, 112))
    draw = ImageDraw.Draw(im)
    draw.rectangle((0, 0, W, 620), fill=(232, 196, 142))
    draw.rectangle((0, 620, W, H), fill=(150, 104, 72))
    # 窗外是傍晚的街，不是旧小馆那扇夜窗。
    draw.rounded_rectangle((980, 70, 1840, 560), radius=8, fill=(70, 52, 44))
    dusk = Image.new("RGB", (820, 450), (232, 150, 92))
    d = ImageDraw.Draw(dusk)
    d.rectangle((0, 250, 820, 450), fill=(92, 78, 96))
    for i, x in enumerate((40, 180, 340, 520, 680)):
        d.rectangle((x, 160 + i * 8, x + 90, 250), fill=(70, 58, 72))
        d.rectangle((x + 18, 190, x + 42, 230), fill=(255, 214, 130))
    d.ellipse((620, 40, 760, 180), fill=(255, 196, 110))
    im.paste(dusk, (1000, 90))
    draw.polygon([(0, 700), (W, 640), (W, H), (0, H)], fill=(122, 82, 56))
    bowl(draw, 280, 620, (246, 238, 222), (196, 92, 48))
    bowl(draw, 760, 650, (244, 234, 214), (168, 64, 42))
    draw.rounded_rectangle((1180, 700, 1280, 860), radius=8, fill=(176, 42, 36))
    draw.ellipse((1196, 680, 1264, 720), fill=(210, 70, 48))
    draw.line((560, 700, 700, 760), fill=(92, 62, 40), width=6)
    draw.line((570, 716, 710, 776), fill=(92, 62, 40), width=6)
    for x in (360, 820):
        draw.arc((x, 540, x + 80, 620), 200, 340, fill=(255, 244, 230), width=4)
    draw.ellipse((180, 80, 280, 180), fill=(255, 214, 140))
    draw.rectangle((210, 180, 250, 260), fill=(120, 84, 52))
    return paper(im, 0.04)


def morning_room() -> Image.Image:
    im = cover(Image.open(os.path.join(DRAFT, "lanting_lobby_v2.jpg")))
    im = ImageEnhance.Brightness(im).enhance(1.22)
    im = ImageEnhance.Color(im).enhance(0.92)
    im = Image.blend(im, Image.new("RGB", im.size, (255, 226, 176)), 0.12)
    return paper(im, 0.02)


def morning_room_flat() -> Image.Image:
    im = Image.new("RGB", (W, H), (236, 220, 190))
    draw = ImageDraw.Draw(im)
    draw.rectangle((0, 0, W, 640), fill=(244, 230, 204))
    draw.rounded_rectangle((80, 60, 900, 560), radius=10, fill=(168, 150, 128))
    morning = Image.new("RGB", (780, 460), (186, 214, 226))
    m = ImageDraw.Draw(morning)
    m.rectangle((0, 250, 780, 460), fill=(120, 158, 168))
    m.polygon([(0, 250), (180, 180), (360, 230), (560, 150), (780, 210), (780, 250)], fill=(150, 168, 160))
    m.ellipse((560, 40, 700, 180), fill=(255, 236, 180))
    im.paste(morning, (100, 80))
    draw.polygon([(0, 700), (W, 650), (W, H), (0, H)], fill=(168, 132, 96))
    draw.ellipse((620, 700, 980, 860), fill=(210, 190, 160))
    draw.ellipse((700, 640, 900, 780), fill=(232, 222, 200), outline=(140, 110, 84), width=3)
    draw.rectangle((860, 680, 920, 730), fill=(232, 222, 200))
    draw.ellipse((430, 760, 560, 860), fill=(236, 228, 210), outline=(150, 120, 90), width=3)
    draw.ellipse((1040, 770, 1170, 870), fill=(236, 228, 210), outline=(150, 120, 90), width=3)
    draw.polygon([(1240, 700), (1540, 680), (1560, 900), (1220, 920)], fill=(248, 242, 226))
    draw.line((1280, 760, 1500, 748), fill=(120, 96, 72), width=3)
    draw.line((1280, 800, 1480, 790), fill=(120, 96, 72), width=3)
    draw.line((1280, 840, 1460, 832), fill=(160, 70, 60), width=4)
    return paper(im, 0.04)


def afternoon_steps() -> Image.Image:
    src = Image.open(os.path.join(BG, "ch20_river_two_v1.jpg")).convert("RGB")
    # 下午只留江岸、桥和灯，和傍晚两个人走路的画面分开。
    bank = src.crop((0, int(src.height * 0.06), int(src.width * 0.22), int(src.height * 0.70)))
    im = cover(bank)
    im = ImageEnhance.Brightness(im).enhance(1.22)
    im = ImageEnhance.Color(im).enhance(1.06)
    im = Image.blend(im, Image.new("RGB", im.size, (255, 236, 190)), 0.12)
    return paper(im, 0.02)


def afternoon_steps_flat() -> Image.Image:
    im = Image.new("RGB", (W, H), (214, 226, 232))
    draw = ImageDraw.Draw(im)
    draw.rectangle((0, 0, W, 360), fill=(168, 206, 224))
    draw.ellipse((1480, 40, 1660, 220), fill=(255, 244, 200))
    draw.polygon([(0, 360), (420, 250), (860, 310), (1280, 220), (1920, 300), (1920, 420), (0, 420)], fill=(150, 168, 156))
    draw.rectangle((0, 400, W, 620), fill=(214, 206, 176))
    draw.rectangle((0, 400, W, 430), fill=(236, 230, 210))
    # 被晒白的石阶，往水边落下去。
    for i in range(7):
        y = 620 + i * 58
        shade = 232 - i * 8
        draw.polygon([(180 + i * 40, y), (1500 - i * 20, y - 18), (1560 - i * 10, y + 40), (140 + i * 30, y + 54)], fill=(shade, shade - 8, shade - 22))
    draw.rectangle((0, 980, W, H), fill=(196, 188, 156))
    draw.ellipse((1180, 860, 1280, 910), fill=(120, 150, 96))
    draw.ellipse((160, 900, 280, 960), fill=(90, 70, 58))
    draw.ellipse((176, 888, 250, 930), fill=(236, 228, 210))
    return paper(im, 0.045)


def night_lane() -> Image.Image:
    im = cover(Image.open(os.path.join(DRAFT, "plaza_pencil_night_v1.jpg")))
    im = ImageEnhance.Color(im).enhance(1.04)
    return paper(im, 0.02)


def night_lane_flat() -> Image.Image:
    im = Image.new("RGB", (W, H), (28, 32, 52))
    draw = ImageDraw.Draw(im)
    draw.rectangle((0, 0, W, 420), fill=(22, 26, 48))
    draw.polygon([(0, 420), (420, 180), (420, H), (0, H)], fill=(58, 48, 52))
    draw.polygon([(1920, 400), (1280, 200), (1280, H), (1920, H)], fill=(54, 46, 50))
    draw.polygon([(420, 360), (1280, 340), (1500, H), (280, H)], fill=(46, 44, 58))
    draw.polygon([(520, 420), (1180, 400), (1280, H), (460, H)], fill=(36, 40, 54))
    # 左侧铺子和雾玻璃。
    draw.rectangle((40, 220, 430, 760), fill=(78, 58, 48))
    draw.rectangle((80, 280, 390, 620), fill=(255, 196, 110))
    draw.rectangle((96, 300, 374, 600), fill=(255, 220, 160))
    for y in range(320, 580, 28):
        draw.line((110, y, 360, y + 8), fill=(230, 200, 160), width=2)
    # 右侧自行车和青菜筐。
    draw.ellipse((1560, 700, 1680, 820), outline=(30, 30, 34), width=6)
    draw.ellipse((1720, 700, 1840, 820), outline=(30, 30, 34), width=6)
    draw.line((1620, 760, 1780, 760), fill=(40, 40, 44), width=6)
    draw.line((1700, 700, 1740, 620), fill=(40, 40, 44), width=6)
    draw.rectangle((1688, 600, 1768, 650), fill=(70, 110, 64))
    # 左侧电瓶车。
    draw.rounded_rectangle((70, 760, 250, 860), radius=12, fill=(48, 52, 60))
    draw.ellipse((80, 840, 140, 910), fill=(24, 24, 28))
    draw.ellipse((190, 840, 250, 910), fill=(24, 24, 28))
    # 巷子深处的灯。
    for i, x in enumerate((700, 900, 1100)):
        y = 300 + i * 18
        draw.ellipse((x, y, x + 36, y + 48), fill=(255, 176, 84))
        draw.line((x + 18, y + 48, x + 18, y + 90), fill=(80, 64, 48), width=3)
    draw.ellipse((860, 40, 980, 160), fill=(230, 226, 200))
    return paper(im, 0.04)


def beach_day() -> Image.Image:
    src = cover(Image.open(os.path.join(BG, "beach_day_v1.png")))
    src = ImageEnhance.Color(src).enhance(1.05)
    src = ImageEnhance.Brightness(src).enhance(1.04)
    draw = ImageDraw.Draw(src, "RGBA")
    # 凉鞋和一小袋留在左下湿沙上，贝壳落在踏脚石旁边。
    draw.ellipse((150, 860, 250, 910), fill=(236, 214, 176, 255), outline=(120, 90, 64, 255))
    draw.ellipse((270, 872, 370, 922), fill=(228, 204, 164, 255), outline=(120, 90, 64, 255))
    draw.rounded_rectangle((70, 800, 170, 900), radius=10, fill=(196, 154, 96, 255), outline=(110, 78, 48, 255))
    draw.ellipse((980, 820, 1030, 852), fill=(244, 232, 214, 255), outline=(110, 86, 64, 255))
    draw.ellipse((1040, 832, 1086, 862), fill=(236, 220, 200, 255), outline=(110, 86, 64, 255))
    return paper(src.convert("RGB"), 0.03)


def beach_dusk() -> Image.Image:
    im = beach_day()
    wash = Image.new("RGB", im.size, (232, 118, 64))
    mask = Image.new("L", im.size, 0)
    draw = ImageDraw.Draw(mask)
    for y in range(im.height):
        draw.line((0, y, im.width, y), fill=int(200 * max(0, 1 - y / (im.height * 0.72))))
    dusk = Image.composite(Image.blend(im, wash, 0.55), im, mask)
    dusk = ImageEnhance.Brightness(dusk).enhance(0.82)
    dusk = Image.blend(dusk, Image.new("RGB", dusk.size, (72, 48, 86)), 0.16)
    draw = ImageDraw.Draw(dusk, "RGBA")
    draw.rounded_rectangle((70, 800, 190, 930), radius=12, fill=(150, 112, 72, 255), outline=(80, 56, 36, 255))
    draw.ellipse((160, 870, 250, 920), fill=(220, 206, 188, 255), outline=(90, 70, 52, 255))
    draw.ellipse((250, 880, 340, 928), fill=(214, 200, 182, 255), outline=(90, 70, 52, 255))
    return paper(dusk.convert("RGB"), 0.03)


def river_walk(src_name: str, bright=1.0, tint=None, amt=0.08) -> Image.Image:
    im = cover(Image.open(os.path.join(BG, src_name)))
    im = ImageEnhance.Brightness(im).enhance(bright)
    im = ImageEnhance.Contrast(im).enhance(1.04)
    if tint:
        im = Image.blend(im, Image.new("RGB", im.size, tint), amt)
    return paper(im, 0.025)


def main() -> None:
    random.seed(19)
    save(station_facade(), "ch19_station_v3.jpg")
    save(night_station(), "ch20_station_night_v3.jpg")
    save(wheel_night(), "ch20_wheel_night_v3.jpg")

    river = Image.open(os.path.join(BG, "ch19_river_two_v1.jpg")).convert("RGB")
    # 车窗只留江岸和桥，不把两个人放进窗外。
    window = river.crop((0, int(river.height * 0.16), int(river.width * 0.22), int(river.height * 0.68)))
    save(cabin(window, dusk=False), "ch19_train_v3.jpg")
    save(cabin(Image.open(os.path.join(BG, "ch20_wheel_night_v3.jpg")), dusk=True), "ch20_return_v3.jpg")

    save(powder_shop(), "ch19_powder_v3.jpg")
    save(morning_room(), "ch20_morning_v3.jpg")
    save(river_walk("ch19_river_two_v1.jpg", bright=1.02, tint=(255, 196, 132), amt=0.06), "ch19_river_v3.jpg")
    save(afternoon_steps(), "ch20_day_v3.jpg")
    save(night_lane(), "ch19_street_night_v3.jpg")
    save(beach_day(), "ch21_beach_day_v3.jpg")
    save(beach_dusk(), "ch21_beach_dusk_v3.jpg")


if __name__ == "__main__":
    main()
