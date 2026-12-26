import os, math, zipfile
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageEnhance, ImageChops

OUT = "/workspace/kaishidongle-art/final-cycling-pack"
ZIP_PATH = "/workspace/kaishidongle-art/kaishidongle_cycling_art_final.zip"

FONT_CN_BOLD = "/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc"
FONT_CN_REG  = "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc"
FONT_SERIF_I = "/usr/share/fonts/opentype/urw-base35/P052-BoldItalic.otf"
FONT_SERIF_B = "/usr/share/fonts/opentype/urw-base35/C059-Bold.otf"

def add_paper_grain_and_vignette(im_rgb, grain_amp=4.2, vig_strength=0.18, seed=11):
    arr = np.asarray(im_rgb).astype(np.float32)
    h, w, _ = arr.shape
    rng = np.random.default_rng(seed)
    n1 = rng.normal(0, grain_amp, (h // 2, w // 2, 1)).astype(np.float32)
    n1 = np.repeat(np.repeat(n1, 2, axis=0), 2, axis=1)[:h, :w, :]
    n2 = rng.normal(0, grain_amp * 0.45, (h, w, 1)).astype(np.float32)
    arr += n1 + n2

    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    dx = (xx - w * 0.5) / (w * 0.55)
    dy = (yy - h * 0.5) / (h * 0.58)
    r2 = dx * dx + dy * dy
    vig = 1.0 - vig_strength * np.clip((r2 - 0.55) / 1.15, 0.0, 1.0)
    arr *= vig[..., None]
    return Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGB")

def tint_sprite(im_rgba, tint_rgb, strength=0.12, brightness=1.0):
    arr = np.asarray(im_rgba).astype(np.float32)
    rgb = arr[..., :3] * brightness
    t = np.array(tint_rgb, dtype=np.float32)
    rgb = rgb * (1.0 - strength) + t * strength
    arr[..., :3] = np.clip(rgb, 0, 255)
    return Image.fromarray(arr.astype(np.uint8), "RGBA")

def draw_contact_shadow(canvas_rgba, cx, cy, rx, ry, alpha=115, blur=10):
    ov = Image.new("RGBA", canvas_rgba.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(ov)
    d.ellipse([cx - rx, cy - ry, cx + rx, cy + ry], fill=(22, 20, 18, alpha))
    ov = ov.filter(ImageFilter.GaussianBlur(blur))
    return Image.alpha_composite(canvas_rgba, ov)

def screen_blend_rgba(base_rgb, glow_rgba, x, y, scale=1.0, opacity=0.85):
    g = glow_rgba.resize((int(glow_rgba.width * scale), int(glow_rgba.height * scale)), Image.LANCZOS)
    layer = Image.new("RGBA", base_rgb.size, (0, 0, 0, 0))
    layer.paste(g, (int(x), int(y)), g)
    b = np.asarray(base_rgb).astype(np.float32) / 255.0
    l_arr = np.asarray(layer).astype(np.float32) / 255.0
    l_rgb = l_arr[..., :3]
    l_a = (l_arr[..., 3:4] * opacity)
    # Screen blend weighted by alpha
    screened = 1.0 - (1.0 - b) * (1.0 - l_rgb)
    out = b * (1.0 - l_a) + screened * l_a
    return Image.fromarray(np.clip(out * 255.0, 0, 255).astype(np.uint8), "RGB")

def draw_hud(canvas_rgba, remain_km, total_km=99, weather_tag="晨光 · 省道", dark_mode=False):
    W, H = canvas_rgba.size
    ov = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(ov)

    # Top-left translucent watercolor paper pill
    px, py, pw, ph = 48, 38, 468, 92
    if dark_mode:
        bg_col = (28, 33, 40, 168)
        border_col = (195, 186, 168, 120)
        text_main = (244, 238, 224, 245)
        text_sub = (206, 198, 182, 220)
        bar_bg = (82, 88, 96, 150)
        bar_fill = (232, 168, 98, 235)
    else:
        bg_col = (248, 243, 232, 192)
        border_col = (118, 102, 82, 130)
        text_main = (46, 38, 30, 245)
        text_sub = (102, 88, 72, 230)
        bar_bg = (196, 184, 164, 175)
        bar_fill = (86, 122, 106, 235)

    d.rounded_rectangle([px, py, px + pw, py + ph], radius=14, fill=bg_col, outline=border_col, width=2)
    f_title = ImageFont.truetype(FONT_CN_BOLD, 24)
    f_sub   = ImageFont.truetype(FONT_CN_REG, 17)
    f_hint  = ImageFont.truetype(FONT_CN_REG, 16)

    d.text((px + 22, py + 14), f"距离 临江  ·  剩余 {remain_km} 公里", font=f_title, fill=text_main)
    d.text((px + 22, py + 47), f"全程 {total_km} 公里   |   {weather_tag}", font=f_sub, fill=text_sub)

    # Progress bar
    bx0, by0, bx1, by1 = px + 22, py + 74, px + pw - 22, py + 82
    d.rounded_rectangle([bx0, by0, bx1, by1], radius=4, fill=bar_bg)
    frac = max(0.05, min(0.96, (total_km - remain_km) / float(total_km)))
    fx = int(bx0 + (bx1 - bx0) * frac)
    d.rounded_rectangle([bx0, by0, fx, by1], radius=4, fill=bar_fill)
    d.ellipse([fx - 6, by0 - 3, fx + 6, by1 + 3], fill=bar_fill, outline=text_main, width=1)

    # Bottom-right subtle control hint pill
    hx, hy, hw, hh = W - 365, H - 64, 318, 38
    d.rounded_rectangle([hx, hy, hx + hw, hy + hh], radius=10, fill=bg_col, outline=border_col, width=1)
    d.text((hx + 18, hy + 8), "[A / D] 控速    [W] 鸣笛    [Tab] 休息", font=f_hint, fill=text_sub)

    return Image.alpha_composite(canvas_rgba, ov)

def build_preview(mode):
    print(f"Composing 1080p preview: {mode}...")
    W, H = 1920, 1080
    bg = Image.open(f"{OUT}/backdrop_{mode}_1080p.jpg").convert("RGB").resize((W, H), Image.LANCZOS)
    road = Image.open(f"{OUT}/road_strip_{mode}_1080p.png").convert("RGBA")
    puddle = Image.open(f"{OUT}/puddle_{mode}.png").convert("RGBA")
    p_arr = np.asarray(puddle).astype(np.float32); p_arr[..., 3] *= 0.78; puddle = Image.fromarray(p_arr.astype(np.uint8), "RGBA")
    shop = Image.open(f"{OUT}/prop_roadside_shop.png").convert("RGBA")
    mile = Image.open(f"{OUT}/prop_milestone.png").convert("RGBA")
    glow = Image.open(f"{OUT}/headlight_glow.png").convert("RGBA")

    canvas = bg.convert("RGBA")

    # Place road strip cleanly along the bottom (~250px tall -> road top edge at y=830)
    road_y = H - road.height
    canvas.alpha_composite(road, (0, road_y))

    # Ground line for roadside props (top verge of road)
    verge_y = road_y + 42

    if mode == "morning":
        # Roadside country shop tucked gently on far-left verge
        sh = shop.resize((250, int(250 * shop.height / shop.width)), Image.LANCZOS)
        sh = tint_sprite(sh, (245, 232, 205), strength=0.10)
        canvas = draw_contact_shadow(canvas, 195, verge_y + 10, 105, 14, alpha=70, blur=10)
        canvas.alpha_composite(sh, (70, verge_y - sh.height + 16))

        # S211 / 99 stone milestone on mid-left shoulder
        ms = mile.resize((68, int(68 * mile.height / mile.width)), Image.LANCZOS)
        canvas = draw_contact_shadow(canvas, 445, verge_y + 16, 26, 7, alpha=75, blur=6)
        canvas.alpha_composite(ms, (412, verge_y - ms.height + 20))

        # Perspective 临江 68 km sign on right roadside shoulder
        sign = Image.open(f"{OUT}/sign_linjiang_68km.png").convert("RGBA")
        sg = sign.resize((210, int(210 * sign.height / sign.width)), Image.LANCZOS)
        canvas = draw_contact_shadow(canvas, 1525, verge_y + 20, 48, 10, alpha=80, blur=7)
        canvas.alpha_composite(sg, (1420, verge_y - sg.height + 26))

        # Morning puddle on asphalt
        pd = puddle.resize((340, int(340 * puddle.height / puddle.width)), Image.LANCZOS)
        canvas.alpha_composite(pd, (1080, road_y + 135))

        # Rider on black cruiser (~305px tall -> ~28% of 1080p viewport height!)
        rider = Image.open(f"{OUT}/rider_moto_hd.png").convert("RGBA")
        rh = 310
        rw = int(rh * rider.width / rider.height)
        rider_s = rider.resize((rw, rh), Image.LANCZOS)
        rider_s = tint_sprite(rider_s, (255, 240, 212), strength=0.06, brightness=1.02)
        rx, ry = 540, road_y + 150 - rh
        # Dual tire contact shadow + soft under-bike shadow
        canvas = draw_contact_shadow(canvas, rx + int(rw * 0.50), ry + rh - 6, int(rw * 0.40), 14, alpha=110, blur=10)
        canvas = draw_contact_shadow(canvas, rx + int(rw * 0.23), ry + rh - 4, 48, 9, alpha=125, blur=5)
        canvas = draw_contact_shadow(canvas, rx + int(rw * 0.80), ry + rh - 4, 48, 9, alpha=125, blur=5)
        canvas.alpha_composite(rider_s, (rx, ry))

        # Subtle warm morning sun glow upper-right
        rgb = canvas.convert("RGB")
        rgb = add_paper_grain_and_vignette(rgb, grain_amp=3.8, vig_strength=0.14, seed=21)
        canvas = draw_hud(rgb.convert("RGBA"), remain_km=68, weather_tag="晨光 · 省道", dark_mode=False)

    elif mode == "rain":
        # Milestone on left shoulder (cool damp tint)
        ms = mile.resize((66, int(66 * mile.height / mile.width)), Image.LANCZOS)
        ms = tint_sprite(ms, (130, 148, 165), strength=0.22, brightness=0.88)
        canvas = draw_contact_shadow(canvas, 330, verge_y + 16, 26, 7, alpha=85, blur=7)
        canvas.alpha_composite(ms, (298, verge_y - ms.height + 20))

        # Perspective 临江 35 km sign on right shoulder (damp cool tint)
        sign = Image.open(f"{OUT}/sign_linjiang_35km.png").convert("RGBA")
        sg = sign.resize((210, int(210 * sign.height / sign.width)), Image.LANCZOS)
        sg = tint_sprite(sg, (120, 142, 162), strength=0.22, brightness=0.88)
        canvas = draw_contact_shadow(canvas, 1500, verge_y + 20, 48, 10, alpha=85, blur=8)
        canvas.alpha_composite(sg, (1395, verge_y - sg.height + 26))

        # Rain puddles on wet asphalt
        pd1 = puddle.resize((380, int(380 * puddle.height / puddle.width)), Image.LANCZOS)
        pd2 = puddle.resize((260, int(260 * puddle.height / puddle.width)), Image.LANCZOS)
        canvas.alpha_composite(pd1, (1010, road_y + 130))
        canvas.alpha_composite(pd2, (220, road_y + 150))

        # Rider on black cruiser (cool overcast rain tint)
        rider = Image.open(f"{OUT}/rider_moto_hd.png").convert("RGBA")
        rh = 310
        rw = int(rh * rider.width / rider.height)
        rider_s = rider.resize((rw, rh), Image.LANCZOS)
        rider_s = tint_sprite(rider_s, (122, 146, 170), strength=0.20, brightness=0.90)
        rx, ry = 500, road_y + 150 - rh

        # Subtle wet road vertical reflection below bike
        refl = rider_s.transpose(Image.FLIP_TOP_BOTTOM).crop((0, 0, rw, int(rh * 0.35)))
        r_arr = np.asarray(refl).astype(np.float32)
        fade = np.linspace(0.24, 0.0, r_arr.shape[0])[:, None]
        r_arr[..., 3] *= fade
        refl = Image.fromarray(r_arr.astype(np.uint8), "RGBA").filter(ImageFilter.GaussianBlur(2.5))
        canvas.alpha_composite(refl, (rx, ry + rh - 10))

        canvas = draw_contact_shadow(canvas, rx + int(rw * 0.50), ry + rh - 5, int(rw * 0.42), 14, alpha=125, blur=10)
        canvas.alpha_composite(rider_s, (rx, ry))

        # Warm feathered headlight glow cutting through the rain!
        rgb = canvas.convert("RGB")
        # Headlight sits at roughly x = rx + rw*0.76, y = ry + rh*0.47
        rgb = screen_blend_rgba(rgb, glow, rx + int(rw * 0.79) - int(64 * 1.10), ry + int(rh * 0.565) - int(210 * 1.10), scale=1.10, opacity=0.92)

        # Rain streaks overlay
        rain_ov = Image.open(f"{OUT}/rain_overlay.png").convert("RGBA")
        canvas = Image.alpha_composite(rgb.convert("RGBA"), rain_ov)

        rgb = add_paper_grain_and_vignette(canvas.convert("RGB"), grain_amp=4.0, vig_strength=0.22, seed=31)
        canvas = draw_hud(rgb.convert("RGBA"), remain_km=35, weather_tag="阵雨 · 省道", dark_mode=True)

    elif mode == "dusk":
        # Distant roadside shop silhouette on far-left
        sh = shop.resize((220, int(220 * shop.height / shop.width)), Image.LANCZOS)
        sh = tint_sprite(sh, (196, 118, 86), strength=0.30, brightness=0.80)
        canvas = draw_contact_shadow(canvas, 175, verge_y + 10, 92, 12, alpha=80, blur=9)
        canvas.alpha_composite(sh, (65, verge_y - sh.height + 16))

        # Perspective 临江 12 km sign on right shoulder (warm amber dusk tint)
        sign = Image.open(f"{OUT}/sign_linjiang_12km.png").convert("RGBA")
        sg = sign.resize((210, int(210 * sign.height / sign.width)), Image.LANCZOS)
        sg = tint_sprite(sg, (218, 134, 88), strength=0.24, brightness=0.88)
        canvas = draw_contact_shadow(canvas, 1510, verge_y + 20, 48, 10, alpha=90, blur=8)
        canvas.alpha_composite(sg, (1405, verge_y - sg.height + 26))

        # Warm dusk sunset puddle
        pd = puddle.resize((350, int(350 * puddle.height / puddle.width)), Image.LANCZOS)
        canvas.alpha_composite(pd, (1050, road_y + 135))

        # Iconic emotional dusk beat: 陆洵 pushing the black cruiser!
        pusher = Image.open(f"{OUT}/pusher_moto_f1.png").convert("RGBA")
        ph = 315
        pw = int(ph * pusher.width / pusher.height)
        pusher_s = pusher.resize((pw, ph), Image.LANCZOS)
        pusher_s = tint_sprite(pusher_s, (224, 138, 86), strength=0.20, brightness=0.90)
        px, py = 545, road_y + 150 - ph
        canvas = draw_contact_shadow(canvas, px + int(pw * 0.50), py + ph - 5, int(pw * 0.42), 14, alpha=125, blur=10)
        canvas.alpha_composite(pusher_s, (px, py))

        # Soft warm headlight glow still illuminating dusk road ahead
        rgb = canvas.convert("RGB")
        rgb = screen_blend_rgba(rgb, glow, px + int(pw * 0.79) - int(64 * 1.18), py + int(ph * 0.555) - int(210 * 1.18), scale=1.18, opacity=0.95)
        rgb = add_paper_grain_and_vignette(rgb, grain_amp=4.2, vig_strength=0.22, seed=41)
        canvas = draw_hud(rgb.convert("RGBA"), remain_km=12, weather_tag="黄昏 · 推车前行", dark_mode=True)

    out_path = f"{OUT}/preview_{mode}_1080p.png"
    canvas.convert("RGB").save(out_path, optimize=True)
    print(f"Saved {out_path}")

for m in ["morning", "rain", "dusk"]:
    build_preview(m)

# ============================================================
# FINAL PACK OVERVIEW SHEET (final_pack_sheet.png)
# ============================================================
print("Building final_pack_sheet.png...")
SW, SH = 2400, 1620
sheet = Image.new("RGB", (SW, SH), (244, 238, 226))
# Add subtle watercolor paper grain to sheet background
sheet = add_paper_grain_and_vignette(sheet, grain_amp=3.5, vig_strength=0.06, seed=99)
sheet_rgba = sheet.convert("RGBA")
d = ImageDraw.Draw(sheet_rgba)

f_h1 = ImageFont.truetype(FONT_CN_BOLD, 34)
f_h2 = ImageFont.truetype(FONT_CN_BOLD, 21)
f_sm = ImageFont.truetype(FONT_CN_REG, 16)
f_en = ImageFont.truetype(FONT_SERIF_I, 20)

# Header bar
d.text((54, 34), "《开始懂了》骑行阶段最终美术素材包  ·  Godot-Ready Asset Sheet (v3 Final)", font=f_h1, fill=(44, 36, 28, 255))
d.text((56, 80), "全程 99 公里（临江线）  |  黑色复古巡航摩托  |  陆洵骑士穿搭 + 邮差包彩蛋 “Every Mile, Still You. / HH & QMJ · 99”", font=f_sm, fill=(102, 88, 72, 240))
d.line([(54, 114), (SW - 54, 114)], fill=(176, 162, 140, 200), width=2)

def card(x, y, w, h, title, dark=False):
    fill = (38, 44, 54, 245) if dark else (251, 248, 241, 230)
    outline = (118, 128, 142, 180) if dark else (188, 174, 152, 210)
    tcol = (238, 232, 218, 245) if dark else (58, 48, 38, 245)
    d.rounded_rectangle([x, y, x + w, y + h], radius=16, fill=fill, outline=outline, width=2)
    d.text((x + 20, y + 14), title, font=f_h2, fill=tcol)

def paste_fit(path, box_x, box_y, box_w, box_h, label=None, dark=False):
    im = Image.open(path).convert("RGBA")
    s = min(box_w / im.width, box_h / im.height)
    nw, nh = max(1, int(im.width * s)), max(1, int(im.height * s))
    im_s = im.resize((nw, nh), Image.LANCZOS)
    px = box_x + (box_w - nw) // 2
    py = box_y + (box_h - nh) // 2
    sheet_rgba.alpha_composite(im_s, (px, py))
    if label:
        col = (210, 206, 196, 235) if dark else (98, 86, 72, 235)
        tw = d.textlength(label, font=f_sm)
        d.text((box_x + (box_w - tw) / 2, box_y + box_h + 4), label, font=f_sm, fill=col)

# Left Column: Front HD Portrait + Bag Easter Egg Closeup
card(54, 134, 650, 1430, "1. 陆洵正面立绘 & 邮差包艺术印章特写")
front_im = Image.open(f"{OUT}/moto_outfit_front_hd.png").convert("RGB")
fs = min(610 / front_im.width, 940 / front_im.height)
front_s = front_im.resize((int(front_im.width * fs), int(front_im.height * fs)), Image.LANCZOS)
fx = 54 + (650 - front_s.width) // 2
sheet_rgba.paste(front_s, (fx, 186))

# Bag closeup inset
bag_im = Image.open(f"{OUT}/bag_easter_egg_closeup.png").convert("RGB")
bs = min(590 / bag_im.width, 360 / bag_im.height)
bag_s = bag_im.resize((int(bag_im.width * bs), int(bag_im.height * bs)), Image.LANCZOS)
bx = 54 + (650 - bag_s.width) // 2
by = 1155
d.rounded_rectangle([bx - 6, by - 6, bx + bag_s.width + 6, by + bag_s.height + 6], radius=10, fill=(68, 52, 40, 255))
sheet_rgba.paste(bag_s, (bx, by))
d.text((bx, by + bag_s.height + 12), "bag_easter_egg_closeup.png  ·  Every Mile, Still You. / HH & QMJ · 99", font=f_sm, fill=(92, 76, 60, 240))

# Top-Right Card: Riding Sprites + Rotatable Wheel + Headlight Glow
card(734, 134, 1612, 435, "2. 骑行拆分件（车身风动 2 帧 + 独立旋转车轮 + 羽化车灯）", dark=True)
paste_fit(f"{OUT}/rider_moto_body_f1.png", 760, 195, 360, 315, "rider_moto_body_f1.png", dark=True)
paste_fit(f"{OUT}/rider_moto_body_f2.png", 1145, 195, 360, 315, "rider_moto_body_f2.png", dark=True)
paste_fit(f"{OUT}/moto_wheel.png", 1545, 225, 245, 245, "moto_wheel.png (360° 独立旋转)", dark=True)
paste_fit(f"{OUT}/headlight_glow.png", 1835, 200, 480, 300, "headlight_glow.png (柔和羽化光锥)", dark=True)

# Mid-Right Card: 3-Frame Push Walk Cycle
card(734, 594, 1612, 445, "3. 推车步行循环（3 帧连贯迈步 · 暗色背景去白边验证）", dark=True)
paste_fit(f"{OUT}/pusher_moto_f1.png", 790, 655, 450, 325, "pusher_moto_f1.png (左脚迈步)", dark=True)
paste_fit(f"{OUT}/pusher_moto_f2.png", 1315, 655, 450, 325, "pusher_moto_f2.png (收步过渡)", dark=True)
paste_fit(f"{OUT}/pusher_moto_f3.png", 1840, 655, 450, 325, "pusher_moto_f3.png (右脚迈步)", dark=True)

# Bottom-Right Card: Road Signs, Props, Puddles
card(734, 1064, 1612, 500, "4. 临江 99km 里程路牌（3 枚）· 省道小卖部 & S211 里程碑 · 三时段水洼")
paste_fit(f"{OUT}/sign_linjiang_68km.png", 760, 1130, 210, 370, "sign_linjiang_68km", dark=False)
paste_fit(f"{OUT}/sign_linjiang_35km.png", 980, 1130, 210, 370, "sign_linjiang_35km", dark=False)
paste_fit(f"{OUT}/sign_linjiang_12km.png", 1200, 1130, 210, 370, "sign_linjiang_12km", dark=False)
paste_fit(f"{OUT}/prop_roadside_shop.png", 1435, 1165, 310, 320, "prop_roadside_shop", dark=False)
paste_fit(f"{OUT}/prop_milestone.png", 1765, 1210, 160, 275, "prop_milestone (S211/99)", dark=False)
# 3 puddles stacked neatly on far right
paste_fit(f"{OUT}/puddle_morning.png", 1960, 1130, 355, 105, "puddle_morning", dark=False)
paste_fit(f"{OUT}/puddle_rain.png",    1960, 1265, 355, 105, "puddle_rain", dark=False)
paste_fit(f"{OUT}/puddle_dusk.png",    1960, 1400, 355, 105, "puddle_dusk", dark=False)

sheet_rgba.convert("RGB").save(f"{OUT}/final_pack_sheet.png", optimize=True)
print("Saved final_pack_sheet.png")

# ============================================================
# README.txt + ZIP PACKAGE
# ============================================================
readme_text = """《开始懂了》骑行阶段最终美术素材包 (Godot-Ready v3 Final)
==========================================================

一、核心设定与彩蛋核对
- 主角：陆洵（保留短碎黑发、无眼镜、白色有线耳机、挂颈银色卡祖笛，复古温暖透明水彩画风）
- 穿搭：暖灰褐立领短款翻毛皮/工装夹克 + 浅燕麦内搭 + 做旧深棕帆布斜挎邮差包 + 深靛蓝直筒牛仔裤 + 黑色系带马丁靴 + 露指黑色战术骑行手套
- 邮差包专属艺术印章：
    Every Mile, Still You.
    HH & QMJ · 99
- 载具：黑色复古巡航摩托车（泪滴油箱、圆头灯、辐条轮、复古头盔）
- 路线与里程：全程 99 公里（化名“临江”，不出现任何真实地名），路牌依次为 68 km / 35 km / 12 km，里程碑为 S211 / 99。

二、文件清单与 Godot 接入建议
1. 立绘与特写
   - moto_outfit_front_hd.png       : 高清全身正面立绘
   - bag_easter_egg_closeup.png     : 邮差包艺术印章高清特写

2. 角色与摩托车动画件（均已做暗色背景发丝去白边处理）
   - rider_moto_hd.png              : 完整骑行静态参考件
   - rider_moto_body_f1.png         : 骑行车身帧 1（已镂空前后轮，供独立旋转车轮挂载）
   - rider_moto_body_f2.png         : 骑行车身帧 2（微妙风动，建议与 f1 以 4~6 FPS 循环播放并配合 ±1.5px 车身微震）
   - moto_wheel.png                 : 360° 独立旋转辐条车轮（挂在车身 Node2D 下方前后轮轴位置，根据车速 rotation += speed * delta）
   - pusher_moto_f1.png / f2 / f3   : 3 帧推车步行循环（建议 4~5 FPS，顺序 f1 -> f2 -> f3 -> f2 循环）
   - headlight_glow.png             : 柔和羽化暖光车灯锥（CanvasItemMaterial -> Blend Mode: Add 或 Screen，雨夜/黄昏阶段开启）

3. 1080p 背景与无缝滚动路面（视差卷轴）
   - backdrop_morning_1080p.jpg     : 晨光远景 1920x1080
   - backdrop_rain_1080p.jpg        : 阵雨远景 1920x1080
   - backdrop_dusk_1080p.jpg        : 黄昏远景 1920x1080
   - road_strip_morning_1080p.png   : 1920px 宽无缝水平平铺柏油路面（晨光）
   - road_strip_rain_1080p.png      : 1920px 宽无缝水平平铺湿润路面（阵雨）
   - road_strip_dusk_1080p.png      : 1920px 宽无缝水平平铺暖色路面（黄昏）
   - rain_overlay.png               : 透明水彩斜雨丝图层（可两层错速斜向下循环移动）

4. 路边道具与环境细节
   - sign_linjiang_68km.png         : 临江 68 km 透视路牌（带底座草丛）
   - sign_linjiang_35km.png         : 临江 35 km 透视路牌（带底座草丛）
   - sign_linjiang_12km.png         : 临江 12 km 透视路牌（带底座草丛）
   - prop_roadside_shop.png         : 省道乡间小卖部剪影建筑
   - prop_milestone.png             : 经典中国省道石质里程碑（S211 / 99）
   - puddle_morning.png / rain / dusk : 三时段匹配色调路面水洼

5. 实机效果预览与总览图
   - preview_morning_1080p.png      : 1920x1080 晨光骑行实机效果图
   - preview_rain_1080p.png         : 1920x1080 阵雨骑行实机效果图
   - preview_dusk_1080p.png         : 1920x1080 黄昏推车实机效果图
   - final_pack_sheet.png           : 全素材总览图
"""

with open(f"{OUT}/README.txt", "w", encoding="utf-8") as f:
    f.write(readme_text)

deliverables = [
    "README.txt",
    "moto_outfit_front_hd.png",
    "bag_easter_egg_closeup.png",
    "moto_wheel.png",
    "rider_moto_hd.png",
    "rider_moto_body_f1.png",
    "rider_moto_body_f2.png",
    "pusher_moto_f1.png",
    "pusher_moto_f2.png",
    "pusher_moto_f3.png",
    "headlight_glow.png",
    "backdrop_morning_1080p.jpg",
    "backdrop_rain_1080p.jpg",
    "backdrop_dusk_1080p.jpg",
    "road_strip_morning_1080p.png",
    "road_strip_rain_1080p.png",
    "road_strip_dusk_1080p.png",
    "rain_overlay.png",
    "puddle_morning.png",
    "puddle_rain.png",
    "puddle_dusk.png",
    "sign_linjiang_68km.png",
    "sign_linjiang_35km.png",
    "sign_linjiang_12km.png",
    "prop_roadside_shop.png",
    "prop_milestone.png",
    "preview_morning_1080p.png",
    "preview_rain_1080p.png",
    "preview_dusk_1080p.png",
    "final_pack_sheet.png",
]

with zipfile.ZipFile(ZIP_PATH, "w", zipfile.ZIP_DEFLATED) as zf:
    for fname in deliverables:
        fpath = os.path.join(OUT, fname)
        assert os.path.exists(fpath), f"Missing deliverable: {fpath}"
        zf.write(fpath, arcname=f"kaishidongle_cycling_art_final/{fname}")

print(f"Created {ZIP_PATH} ({os.path.getsize(ZIP_PATH)/1024/1024:.2f} MB) with {len(deliverables)} files!")
