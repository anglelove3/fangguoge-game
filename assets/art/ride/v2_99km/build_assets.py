import os, math
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageEnhance, ImageChops

OUT = "/workspace/kaishidongle-art/final-cycling-pack"
SRC = f"{OUT}/src"
V3 = "/workspace/kaishidongle-art/luxun-moto-v3"
V2 = "/workspace/kaishidongle-art/side-scroll-cycling-v2"
V1 = "/workspace/kaishidongle-art/side-scroll-cycling"

FONT_CJK = "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc"
FONT_CJK_B = "/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc"
FONT_STAMP_1 = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
FONT_STAMP_2 = "/usr/share/fonts/truetype/sand-box/google/Space Mono/SpaceMono-Regular.ttf"
if not os.path.exists(FONT_STAMP_2):
    FONT_STAMP_2 = "/usr/share/fonts/truetype/dejavu/DejaVuSansMono-Bold.ttf"


def find_coeffs(src_pts, dst_pts):
    """PIL perspective transform coefficients mapping dst -> src."""
    matrix = []
    for p1, p2 in zip(dst_pts, src_pts):
        matrix.append([p1[0], p1[1], 1, 0, 0, 0, -p2[0]*p1[0], -p2[0]*p1[1]])
        matrix.append([0, 0, 0, p1[0], p1[1], 1, -p2[1]*p1[0], -p2[1]*p1[1]])
    A = np.array(matrix, dtype=np.float64)
    B = np.array(src_pts, dtype=np.float64).reshape(8)
    res = np.linalg.solve(A, B)
    return tuple(res.tolist())


def flood_bg_cutout(im_rgb, tol=28, feather=1.0):
    """Clean white-background cutout using border flood-fill + soft anti-aliased edge."""
    from collections import deque
    arr = np.asarray(im_rgb.convert("RGB")).astype(np.float32)
    h, w, _ = arr.shape
    # Detect white-ish pixels
    lum = arr.mean(axis=2)
    sat = arr.max(axis=2) - arr.min(axis=2)
    is_white = (lum > 255 - tol) & (sat < 22)

    visited = np.zeros((h, w), dtype=bool)
    q = deque()
    for x in range(w):
        if is_white[0, x]:
            visited[0, x] = True; q.append((0, x))
        if is_white[h-1, x]:
            visited[h-1, x] = True; q.append((h-1, x))
    for y in range(h):
        if is_white[y, 0]:
            visited[y, 0] = True; q.append((y, 0))
        if is_white[y, w-1]:
            visited[y, w-1] = True; q.append((y, w-1))

    while q:
        y, x = q.popleft()
        for ny, nx in ((y-1, x), (y+1, x), (y, x-1), (y, x+1)):
            if 0 <= ny < h and 0 <= nx < w and not visited[ny, nx] and is_white[ny, nx]:
                visited[ny, nx] = True
                q.append((ny, nx))

    # Also remove enclosed pure-white wheel spoke holes / gaps (very bright & unsaturated)
    inner_holes = (lum > 243) & (sat < 14) & (~visited)
    bg = visited | inner_holes

    alpha = np.where(bg, 0.0, 255.0).astype(np.float32)
    # Softly remove near-white fringe pixels directly bordering bg
    bg_dil = np.asarray(Image.fromarray((bg.astype(np.uint8) * 255)).filter(ImageFilter.MaxFilter(5))) > 0
    edge = bg_dil & (~bg)
    # Where edge pixel is very bright and low-sat, ramp alpha down
    whiteness = np.clip((lum - 185.0) / 60.0, 0.0, 1.0) * np.clip((26.0 - sat) / 20.0, 0.0, 1.0)
    alpha = np.where(edge, alpha * (1.0 - whiteness * 0.92), alpha)

    # Slight smooth on alpha
    a_img = Image.fromarray(np.clip(alpha, 0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.55))
    alpha = np.asarray(a_img).astype(np.float32)
    alpha[bg] = 0.0

    # Color decontamination against white bg: C_fg = (C - (1-a)*255) / a for partial alpha
    a_norm = np.clip(alpha / 255.0, 0.0, 1.0)
    out_rgb = arr.copy()
    partial = (a_norm > 0.05) & (a_norm < 0.96)
    for c in range(3):
        unblended = (arr[..., c] - (1.0 - a_norm) * 255.0) / np.maximum(a_norm, 0.22)
        out_rgb[..., c] = np.where(partial, np.clip(unblended, 0, 255), arr[..., c])

    rgba = np.dstack([out_rgb, alpha])
    return Image.fromarray(np.clip(rgba, 0, 255).astype(np.uint8), "RGBA")


