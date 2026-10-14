"""Story card texture: dark walnut panel in a brass frame with corner flourishes."""
import math, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

W, H = 1440, 640
rng = np.random.default_rng(7)

def smooth_noise(h, w, scale, seed):
    r = np.random.default_rng(seed)
    small = r.random((h // scale + 2, w // scale + 2))
    img = Image.fromarray((small * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC)
    return np.asarray(img, np.float32) / 255.0

# --- wood: long horizontal grain, warped by low-frequency noise ---------------
y, x = np.mgrid[0:H, 0:W].astype(np.float32)
warp = smooth_noise(H, W, 220, 1) * 22 + smooth_noise(H, W, 60, 2) * 4
rings = np.sin((y + warp) * 0.19 + smooth_noise(H, W, 300, 3) * 6)
fine = smooth_noise(H, W, 3, 4)
streak = smooth_noise(H, W // 24, 1, 5)  # stretched fibres
streak = np.asarray(Image.fromarray((streak * 255).astype(np.uint8)).resize((W, H), Image.BICUBIC), np.float32) / 255
t = 0.5 + 0.13 * rings + 0.10 * (fine - 0.5) + 0.38 * (streak - 0.5)
t = np.clip(t, 0, 1)[..., None]
dark = np.array([38, 21, 11], np.float32)
light = np.array([104, 60, 30], np.float32)
wood = dark + (light - dark) * t
# vignette so the text area glows a touch warmer than the edges
vx = (x / W - 0.5) * 2; vy = (y / H - 0.5) * 2
vig = np.clip(1 - 0.35 * (vx ** 2 + vy ** 2), 0.55, 1)[..., None]
wood = wood * vig
img = Image.fromarray(np.clip(wood, 0, 255).astype(np.uint8), "RGB").convert("RGBA")

# --- brass ---------------------------------------------------------------------
def brass_layer(mask):
    """Fill a mask with brushed brass: vertical gradient + highlight + bevel shading."""
    m = np.asarray(mask, np.float32) / 255
    g = 0.5 + 0.5 * np.cos((y / H) * math.pi * 2.2 + 0.6)
    base_dark = np.array([110, 74, 26], np.float32)
    base_light = np.array([236, 196, 110], np.float32)
    col = base_dark + (base_light - base_dark) * (0.35 + 0.65 * g)[..., None]
    col += (smooth_noise(H, W, 2, 9)[..., None] - 0.5) * 18   # brushing
    # bevel: emboss the mask itself
    em = mask.filter(ImageFilter.GaussianBlur(2.2))
    e = np.asarray(em, np.float32) / 255
    gy, gx = np.gradient(e)
    shade = np.clip(1 + (-gx - gy) * 9, 0.45, 1.6)[..., None]
    col = np.clip(col * shade, 0, 255)
    rgba = np.dstack([col, m * 255]).astype(np.uint8)
    return Image.fromarray(rgba, "RGBA")

mask = Image.new("L", (W, H), 0)
d = ImageDraw.Draw(mask)
# outer and inner frame bands
d.rounded_rectangle([6, 6, W - 7, H - 7], radius=34, outline=255, width=20)
d.rounded_rectangle([46, 46, W - 47, H - 47], radius=20, outline=255, width=5)

def scroll(cx, cy, sx, sy):
    """One corner flourish, mirrored by (sx, sy): two spirals and a leaf."""
    def spiral(x0, y0, r0, turns, w, direction):
        pts = []
        for i in range(160):
            a = i / 159 * turns * 2 * math.pi
            r = r0 * (1 - i / 175)
            pts.append((x0 + sx * r * math.cos(a * direction), y0 + sy * r * math.sin(a * direction)))
        d.line(pts, fill=255, width=w, joint="curve")
    spiral(cx + sx * 92, cy + sy * 30, 26, 1.3, 7, 1)
    spiral(cx + sx * 30, cy + sy * 92, 26, 1.3, 7, -1)
    d.line([(cx + sx * 56, cy + sy * 10), (cx + sx * 150, cy + sy * 10)], fill=255, width=7)
    d.line([(cx + sx * 10, cy + sy * 56), (cx + sx * 10, cy + sy * 150)], fill=255, width=7)
    # leaf pointing into the card
    lx, ly = cx + sx * 60, cy + sy * 60
    leaf = [(lx, ly), (lx + sx * 34, ly + sy * 10), (lx + sx * 52, ly + sy * 52),
            (lx + sx * 10, ly + sy * 34)]
    d.polygon(leaf, fill=255)
    d.ellipse([cx - 22, cy - 22, cx + 22, cy + 22], fill=255)

for (cx, cy, sx, sy) in [(30, 30, 1, 1), (W - 31, 30, -1, 1), (30, H - 31, 1, -1), (W - 31, H - 31, -1, -1)]:
    scroll(cx, cy, sx, sy)

# centre crest on the top band: a small diamond with side swashes
mx = W // 2
d.polygon([(mx, 0), (mx + 26, 26), (mx, 52), (mx - 26, 26)], fill=255)
for s in (-1, 1):
    pts = [(mx + s * (30 + i * 2.2), 26 - 10 * math.sin(i / 60 * math.pi)) for i in range(61)]
    d.line(pts, fill=255, width=6)

# rivets along the long edges
for i in range(1, 9):
    for yy in (26, H - 27):
        rx = W * i / 9
        if abs(rx - mx) < 70: continue
        d.ellipse([rx - 7, yy - 7, rx + 7, yy + 7], fill=255)

brass = brass_layer(mask)
# drop shadow of the brass onto the wood
shadow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
sh_mask = mask.filter(ImageFilter.GaussianBlur(6))
shadow.putalpha(sh_mask.point(lambda v: int(v * 0.7)))
img = Image.alpha_composite(img, Image.new("RGBA", (W, H), (0, 0, 0, 0)).copy())
img.paste(Image.new("RGBA", (W, H), (0, 0, 0, 255)), (5, 6), shadow)
img = Image.alpha_composite(img, brass)

# rounded silhouette: transparent outside the outer frame
sil = Image.new("L", (W, H), 0)
ImageDraw.Draw(sil).rounded_rectangle([0, 0, W - 1, H - 1], radius=40, fill=255)
img.putalpha(sil)
img.save(sys.argv[1])
print("ok", img.size)
