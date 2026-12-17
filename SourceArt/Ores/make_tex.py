# Seamless ore-host rock texture (grey-brown, lighter than T_MineRock so the ore reads) + normal map.
import numpy as np, sys
from PIL import Image
out = sys.argv[1]
def fbm(n, seed, octaves=6):
    rng = np.random.default_rng(seed); acc = np.zeros((n, n)); amp = 1.0; tot = 0
    for o in range(octaves):
        f = 4 * 2 ** o
        g = rng.standard_normal((f, f))
        # periodic bicubic-ish upsample via FFT zero padding keeps it tileable
        G = np.fft.fft2(g); P = np.zeros((n, n), complex)
        h = f // 2
        P[:h, :h] = G[:h, :h]; P[:h, -h:] = G[:h, -h:]; P[-h:, :h] = G[-h:, :h]; P[-h:, -h:] = G[-h:, -h:]
        up = np.real(np.fft.ifft2(P)); up /= up.std() + 1e-9
        acc += amp * up; tot += amp; amp *= 0.72
    acc /= tot; return (acc - acc.min()) / (acc.max() - acc.min())
for n, tag in ((512, "PCVR"), (256, "Quest")):
    a = fbm(n, 3, 7 if n>256 else 6); b = fbm(n, 11, 4); c = fbm(n, 29, 3)
    cracks = np.clip(1 - np.abs(b - 0.5) * 14, 0, 1) ** 2
    rr = np.random.default_rng(5); speck = (rr.random((n, n)) > 0.985) * 0.2 + (rr.random((n, n)) - 0.5) * 0.08
    v = 0.30 + 0.32 * a - 0.18 * cracks + speck
    tint = np.stack([v * (1.0 + 0.10 * c), v * (0.96 + 0.04 * c), v * 0.90], -1)
    Image.fromarray((np.clip(tint, 0, 1) * 255).astype(np.uint8)).save(f"{out}/T_OreRock_{tag}.jpg", quality=90)
    if tag == "PCVR":
        h = a * 0.8 - cracks * 0.5
        dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 6; dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 6
        nz = 1 / np.sqrt(dx * dx + dy * dy + 1)
        nm = np.stack([-dx * nz, dy * nz, nz], -1) * 0.5 + 0.5
        Image.fromarray((nm * 255).astype(np.uint8)).save(f"{out}/T_OreRock_Normal.jpg", quality=92)
print("ok")