def defringe_dark_bg(im_rgba, hair_y_max_ratio=0.30):
    """Strong dark-background hair & silhouette defringe so zero pale halo specks show against dark dusk/rain clouds."""
    arr = np.asarray(im_rgba.convert("RGBA")).astype(np.float32)
    h, w, _ = arr.shape
    rgb = arr[..., :3]
    a = arr[..., 3]
    lum = rgb.mean(axis=2)
    sat = rgb.max(axis=2) - rgb.min(axis=2)

    trans = (a < 18).astype(np.uint8) * 255
    near1 = np.asarray(Image.fromarray(trans).filter(ImageFilter.MaxFilter(3))) > 0
    near2 = np.asarray(Image.fromarray(trans).filter(ImageFilter.MaxFilter(5))) > 0

    # 1. Hair region (upper part): kill any pale/greyish pixels on the outer 2px boundary
    hair_zone = np.zeros((h, w), dtype=bool)
    hair_zone[:int(h * hair_y_max_ratio), :] = True
    hair_fringe = hair_zone & near2 & (a > 0) & (lum > 75) & (sat < 35)
    # Darken pale fringe toward natural ink-black hair color (34, 32, 30) and trim very faint outermost specks
    t = np.clip((lum - 65.0) / 95.0, 0.0, 1.0)
    target = np.array([34.0, 32.0, 30.0], dtype=np.float32)
    for c in range(3):
        rgb[..., c] = np.where(hair_fringe, rgb[..., c] * (1.0 - 0.88 * t) + target[c] * (0.88 * t), rgb[..., c])
    # Drop ultra-pale semi-transparent stray hair specks completely
    hair_specks = hair_zone & near1 & (lum > 145) & (sat < 28) & (a < 230)
    a = np.where(hair_specks, a * 0.15, a)

    # 2. General silhouette outer 1px: remove bright white halo pixels everywhere
    gen_fringe = near1 & (a > 0) & (a < 235) & (lum > 185) & (sat < 22)
    a = np.where(gen_fringe, a * 0.30, a)
    for c in range(3):
        rgb[..., c] = np.where(gen_fringe, rgb[..., c] * 0.65, rgb[..., c])

    arr[..., :3] = np.clip(rgb, 0, 255)
    arr[..., 3] = np.clip(a, 0, 255)
    return Image.fromarray(arr.astype(np.uint8), "RGBA")


def crop_tight(im_rgba, pad=6):
    a = np.asarray(im_rgba)[..., 3]
    ys, xs = np.where(a > 12)
    if len(xs) == 0:
        return im_rgba
    x0 = max(0, int(xs.min()) - pad)
    y0 = max(0, int(ys.min()) - pad)
    x1 = min(im_rgba.size[0], int(xs.max()) + pad + 1)
    y1 = min(im_rgba.size[1], int(ys.max()) + pad + 1)
    return im_rgba.crop((x0, y0, x1, y1))


def draw_tracked(draw, x, y, text, font, fill, tracking=4):
    cur_x = x
    for ch in text:
        draw.text((cur_x, y), ch, font=font, fill=fill)
        bb = draw.textbbox((0, 0), ch, font=font)
        cur_x += (bb[2] - bb[0]) + tracking
    return cur_x


def measure_tracked(draw, text, font, tracking=4):
    w = 0
    for i, ch in enumerate(text):
        bb = draw.textbbox((0, 0), ch, font=font)
        w += (bb[2] - bb[0])
        if i < len(text) - 1:
            w += tracking
    return w


