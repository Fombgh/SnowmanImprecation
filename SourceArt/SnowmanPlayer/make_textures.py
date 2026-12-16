# Procedural, tileable textures for the snowman player (256x256, + normal maps for snow and knit).
# Usage: python3 make_textures.py <out_dir>
import sys, os
import numpy as np
from PIL import Image

out = sys.argv[1]; os.makedirs(out, exist_ok=True)
N = 256
rng = np.random.default_rng(7)

def tile_noise(size, cells, seed):
    """Tileable value noise: random grid on a torus, bicubic-ish (smoothstep) upsampled."""
    r = np.random.default_rng(seed).random((cells, cells))
    x = np.arange(size) * cells / size
    i0 = np.floor(x).astype(int); f = x - i0; i1 = (i0 + 1) % cells
    f = f * f * (3 - 2 * f)
    a = r[i0][:, i0]; b = r[i0][:, i1]; c = r[i1][:, i0]; d = r[i1][:, i1]
    fx = f[None, :]; fy = f[:, None]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy

def fbm(size, seed, octaves=(4, 8, 16, 32, 64), gains=(0.45, 0.25, 0.15, 0.1, 0.05)):
    acc = np.zeros((size, size))
    for k, (c, g) in enumerate(zip(octaves, gains)):
        acc += tile_noise(size, c, seed + k) * g
    return acc / sum(gains)

def save_rgb(name, arr):
    Image.fromarray(np.clip(arr * 255, 0, 255).astype(np.uint8), "RGB").save(os.path.join(out, name))

def normal_from_height(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * strength
    n = np.dstack([-dx, dy, np.ones_like(h)])   # OpenGL style (Blender); Unity flips nothing for Blender FBX imports
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    return n * 0.5 + 0.5

def tint(base, var, h):
    return np.asarray(base)[None, None, :] + (h[..., None] - 0.5) * np.asarray(var)[None, None, :]

# ---- packed snow: soft cool lumps, darker crumbs, a few sparkles
h = fbm(N, 1)
crumbs = (tile_noise(N, 64, 50) > 0.86) * 0.25
snow = tint((0.90, 0.93, 0.98), (0.16, 0.14, 0.10), h) - crumbs[..., None] * np.array([0.18, 0.15, 0.10])
spark = rng.random((N, N)) > 0.9965
snow[spark] = (1.0, 1.0, 1.0)
save_rgb("T_Snow.png", snow)
save_rgb("T_Snow_Normal.png", normal_from_height(h * 0.9 + crumbs * 0.25, 4.0))

# ---- knit: rows of V stitches (8 columns x 10 rows per tile)
def knit_height():
    y, x = np.mgrid[0:N, 0:N] / N
    cols, rows = 10, 14
    u = (x * cols) % 1.0; v = (y * rows) % 1.0
    # each stitch = two slanted loops forming a V
    left = np.abs((u * 2 - 0.5) - (v - 0.5) * 0.9)
    right = np.abs((u * 2 - 1.5) + (v - 0.5) * 0.9)
    loop = np.minimum(np.where(u < 0.5, left, 99), np.where(u >= 0.5, right, 99))
    hh = np.clip(1 - loop / 0.42, 0, 1) ** 0.6
    hh *= np.sin(v * np.pi) ** 0.6                      # gap between rows of stitches
    hh *= np.clip(np.abs(u - 0.5) * 10, 0.35, 1)        # groove down the middle of each V
    hh = np.flipud(hh)
    fuzz = fbm(N, 9, (32, 64, 128), (0.5, 0.3, 0.2))
    return hh * 0.85 + fuzz * 0.15

kh = knit_height()
for name, base, var in (("T_Knit_Red.png", (0.60, 0.06, 0.07), (0.45, 0.10, 0.08)),
                        ("T_Knit_White.png", (0.90, 0.90, 0.92), (0.35, 0.33, 0.30))):
    save_rgb(name, np.clip(tint(base, var, kh), 0, 1))
save_rgb("T_Knit_Normal.png", normal_from_height(kh, 3.0))

# ---- bark: vertical streaks + knots (v runs along the stick)
streak = tile_noise(N, 32, 70)[:, :1].repeat(N, 1).T * 0.6 + fbm(N, 71) * 0.4
bark = tint((0.27, 0.15, 0.07), (0.22, 0.13, 0.07), streak)
save_rgb("T_Bark.png", bark)

# ---- felt hat: very fine fuzz
felt = fbm(N, 80, (16, 64, 128), (0.3, 0.4, 0.3))
save_rgb("T_Felt.png", tint((0.06, 0.06, 0.07), (0.08, 0.08, 0.09), felt))

# ---- coal: dark, glinty
coal = fbm(N, 90, (8, 32, 64), (0.4, 0.4, 0.2))
c = tint((0.05, 0.05, 0.055), (0.10, 0.10, 0.11), coal)
c[rng.random((N, N)) > 0.995] = (0.35, 0.35, 0.38)
save_rgb("T_Coal.png", c)

# ---- carrot: orange with ring grooves
y = np.mgrid[0:N, 0:N][0] / N
rings = (np.sin(y * np.pi * 2 * 9) * 0.5 + 0.5) ** 6
car = tint((0.92, 0.38, 0.06), (0.15, 0.10, 0.05), fbm(N, 100)) - rings[..., None] * np.array([0.25, 0.14, 0.03])
save_rgb("T_Carrot.png", np.clip(car, 0, 1))
print("textures in", out)
