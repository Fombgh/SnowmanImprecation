"""Painted in code: the cloak (white, black trim along the front edges and a band of little top hats at the hem)
and the lining (a night sky full of stars and open eyes; used as emission)."""
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

def _hat(d, cx, cy, s, fill):
    d.rectangle([cx - .32 * s, cy - s, cx + .32 * s, cy], fill=fill)                 # crown
    d.ellipse([cx - .62 * s, cy - .14 * s, cx + .62 * s, cy + .14 * s], fill=fill)    # brim

def cloak_texture(w, h):
    """u = around the cloak (0 = his right front edge, 1 = his left), v = down from the collar; top row = v 0"""
    im = Image.new('RGB', (w, h), (236, 236, 232)); d = ImageDraw.Draw(im)
    k = w / 2048
    for x0 in (int(14 * k), w - int(14 * k)):                                         # trim along the opening
        d.rectangle([x0 - 5 * k, 0, x0 + 5 * k, h], fill=(16, 16, 18))
        d.rectangle([x0 - 1.5 * k + (24 * k if x0 < w / 2 else -24 * k), 0, x0 + 1.5 * k + (24 * k if x0 < w / 2 else -24 * k), h], fill=(16, 16, 18))
    y1, y2 = int(h * .895), int(h * .955)                                             # hem band
    for y in (y1, y2):
        d.rectangle([0, y - 3 * k, w, y + 3 * k], fill=(16, 16, 18))
    d.rectangle([0, y1 - 14 * k, w, y1 - 12 * k], fill=(16, 16, 18))
    n = 46
    for i in range(n):
        cx = (i + .5) * w / n; cy = (y1 + y2) / 2 + 13 * k
        if i % 2: _hat(d, cx, cy, 26 * k, (16, 16, 18))
        else:                                                                          # little eye between the hats
            d.ellipse([cx - 16 * k, cy - 20 * k, cx + 16 * k, cy - 6 * k], outline=(16, 16, 18), width=max(1, int(3 * k)))
            d.ellipse([cx - 4 * k, cy - 17 * k, cx + 4 * k, cy - 9 * k], fill=(16, 16, 18))
    # his sigil between the shoulder blades: a top hat over an open eye, in a ring of rays
    cx, cy, R = w * .5, h * .15, w * .045
    ink = (16, 16, 18)
    for r, wd in ((R, 7), (R * .86, 3)):
        d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=ink, width=int(wd * k))
    for i in range(16):
        t = np.pi * 2 * i / 16; r1, r2 = R * 1.08, R * (1.4 if i % 2 == 0 else 1.22)
        d.line([cx + r1 * np.cos(t), cy + r1 * np.sin(t), cx + r2 * np.cos(t), cy + r2 * np.sin(t)], fill=ink, width=int(6 * k))
    _hat(d, cx, cy - R * .02, R * .62, ink)
    d.ellipse([cx - R * .5, cy + R * .12, cx + R * .5, cy + R * .48], outline=ink, width=int(6 * k))
    d.ellipse([cx - R * .12, cy + R * .18, cx + R * .12, cy + R * .42], fill=ink)
    im = im.filter(ImageFilter.GaussianBlur(.6 * k))
    a = np.asarray(im, np.float32) / 255
    rng = np.random.default_rng(3)                                                    # faint woven grain
    a *= 1 - .035 * rng.random((h, w, 1)).astype(np.float32)
    return (a ** 2.2).astype(np.float32)                                              # to linear

def lining_texture(w, h):
    rng = np.random.default_rng(11)
    im = Image.new('RGB', (w, h), (0, 0, 0)); d = ImageDraw.Draw(im)
    k = w / 1024
    for _ in range(int(2600 * k * k)):                                                # stars
        x, y = rng.random() * w, rng.random() * h; r = rng.choice([.5, .7, 1, 1.6], p=[.5, .3, .15, .05]) * k
        c = int(90 + 165 * rng.random() ** 2); d.ellipse([x - r, y - r, x + r, y + r], fill=(c, c, int(c * .95)))
    for _ in range(int(36 * k * k)):                                                  # eyes, watching
        x, y = rng.random() * w, (.08 + .84 * rng.random()) * h; s = (9 + 9 * rng.random()) * k
        d.ellipse([x - s, y - s * .42, x + s, y + s * .42], outline=(255, 250, 235), width=max(1, int(1.6 * k)))
        d.ellipse([x - s * .25, y - s * .25, x + s * .25, y + s * .25], fill=(255, 250, 235))
    im = im.filter(ImageFilter.GaussianBlur(.5 * k))
    return ((np.asarray(im, np.float32) / 255) ** 2.2).astype(np.float32)