def stamp_bag_text(im, quad_dst, opacity=0.84, distressed=True):
    """Stamp artistic vintage heritage serif emblem: 'Every Mile, Still You.' + diamond rule + 'HH & QMJ · 99'."""
    base = im.convert("RGBA")
    W, H = base.size

    tw, th = 960, 340
    plate = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    d = ImageDraw.Draw(plate)

    f_italic = ImageFont.truetype("/usr/share/fonts/opentype/urw-base35/P052-BoldItalic.otf", 72)
    f_serif = ImageFont.truetype("/usr/share/fonts/opentype/urw-base35/C059-Bold.otf", 48)
    f_amp = ImageFont.truetype("/usr/share/fonts/opentype/urw-base35/P052-BoldItalic.otf", 62)

    ink = (26, 19, 13, 255)
    ink_sub = (34, 24, 16, 245)

    # Line 1: Every Mile, Still You. (elegant literary italic serif)
    line1 = "Every Mile, Still You."
    b1 = d.textbbox((0, 0), line1, font=f_italic)
    w1 = b1[2] - b1[0]
    d.text(((tw - w1) // 2, 54), line1, font=f_italic, fill=ink)

    # Vintage ornamental rule with central diamond
    cy_rule = 166
    cx = tw // 2
    half_rule = int(w1 * 0.42)
    gap = 22
    d.line((cx - half_rule, cy_rule, cx - gap, cy_rule), fill=(38, 28, 19, 195), width=3)
    d.line((cx + gap, cy_rule, cx + half_rule, cy_rule), fill=(38, 28, 19, 195), width=3)
    # Small diamond in center
    dia = [(cx, cy_rule - 8), (cx + 9, cy_rule), (cx, cy_rule + 8), (cx - 9, cy_rule)]
    d.polygon(dia, fill=(34, 24, 16, 220))
    # Tiny side dots
    d.ellipse((cx - half_rule - 8, cy_rule - 3, cx - half_rule - 2, cy_rule + 3), fill=(38, 28, 19, 180))
    d.ellipse((cx + half_rule + 2, cy_rule - 3, cx + half_rule + 8, cy_rule + 3), fill=(38, 28, 19, 180))

    # Line 2: wide-tracked HH + artistic italic & + QMJ · 99
    part_l = "HH"
    part_amp = "&"
    part_r = "QMJ · 99"
    tr = 8
    wl = measure_tracked(d, part_l, f_serif, tracking=tr)
    wa_b = d.textbbox((0, 0), part_amp, font=f_amp)
    w_amp = wa_b[2] - wa_b[0]
    wr = measure_tracked(d, part_r, f_serif, tracking=tr)
    sp = 20
    total_w2 = wl + sp + w_amp + sp + wr
    sx = (tw - total_w2) // 2
    y2 = 198
    draw_tracked(d, sx, y2, part_l, f_serif, ink_sub, tracking=tr)
    d.text((sx + wl + sp, y2 - 9), part_amp, font=f_amp, fill=ink)
    draw_tracked(d, sx + wl + sp + w_amp + sp, y2, part_r, f_serif, ink_sub, tracking=tr)

    if distressed:
        rng = np.random.default_rng(99)
        pa = np.asarray(plate).astype(np.float32)
        yy, xx = np.mgrid[0:th, 0:tw]
        weave = (np.sin(xx * 0.65) * np.sin(yy * 0.65)) * 0.5 + 0.5
        speck = rng.uniform(0.78, 1.0, (th, tw))
        mask = np.clip(0.86 + 0.14 * weave * speck, 0.74, 1.0)
        pa[..., 3] *= mask
        plate = Image.fromarray(np.clip(pa, 0, 255).astype(np.uint8), "RGBA")

    src_pts = [(0, 0), (tw, 0), (tw, th), (0, th)]
    coeffs = find_coeffs(src_pts, quad_dst)
    warped = plate.transform((W, H), Image.Transform.PERSPECTIVE, coeffs, Image.Resampling.BICUBIC)

    b_arr = np.asarray(base).astype(np.float32)
    w_arr = np.asarray(warped).astype(np.float32)
    wa = (w_arr[..., 3:4] / 255.0) * opacity
    ink_rgb = w_arr[..., :3]
    mult = (b_arr[..., :3] * (ink_rgb / 255.0)) * 0.62 + ink_rgb * 0.38
    b_arr[..., :3] = b_arr[..., :3] * (1.0 - wa) + mult * wa
    return Image.fromarray(np.clip(b_arr, 0, 255).astype(np.uint8), "RGBA")


def add_paper_grain(im_rgb, amp=5.0, seed=7):
    rng = np.random.default_rng(seed)
    w, h = im_rgb.size
    n = rng.normal(0, 1, (h, w)).astype(np.float32)
    nimg = Image.fromarray(np.clip(n * 28 + 128, 0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.55))
    nf = (np.asarray(nimg).astype(np.float32) - 128.0) / 28.0
    arr = np.asarray(im_rgb.convert("RGB")).astype(np.float32)
    arr = np.clip(arr + nf[..., None] * amp, 0, 255)
    return Image.fromarray(arr.astype(np.uint8), "RGB")


# ============================================================
# 1. FRONT HD PORTRAIT + BAG EASTER EGG CLOSEUP
# ============================================================
print("1. Building moto_outfit_front_hd.png & bag_easter_egg_closeup.png...")
front_raw = Image.open(f"{V3}/moto_outfit_front_v3.png").convert("RGB")
# Upscale 2x to 1728x2304 HD with subtle sharpening + watercolor paper grain
front_hd = front_raw.resize((front_raw.size[0] * 2, front_raw.size[1] * 2), Image.Resampling.LANCZOS)
front_hd = ImageEnhance.Sharpness(front_hd).enhance(1.18)
front_hd = add_paper_grain(front_hd, amp=4.0, seed=12)

# Bag flap quad in 2x coordinates (from grid inspection on 1x: (264,502), (350,535), (334,570), (248,536))
front_quad = [
    (264 * 2, 502 * 2),
    (350 * 2, 535 * 2),
    (334 * 2, 570 * 2),
    (248 * 2, 536 * 2),
]
front_stamped = stamp_bag_text(front_hd, front_quad, opacity=0.84, distressed=True).convert("RGB")
front_stamped.save(f"{OUT}/moto_outfit_front_hd.png", quality=96)

# Tight HD close-up of the messenger bag (900x900)
bag_crop = front_stamped.crop((410, 880, 840, 1310)).resize((900, 900), Image.Resampling.LANCZOS)
bag_crop.save(f"{OUT}/bag_easter_egg_closeup.png", quality=96)


# ============================================================
# 2. SPRITES: DEFRINGE + BAG STAMP + WHEEL SEPARATION + 3-FRAME PUSH
# ============================================================
print("2. Building defringed HD sprites, wheel separation, and 3-frame push cycle...")

# Rider f1 (from v3, already cut out -> apply dark-bg hair defringe + bag stamp)
rider_f1 = Image.open(f"{V3}/rider_moto_v3.png").convert("RGBA")
rider_f1 = defringe_dark_bg(rider_f1, hair_y_max_ratio=0.28)
rider_bag_quad = [(234, 354), (324, 394), (305, 434), (217, 393)]
rider_f1 = stamp_bag_text(rider_f1, rider_bag_quad, opacity=0.76, distressed=True)
rider_f1.save(f"{OUT}/rider_moto_hd.png")

# Rider f2 (cutout from rider_moto_f2_raw.jpg + align to rider_f1 size + defringe + bag stamp)
r2_raw = Image.open(f"{SRC}/rider_moto_f2_raw.jpg").convert("RGB")
r2_cut = crop_tight(defringe_dark_bg(flood_bg_cutout(r2_raw, tol=28), hair_y_max_ratio=0.28), pad=4)
# Scale r2_cut to match rider_f1 height cleanly
r2_s = r2_cut.resize(rider_f1.size, Image.Resampling.LANCZOS)
r2_s = stamp_bag_text(r2_s, rider_bag_quad, opacity=0.76, distressed=True)

# Extract clean circular spoked motorcycle wheel from rider_f1 front wheel
# From grid_rider.png: front wheel outer edge ~ x=725..1030, y=520..824 -> center (877, 672), radius 152
arr_r1 = np.asarray(rider_f1)
h_r, w_r, _ = arr_r1.shape
# Find exact front wheel center & radius from lower-right quadrant opaque pixels
sub = arr_r1[515:834, 720:1043, 3] > 80
ys, xs = np.where(sub)
fx0, fx1 = xs.min() + 720, xs.max() + 720
fy0, fy1 = ys.min() + 515, ys.max() + 515
fcx = (fx0 + fx1) / 2.0
fcy = (fy0 + fy1) / 2.0
fr = max((fx1 - fx0), (fy1 - fy0)) / 2.0
print(f"Front wheel detected: center=({fcx:.1f}, {fcy:.1f}), r={fr:.1f}")

# Create clean circular moto_wheel.png (320x320)
wheel_sz = 320
rad_crop = int(math.ceil(fr)) + 4
w_patch = Image.new("RGBA", (rad_crop * 2, rad_crop * 2), (0, 0, 0, 0))
px0 = int(round(fcx)) - rad_crop
py0 = int(round(fcy)) - rad_crop
w_patch.paste(rider_f1.crop((px0, py0, px0 + rad_crop * 2, py0 + rad_crop * 2)), (0, 0))
# Circular mask so only the tire/spokes/hub remain (trims any fender tip)
wm = np.asarray(w_patch).copy()
yy, xx = np.mgrid[0:wm.shape[0], 0:wm.shape[1]]
dist = np.sqrt((xx - rad_crop) ** 2 + (yy - rad_crop) ** 2)
# Soft circular clip at fr - 1
cmask = np.clip((fr - 1.0 - dist) / 2.5, 0.0, 1.0)
wm[..., 3] = (wm[..., 3].astype(np.float32) * cmask).astype(np.uint8)
wheel_img = Image.fromarray(wm, "RGBA").resize((wheel_sz, wheel_sz), Image.Resampling.LANCZOS)
wheel_img.save(f"{OUT}/moto_wheel.png")

# Build wheel-less body frames (rider_moto_body_f1.png, rider_moto_body_f2.png)
# Rear wheel center from grid_rider.png: x=24..312, y=520..812 -> center ~(168, 666), r~144
def remove_wheels_for_body(sprite_rgba):
    arr = np.asarray(sprite_rgba).copy()
    hh, ww, _ = arr.shape
    yy, xx = np.mgrid[0:hh, 0:ww]
    # Remove lower/outer tire & spokes inside front wheel circle while keeping upper fork/fender (y < 570 and fork strip)
    d_front = np.sqrt((xx - fcx) ** 2 + (yy - fcy) ** 2)
    # Keep front fork tube diagonal line from (785, 520) to (870, 675) and fender above y=555
    fork_dist = np.abs((675 - 520) * (xx - 785) - (870 - 785) * (yy - 520)) / math.hypot(675 - 520, 870 - 785)
    keep_fork = (fork_dist < 18) & (yy < 685) & (xx > 760)
    keep_fender = (yy < 548) & (xx > 710)
    rm_front = (d_front < fr + 2) & (~keep_fork) & (~keep_fender)

    # Rear wheel center ~(168, 668), r~146; keep exhaust pipe (y=650..725, x=55..330) and shock/fender
    rcx, rcy, rr = 168.0, 668.0, 146.0
    d_rear = np.sqrt((xx - rcx) ** 2 + (yy - rcy) ** 2)
    keep_exhaust = (yy > 646) & (yy < 728) & (xx > 52) & (xx < 340)
    keep_rfender = (yy < 546) & (xx < 310)
    rm_rear = (d_rear < rr + 2) & (~keep_exhaust) & (~keep_rfender)

    rm = rm_front | rm_rear
    arr[rm, 3] = 0
    return Image.fromarray(arr, "RGBA")

body_f1 = remove_wheels_for_body(rider_f1)
body_f2 = remove_wheels_for_body(r2_s)
body_f1.save(f"{OUT}/rider_moto_body_f1.png")
body_f2.save(f"{OUT}/rider_moto_body_f2.png")

# 3-frame pusher walk cycle (all normalized to same canvas size 1000x820, bottom-aligned!)
p1_base = defringe_dark_bg(Image.open(f"{V3}/pusher_moto_v3.png").convert("RGBA"), hair_y_max_ratio=0.28)
p2_base = crop_tight(defringe_dark_bg(flood_bg_cutout(Image.open(f"{SRC}/pusher_moto_f2_v2.jpg"), tol=28), hair_y_max_ratio=0.28), pad=4)
p3_base = crop_tight(defringe_dark_bg(flood_bg_cutout(Image.open(f"{SRC}/pusher_moto_f3_v2.jpg"), tol=28), hair_y_max_ratio=0.28), pad=4)

# Stamp subtle bag text on all 3 push frames (aligned proportionally to each frame)
def normalize_push(im, out_path, bag_rel_quad):
    # Scale to height 818 preserving aspect, place centered horizontally & bottom-aligned on 1020x826 canvas
    tw, th = 1020, 826
    scale = 816.0 / im.size[1]
    nw = int(round(im.size[0] * scale))
    nh = 816
    if nw > tw - 8:
        scale = (tw - 8) / im.size[0]
        nw = tw - 8
        nh = int(round(im.size[1] * scale))
    im_s = im.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    ox = (tw - nw) // 2
    oy = th - nh - 2
    canvas.paste(im_s, (ox, oy), im_s)
    quad = [(ox + rx * nw, oy + ry * nh) for rx, ry in bag_rel_quad]
    canvas = stamp_bag_text(canvas, quad, opacity=0.72, distressed=True)
    canvas.save(out_path)
    return canvas

push_bag_rel = [(0.255, 0.422), (0.350, 0.472), (0.328, 0.520), (0.236, 0.470)]
normalize_push(p1_base, f"{OUT}/pusher_moto_f1.png", push_bag_rel)
normalize_push(p2_base, f"{OUT}/pusher_moto_f2.png", push_bag_rel)
normalize_push(p3_base, f"{OUT}/pusher_moto_f3.png", push_bag_rel)


# ============================================================
# 3. SOFT FEATHERED HEADLIGHT GLOW (ZERO HARD CUTOFF!)
# ============================================================
print("3. Building headlight_glow.png...")
gw, gh = 640, 320
yy, xx = np.mgrid[0:gh, 0:gw].astype(np.float32)
# Lamp origin at (56, 160), beam pointing right (+x)
ox, oy = 56.0, 160.0
dx = xx - ox
dy = yy - oy
dist = np.sqrt(dx * dx + dy * dy)
angle = np.arctan2(dy, dx)

# Smooth conical beam: half-angle ~24 deg, fades smoothly to 0 well before x=640 (by dist=520)
ang_falloff = np.exp(- (angle / 0.34) ** 2) * (dx > -18)
rad_falloff = np.clip(1.0 - (dist / 510.0), 0.0, 1.0) ** 2.1
# Smooth onset near lamp
onset = np.clip((dx + 16.0) / 30.0, 0.0, 1.0)
cone = ang_falloff * rad_falloff * onset

# Warm core halo around lamp bulb
bulb = np.exp(- (dist / 42.0) ** 2) * 0.92
intensity = np.clip(cone * 0.85 + bulb, 0.0, 1.0)

# Edge safety envelope so alpha is strictly 0 on all 4 borders
env_x = np.clip(np.minimum(xx / 24.0, (gw - 1 - xx) / 48.0), 0.0, 1.0)
env_y = np.clip(np.minimum(yy / 28.0, (gh - 1 - yy) / 28.0), 0.0, 1.0)
intensity *= env_x * env_y

# Warm golden-cream watercolor light color (hotter pale cream near bulb, amber-gold further out)
t_col = np.clip(dist / 360.0, 0.0, 1.0)
r_ch = 255.0
g_ch = 246.0 * (1.0 - t_col) + 210.0 * t_col
b_ch = 216.0 * (1.0 - t_col) + 128.0 * t_col
a_ch = np.clip(intensity * 235.0, 0.0, 235.0)
glow_arr = np.stack([np.full_like(a_ch, r_ch), g_ch, b_ch, a_ch], axis=-1).astype(np.uint8)
Image.fromarray(glow_arr, "RGBA").save(f"{OUT}/headlight_glow.png")


# ============================================================
# 4. 1080P BACKDROPS + 1920PX TILEABLE ROAD STRIPS + RAIN OVERLAY + 3 PUDDLES
# ============================================================
print("4. Building 1080p backdrops, tileable road strips, rain overlay, and 3 puddles...")
for kind, src_path in [
    ("morning", f"{V2}/backdrop_hunan_jiangxi_morning.jpg"),
    ("rain", f"{SRC}/backdrop_rain_raw.jpg"),
    ("dusk", f"{V2}/backdrop_hunan_jiangxi_dusk.jpg"),
]:
    bg = Image.open(src_path).convert("RGB").resize((1920, 1080), Image.Resampling.LANCZOS)
    bg = ImageEnhance.Sharpness(bg).enhance(1.12)
    bg = add_paper_grain(bg, amp=4.5, seed=20 + len(kind))
    bg.save(f"{OUT}/backdrop_{kind}_1080p.jpg", quality=94)


def make_seamless_road_1920(im_rgba, top_crop, bot_crop, target_h=340):
    """Crop away top empty space & bottom white feather, extend solid bottom, make horizontally seamlessly tileable at 1920px wide."""
    arr = np.asarray(im_rgba.convert("RGBA")).astype(np.float32)
    arr = arr[top_crop:bot_crop]
    h, w, _ = arr.shape
    # Ensure lower road & gravel shoulder are 100% opaque (zero white feather!)
    solid_y = int(h * 0.72)
    for y in range(solid_y, h):
        t = (y - solid_y) / max(1, h - solid_y)
        src_row = arr[solid_y - 6]
        # Darken slightly toward bottom edge & force opaque
        arr[y, :, :3] = arr[y, :, :3] * (1.0 - 0.14 * t) + src_row[:, :3] * (0.14 * t)
        arr[y, :, 3] = 255.0
    # Resize to 1920 x target_h
    road = Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGBA").resize((1920, target_h), Image.Resampling.LANCZOS)
    # Seamless horizontal wrap: cross-fade a 160px seam
    ra = np.asarray(road).astype(np.float32)
    seam = 160
    # Shift by half width, blend center seam, shift back -> left & right edges match identically!
    shifted = np.roll(ra, 960, axis=1)
    # Blend across x=960-seam//2 .. 960+seam//2 with original shifted-opposite
    alpha_blend = np.linspace(0.0, 1.0, seam, dtype=np.float32)[None, :, None]
    left_slice = ra[:, :seam, :]
    right_slice = ra[:, -seam:, :]
    blended = right_slice * (1.0 - alpha_blend) + left_slice * alpha_blend
    # Replace seam at edges so x=0 matches x=1919 smoothly
    out = ra.copy()
    half = seam // 2
    out[:, :half, :] = blended[:, half:, :]
    out[:, -half:, :] = blended[:, :half, :]
    return Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), "RGBA")


