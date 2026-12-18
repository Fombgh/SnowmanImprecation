"""Snowman Imprection - ore mining sounds (procedural, free to ship).

Each ore sounds different when the pickaxe hits it:
  Carbon: dull crumbly crunch (coal), Iron: heavy dull metal clank, Gold: warm lower bell ring.
Plus a break sound per ore and a pickup blip. Uses the helpers in make_sounds.py.
Run:  python3 make_ore_sounds.py <output folder>
"""
import sys
import numpy as np
import make_sounds as ms
from make_sounds import t_, bp, lp, hp, peak, fade, norm, save, SR

rng = np.random.default_rng(1234)
def noise(sec): return rng.standard_normal(int(sec * SR))

def ring(tt, partials, decay):
    x = np.zeros_like(tt)
    for f, a, d in partials:
        f = f * rng.uniform(0.985, 1.015)
        x += a * np.sin(2 * np.pi * f * tt + rng.uniform(0, 6.28)) * np.exp(-tt / (decay * d))
    return x

def strike(sec, lo=300, cut=6000):
    tt = t_(sec)
    return lp(noise(sec), lo) * np.exp(-tt / 0.012), hp(noise(sec), 2000) * np.exp(-tt / 0.004)

def carbon_hit(i):
    sec = 0.35; tt = t_(sec)
    thud, click = strike(sec)
    crunch = bp(noise(sec), 900, 5000) * np.exp(-tt / 0.06) * ((rng.random(len(tt)) < 0.18) * 1.0 + 0.1)
    bits = np.zeros_like(tt)                      # little coal crumbs falling
    for _ in range(6):
        k = int(rng.uniform(0.03, 0.25) * SR); n = int(0.01 * SR)
        bits[k:k + n] += bp(noise(0.01), 1500, 4500)[:len(bits[k:k + n])] * rng.uniform(0.2, 0.6)
    x = norm(thud) + 0.5 * norm(click) + 0.7 * norm(crunch) + 0.35 * norm(bits)
    save(f"Ore_Carbon_Hit{i}", fade(x, 0.0005, 0.05), 0.85)

def iron_hit(i):
    sec = 0.7; tt = t_(sec)
    thud, click = strike(sec)
    base = 1150 + 90 * i
    tone = ring(tt, [(base, 1, 1), (base * 1.41, 0.7, 0.6), (base * 2.13, 0.45, 0.4), (base * 3.3, 0.2, 0.25)], 0.11)
    x = 0.7 * norm(thud) + 0.6 * norm(click) + 0.8 * norm(lp(tone, 4000))
    save(f"Ore_Iron_Hit{i}", fade(x, 0.0005, 0.08), 0.8)

def gold_hit(i):
    sec = 0.9; tt = t_(sec)
    thud, click = strike(sec)
    base = 820 + 60 * i
    tone = ring(tt, [(base, 1, 1), (base * 2.01, 0.5, 0.8), (base * 2.76, 0.35, 0.6), (base * 4.1, 0.15, 0.4)], 0.32)
    tone = lp(tone, 4500)                        # gold is soft: warmer, no bright top
    x = 0.6 * norm(thud) + 0.3 * norm(click) + norm(tone)
    save(f"Ore_Gold_Hit{i}", fade(x, 0.0005, 0.1), 0.8)

def rumble(sec):
    tt = t_(sec)
    r = lp(noise(sec), 180) * np.exp(-tt / 0.25)
    grit = bp(noise(sec), 700, 4000) * np.exp(-tt / 0.18)
    rocks = np.zeros_like(tt)
    for _ in range(14):
        k = int(rng.uniform(0.0, sec * 0.7) * SR); n = int(0.03 * SR)
        rocks[k:k + n] += (lp(noise(0.03), rng.uniform(400, 1200)) * np.exp(-t_(0.03) / 0.008))[:len(rocks[k:k + n])] * rng.uniform(0.3, 1)
    return norm(r) + 0.5 * norm(grit) + 0.8 * norm(rocks)

def breaks():
    sec = 1.2; tt = t_(sec)
    save("Ore_Carbon_Break", fade(rumble(sec), 0.001, 0.2), 0.9)
    chime = np.zeros_like(tt)
    for k in range(5):
        d = int(k * 0.07 * SR); seg = ring(t_(sec)[:len(tt) - d], [(1300 + 180 * k, 1, 1), (2100 + 250 * k, 0.4, 0.6)], 0.14)
        chime[d:] += seg * (0.8 - 0.1 * k)
    save("Ore_Iron_Break", fade(0.8 * rumble(sec) + 0.9 * norm(chime), 0.001, 0.2), 0.9)
    chime = np.zeros_like(tt)
    for k in range(4):
        d = int(k * 0.09 * SR); seg = ring(t_(sec)[:len(tt) - d], [(880 * (1, 1.26, 1.5, 2)[k], 1, 1), (1760 * (1, 1.26, 1.5, 2)[k], 0.3, 0.6)], 0.35)
        chime[d:] += seg
    save("Ore_Gold_Break", fade(0.7 * rumble(sec) + norm(lp(chime, 5000)), 0.001, 0.2), 0.9)

def pickup():
    sec = 0.25; tt = t_(sec)
    f = 700 + 900 * np.clip(tt / 0.08, 0, 1)
    x = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-tt / 0.07)
    x += 0.4 * np.sin(2 * np.pi * np.cumsum(f * 2) / SR) * np.exp(-tt / 0.05)
    save("Ore_Pickup", fade(x, 0.002, 0.05), 0.7)

if __name__ == "__main__":
    ms.OUT = sys.argv[1] if len(sys.argv) > 1 else "out"
    for i in range(1, 4): carbon_hit(i); iron_hit(i); gold_hit(i)
    breaks(); pickup()