# Morning & dusk roads from v2
road_m = make_seamless_road_1920(Image.open(f"{V2}/road_strip_morning_v2.png"), 76, 436, target_h=340)
road_m.save(f"{OUT}/road_strip_morning_1080p.png")

road_d = make_seamless_road_1920(Image.open(f"{V2}/road_strip_dusk_v2.png"), 76, 436, target_h=340)
road_d.save(f"{OUT}/road_strip_dusk_1080p.png")

# Rain road: cut white top from road_strip_rain_raw.jpg (1280x720)
rain_road_raw = Image.open(f"{SRC}/road_strip_rain_raw.jpg").convert("RGB")
rr_cut = flood_bg_cutout(rain_road_raw, tol=24)
# Inspect vertical non-white band of rain road: grass starts around y=165, bottom fade starts ~585
road_r = make_seamless_road_1920(rr_cut, 155, 605, target_h=340)
road_r.save(f"{OUT}/road_strip_rain_1080p.png")

# Rain overlay (1920x1080 transparent slanted delicate watercolor rain streaks)
rain_ov = Image.new("RGBA", (1920, 1080), (0, 0, 0, 0))
rd = ImageDraw.Draw(rain_ov)
rng = np.random.default_rng(42)
for i in range(420):
    x = int(rng.integers(-60, 1980))
    y = int(rng.integers(-60, 1080))
    length = int(rng.integers(32, 96))
    dx = -int(length * 0.22)
    alpha = int(rng.integers(26, 78))
    wdt = 1 if i % 4 != 0 else 2
    rd.line((x, y, x + dx, y + length), fill=(214, 224, 232, alpha), width=wdt)
rain_ov = rain_ov.filter(ImageFilter.GaussianBlur(0.55))
rain_ov.save(f"{OUT}/rain_overlay.png")

# 3 Time-of-day puddles
puddle_base = Image.open(f"{V1}/puddle_watercolor.png").convert("RGBA").resize((420, 140), Image.Resampling.LANCZOS)
pa_base = np.asarray(puddle_base).astype(np.float32)

# Morning puddle: soft pale blue-white sky reflection
pm = pa_base.copy()
pm[..., 0] = np.clip(pm[..., 0] * 0.96 + 8, 0, 255)
pm[..., 1] = np.clip(pm[..., 1] * 1.00 + 10, 0, 255)
pm[..., 2] = np.clip(pm[..., 2] * 1.08 + 16, 0, 255)
Image.fromarray(pm.astype(np.uint8), "RGBA").save(f"{OUT}/puddle_morning.png")

# Dusk puddle: warm amber-violet sunset reflection (NO cold blue!)
pd = pa_base.copy()
lum_p = pd[..., :3].mean(axis=2, keepdims=True) / 255.0
# Map pale sky reflection to warm sunset amber-peach & muted violet edge
pd[..., 0] = np.clip(lum_p[..., 0] * 242.0 + 16.0, 0, 255)
pd[..., 1] = np.clip(lum_p[..., 0] * 158.0 + 10.0, 0, 255)
pd[..., 2] = np.clip(lum_p[..., 0] * 124.0 + 18.0, 0, 255)
Image.fromarray(pd.astype(np.uint8), "RGBA").save(f"{OUT}/puddle_dusk.png")

# Rain puddle: cool wet slate with concentric raindrop ripples
pr = pa_base.copy()
pr[..., 0] = np.clip(pr[..., 0] * 0.72 + 10, 0, 255)
pr[..., 1] = np.clip(pr[..., 1] * 0.80 + 14, 0, 255)
pr[..., 2] = np.clip(pr[..., 2] * 0.90 + 20, 0, 255)
puddle_r_img = Image.fromarray(pr.astype(np.uint8), "RGBA")
rdraw = ImageDraw.Draw(puddle_r_img)
for cx, cy, rx, ry in [(135, 68, 28, 9), (135, 68, 52, 16), (275, 76, 22, 7), (275, 76, 40, 12), (205, 52, 16, 5)]:
    rdraw.ellipse((cx - rx, cy - ry, cx + rx, cy + ry), outline=(220, 232, 240, 130), width=2)
puddle_r_img = puddle_r_img.filter(ImageFilter.GaussianBlur(0.4))
# Mask ripples to puddle alpha
pr_fin = np.asarray(puddle_r_img).copy()
pr_fin[..., 3] = np.minimum(pr_fin[..., 3], pa_base[..., 3].astype(np.uint8))
Image.fromarray(pr_fin, "RGBA").save(f"{OUT}/puddle_rain.png")


# ============================================================
# 5. THREE PERSPECTIVE '临江' SIGNS (68km / 35km / 12km) + GRASS BASE
# ============================================================
print("5. Building 3 perspective 临江 distance signs (68km, 35km, 12km)...")

def build_linjiang_sign(km_text, out_path):
    # Clean watercolor green highway sign with slight natural roadside perspective + grass tufts at base
    sw, sh = 360, 720
    canvas = Image.new("RGBA", (sw, sh), (0, 0, 0, 0))
    d = ImageDraw.Draw(canvas)

    # Two slightly weathered galvanized steel posts with subtle perspective offset
    # Left post slightly taller/closer, right post slightly receded
    d.rectangle((108, 250, 124, 678), fill=(138, 142, 138, 255), outline=(72, 74, 70, 230), width=2)
    d.rectangle((236, 258, 250, 674), fill=(126, 130, 126, 255), outline=(68, 70, 66, 230), width=2)
    # Subtle highlight on posts
    d.line((112, 254, 112, 674), fill=(178, 182, 176, 180), width=2)
    d.line((240, 262, 240, 670), fill=(166, 170, 164, 180), width=2)

    # Render flat sign board first at high resolution, then perspective-warp slightly for roadside angle
    bw, bh = 360, 440
    board = Image.new("RGBA", (bw, bh), (0, 0, 0, 0))
    bd = ImageDraw.Draw(board)
    # Muted Chinese highway watercolor teal-green
    bd.rounded_rectangle((10, 10, bw - 10, bh - 10), radius=24, fill=(58, 108, 96, 255), outline=(42, 78, 68, 255), width=4)
    bd.rounded_rectangle((24, 24, bw - 24, bh - 24), radius=16, outline=(236, 232, 218, 235), width=6)

    # Subtle watercolor wash variation on board
    rng = np.random.default_rng(int(km_text.split()[0]))
    ba = np.asarray(board).astype(np.float32)
    yy, xx = np.mgrid[0:bh, 0:bw]
    wash = np.sin(xx * 0.03) * np.cos(yy * 0.025) * 8.0 + rng.normal(0, 4.5, (bh, bw))
    inside = ba[..., 3] > 200
    for c in range(3):
        ba[..., c] = np.where(inside, np.clip(ba[..., c] + wash, 0, 255), ba[..., c])
    board = Image.fromarray(ba.astype(np.uint8), "RGBA")
    bd = ImageDraw.Draw(board)

    # Crisp Noto Sans CJK text: 前方 / 临江 / XX km
    f_top = ImageFont.truetype(FONT_CJK, 44)
    f_city = ImageFont.truetype(FONT_CJK_B, 96)
    f_km = ImageFont.truetype(FONT_CJK_B, 56)
    cream = (244, 240, 228, 245)

    for txt, fnt, ty in [("前方", f_top, 56), ("临江", f_city, 140), (km_text, f_km, 304)]:
        bb = bd.textbbox((0, 0), txt, font=fnt)
        tw_t = bb[2] - bb[0]
        bd.text(((bw - tw_t) // 2, ty), txt, font=fnt, fill=cream)

    # Divider line above km
    bd.line((68, 286, bw - 68, 286), fill=(236, 232, 218, 170), width=3)

    # Perspective warp board onto canvas (slight right-receding roadside angle)
    dst_pts = [(56, 36), (300, 50), (294, 344), (58, 356)]
    src_pts = [(0, 0), (bw, 0), (bw, bh), (0, bh)]
    coeffs = find_coeffs(src_pts, dst_pts)
    warped = board.transform((sw, sh), Image.Transform.PERSPECTIVE, coeffs, Image.Resampling.BICUBIC)
    canvas.alpha_composite(warped)

    # Hand-painted watercolor grass tufts overlapping the base of the two poles so it looks planted in earth!
    grass = Image.new("RGBA", (sw, sh), (0, 0, 0, 0))
    gd = ImageDraw.Draw(grass)
    rng_g = np.random.default_rng(100 + int(km_text.split()[0]))
    # Soft earthen dirt patch
    gd.ellipse((70, 658, 290, 694), fill=(96, 86, 68, 165))
    for i in range(42):
        gx = int(rng_g.integers(76, 284))
        gh_b = int(rng_g.integers(24, 62))
        lean = int(rng_g.integers(-22, 22))
        col = (
            int(rng_g.integers(88, 128)),
            int(rng_g.integers(96, 130)),
            int(rng_g.integers(64, 92)),
            int(rng_g.integers(180, 240)),
        )
        pts = [(gx + lean * (t ** 1.3), 678 - gh_b * t) for t in np.linspace(0, 1, 6)]
        gd.line(pts, fill=col, width=int(rng_g.integers(2, 4)), joint="curve")
    grass = grass.filter(ImageFilter.GaussianBlur(0.5))
    canvas.alpha_composite(grass)

    crop_tight(canvas, pad=6).save(out_path)


build_linjiang_sign("68 km", f"{OUT}/sign_linjiang_68km.png")
build_linjiang_sign("35 km", f"{OUT}/sign_linjiang_35km.png")
build_linjiang_sign("12 km", f"{OUT}/sign_linjiang_12km.png")


# ============================================================
# 6. ROADSIDE PROPS: SHOP & MILESTONE (S211 / 99)
# ============================================================
print("6. Building prop_roadside_shop.png & prop_milestone.png...")
shop_cut = crop_tight(defringe_dark_bg(flood_bg_cutout(Image.open(f"{SRC}/prop_roadside_shop_raw.jpg"), tol=26), hair_y_max_ratio=0.15), pad=6)
shop_cut.save(f"{OUT}/prop_roadside_shop.png")

ms_cut = crop_tight(defringe_dark_bg(flood_bg_cutout(Image.open(f"{SRC}/prop_milestone_raw.jpg"), tol=26), hair_y_max_ratio=0.10), pad=6)
# Stamp crisp weathered 'S211' / '99' onto the stone milestone face
mw, mh = ms_cut.size
ms_plate = Image.new("RGBA", (mw, mh), (0, 0, 0, 0))
md = ImageDraw.Draw(ms_plate)
f_ms1 = ImageFont.truetype(FONT_STAMP_1, int(mw * 0.13))
f_ms2 = ImageFont.truetype(FONT_STAMP_1, int(mw * 0.22))
# Stone face is centered around x=0.54*mw (because left shaded bevel is visible)
cx_ms = int(mw * 0.54)
for txt, fnt, ty, col in [
    ("S211", f_ms1, int(mh * 0.27), (156, 52, 46, 225)),
    ("99", f_ms2, int(mh * 0.44), (44, 42, 40, 225)),
]:
    bb = md.textbbox((0, 0), txt, font=fnt)
    tw_m = bb[2] - bb[0]
    md.text((cx_ms - tw_m // 2, ty), txt, font=fnt, fill=col)

# Slight multiply blend so stone texture shows through
ms_arr = np.asarray(ms_cut).astype(np.float32)
mp_arr = np.asarray(ms_plate).astype(np.float32)
ma = (mp_arr[..., 3:4] / 255.0) * 0.85
ms_arr[..., :3] = ms_arr[..., :3] * (1.0 - ma) + (ms_arr[..., :3] * (mp_arr[..., :3] / 255.0) * 0.55 + mp_arr[..., :3] * 0.45) * ma
Image.fromarray(np.clip(ms_arr, 0, 255).astype(np.uint8), "RGBA").save(f"{OUT}/prop_milestone.png")

print("ALL BASE ASSETS BUILT SUCCESSFULLY!")
