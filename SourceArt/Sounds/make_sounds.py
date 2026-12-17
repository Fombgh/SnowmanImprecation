"""Snowman Imprection - procedural sound effects.

Every sound in Runtime/Resources/SnowmanImprection/Sounds is made by this script from noise and
oscillators (no recordings, no samples), so they are free to use, change and ship.
Run:  python3 make_sounds.py <output folder>   (needs numpy + scipy)
"""
import sys, os
import numpy as np
from scipy import signal
from scipy.io import wavfile

SR = 22050
rng = np.random.default_rng(7)
OUT = sys.argv[1] if len(sys.argv) > 1 else "out"
os.makedirs(OUT, exist_ok=True)


def t_(sec): return np.arange(int(sec * SR)) / SR
def noise(sec): return rng.standard_normal(int(sec * SR))
def bp(x, lo, hi, order=2): return signal.sosfilt(signal.butter(order, [lo, hi], "bandpass", fs=SR, output="sos"), x)
def lp(x, f, order=2): return signal.sosfilt(signal.butter(order, f, "lowpass", fs=SR, output="sos"), x)
def hp(x, f, order=2): return signal.sosfilt(signal.butter(order, f, "highpass", fs=SR, output="sos"), x)


def peak(x, f, q):
    b, a = signal.iirpeak(f, q, fs=SR)
    return signal.lfilter(b, a, x)


def env(n, a, d, sustain_end=None):
    """attack a sec, exponential decay d (time constant)"""
    t = np.arange(n) / SR
    e = np.minimum(1, t / max(a, 1e-4)) * np.exp(-np.maximum(0, t - a) / d)
    return e


def fade(x, fi=0.01, fo=0.05):
    x = x.copy()
    a, b = int(fi * SR), int(fo * SR)
    if a: x[:a] *= np.linspace(0, 1, a)
    if b: x[-b:] *= np.linspace(1, 0, b)
    return x


def smooth_rand(sec, rate, lo=-1, hi=1):
    """slowly wandering random curve"""
    n = int(sec * SR)
    pts = rng.uniform(lo, hi, int(sec * rate) + 3)
    xs = np.linspace(0, len(pts) - 1, n)
    return np.interp(xs, np.arange(len(pts)), pts)


def glottal(f0, sec, jitter=0.02, rough=0.0):
    """buzzy voice source with a varying pitch curve f0 (array or number)"""
    n = int(sec * SR)
    f = np.broadcast_to(np.asarray(f0, float), (n,)).copy()
    f *= 1 + jitter * smooth_rand(sec, 30)
    if rough: f *= 1 + rough * rng.standard_normal(n) * 0.5
    ph = np.cumsum(f / SR) % 1.0
    src = (1 - 2 * ph) + 0.4 * np.sign(np.sin(2 * np.pi * ph))  # saw + a bit of square
    return src


def formants(x, fs_q):
    out = np.zeros_like(x)
    for f, q, g in fs_q:
        out += g * peak(x, f, q)
    return out


def drive(x, k): return np.tanh(k * x) / np.tanh(k)
def norm(x, p=0.9): return x / (np.max(np.abs(x)) + 1e-9) * p


def loopify(x, xf=0.6):
    """make a seamless loop by crossfading the tail into the head"""
    n = int(xf * SR)
    head, tail = x[:n], x[-n:]
    w = np.linspace(0, 1, n)
    body = x[n:-n] if len(x) > 2 * n else x[n:]
    return np.concatenate([tail * (1 - w) + head * w, body])


def save(name, x, p=0.9):
    x = norm(x, p)
    wavfile.write(os.path.join(OUT, name + ".wav"), SR, (x * 32767).astype(np.int16))
    print(name, f"{len(x)/SR:.2f}s")


# ------------------------------------------------------------------ Slushcrawler (melted zombie)
def gurgle(sec, rate, lo=180, hi=900):
    """wet bubbling: short pitched blips at random times"""
    out = np.zeros(int(sec * SR))
    k = int(sec * rate)
    for _ in range(k):
        st = rng.integers(0, len(out) - int(0.08 * SR))
        d = rng.uniform(0.02, 0.07)
        tt = t_(d)
        f = rng.uniform(lo, hi) * (1 + 1.5 * tt / d)  # bubbles chirp upward
        b = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-tt / (d * 0.35))
        out[st:st + len(b)] += b * rng.uniform(0.3, 1)
    return out


def slush_idle():
    sec = 7.0
    # slow wet breathing: filtered noise swelling in and out with a low throat rattle
    br = bp(noise(sec), 250, 1400) * (0.35 + 0.65 * (0.5 + 0.5 * np.sin(2 * np.pi * t_(sec) / 3.5)) ** 2)
    rattle = formants(glottal(48, sec, 0.08, rough=0.5), [(300, 4, 1), (700, 6, 0.5)])
    rattle *= (0.5 + 0.5 * np.sin(2 * np.pi * t_(sec) / 3.5 + 0.4)) ** 3
    g = bp(gurgle(sec, 9, 120, 500), 100, 2000)
    drip = gurgle(sec, 1.2, 900, 1600) * 0.6
    x = 0.5 * norm(br) + 0.55 * norm(rattle) + 0.35 * norm(g) + 0.2 * norm(drip)
    save("Slush_IdleLoop", loopify(lp(x, 3500), 1.0), 0.7)


def slush_chase():
    sec = 5.0
    # fast ragged snarling breaths + constant gurgling
    rate = 1.6  # breaths per second
    ph = (t_(sec) * rate) % 1
    breath = np.where(ph < 0.55, np.sin(np.pi * ph / 0.55), 0) ** 1.5
    f0 = 75 + 25 * smooth_rand(sec, 2)
    voice = formants(glottal(f0, sec, 0.06, rough=0.8), [(420, 5, 1), (900, 6, 0.7), (2300, 8, 0.25)])
    hiss = bp(noise(sec), 600, 4000)
    x = drive(norm(voice) * 0.8 + norm(hiss) * 0.5, 3) * breath
    x += 0.45 * norm(bp(gurgle(sec, 18, 100, 600), 90, 2500))
    save("Slush_ChaseLoop", loopify(lp(x, 5000), 0.4), 0.8)


def slush_moan(i):
    sec = rng.uniform(1.8, 2.6)
    tt = t_(sec)
    start, end = rng.uniform(85, 110), rng.uniform(55, 70)
    f0 = start + (end - start) * (tt / sec) ** 0.7 + 6 * np.sin(2 * np.pi * 5 * tt) * (tt / sec)
    src = glottal(f0, sec, 0.03, rough=0.3)
    # vowel slides "oo" -> "aw" -> "uh"
    k = tt / sec
    f1 = np.interp(k, [0, 0.4, 1], [320, 650, 500]); f2 = np.interp(k, [0, 0.4, 1], [800, 1050, 1100])
    out = np.zeros_like(src)
    hop = 256
    for s in range(0, len(src), hop):  # time-varying formants, block by block
        seg = slice(s, s + hop + 512)
        blk = src[seg]
        y = formants(blk, [(f1[s], 5, 1.0), (f2[s], 7, 0.6), (2600, 9, 0.15)])
        w = np.hanning(len(y)) if len(y) > 4 else np.ones(len(y))
        out[seg] += y * w
    e = np.minimum(1, tt / 0.25) * np.minimum(1, (sec - tt) / 0.6)
    x = drive(norm(out), 2.5) * e + 0.25 * norm(bp(noise(sec), 300, 2500)) * e
    x += 0.2 * norm(gurgle(sec, 10, 120, 400)) * e
    save(f"Slush_Moan{i}", fade(lp(x, 4000)), 0.85)


def slush_screech():
    sec = 1.4
    tt = t_(sec)
    f0 = 180 + 160 * np.exp(-tt / 0.25) + 30 * smooth_rand(sec, 8)
    v = formants(glottal(f0, sec, 0.05, rough=1.2), [(800, 4, 1), (1500, 6, 0.8), (3000, 8, 0.4)])
    n = bp(noise(sec), 1200, 6000)
    e = np.minimum(1, tt / 0.03) * np.exp(-tt / 0.6)
    x = drive(norm(v) + 0.6 * norm(n), 4) * e
    save("Slush_Screech", fade(x, 0.003, 0.2), 0.95)


def slush_drag(i):
    sec = 0.45
    tt = t_(sec)
    # wet slap + slushy smear across the ground
    slap = lp(noise(sec), 900) * np.exp(-tt / 0.03)
    smear = bp(noise(sec), 500, 3500) * np.minimum(1, tt / 0.04) * np.exp(-tt / 0.15)
    smear *= 0.6 + 0.4 * np.abs(smooth_rand(sec, 120))  # grainy slush
    x = norm(slap) + 0.6 * norm(smear) + 0.25 * norm(gurgle(sec, 12, 150, 500)) * np.exp(-tt / 0.2)
    save(f"Slush_Drag{i}", fade(lp(x, 4500), 0.002, 0.08), 0.8)


# ------------------------------------------------------------------ Broodpincer (spider)
def click(sec, f, q, decay):
    tt = t_(sec)
    c = noise(sec) * np.exp(-tt / 0.002)
    return peak(c, f, q) * np.exp(-tt / decay)


def spider_step(i):
    sec = 0.18
    tt = t_(sec)
    x = click(sec, rng.uniform(1800, 3200), 6, 0.025) + 0.6 * click(sec, rng.uniform(600, 1100), 5, 0.04)
    # a second leg tip lands just after the first
    d = int(rng.uniform(0.015, 0.035) * SR)
    x[d:] += 0.5 * click(sec, rng.uniform(2200, 3800), 7, 0.02)[: len(x) - d]
    x += 0.15 * hp(noise(sec), 4000) * np.exp(-tt / 0.01)
    save(f"Spider_Step{i}", fade(x, 0.0005, 0.03), 0.8)


def chitter(sec, rate, jitter=0.4):
    out = np.zeros(int(sec * SR))
    t = 0.0
    while t < sec - 0.05:
        st = int(t * SR)
        c = click(0.05, rng.uniform(2500, 5000), 8, 0.008) * rng.uniform(0.4, 1)
        out[st:st + len(c)] += c
        t += (1 / rate) * (1 + jitter * rng.uniform(-1, 1))
    return out


def spider_chase():
    sec = 4.0
    # mandibles clattering in bursts + wet raspy hiss
    burst = (0.5 + 0.5 * np.sin(2 * np.pi * 2.3 * t_(sec))) ** 2
    ch = chitter(sec, 38) * (0.3 + 0.7 * burst)
    hiss = bp(noise(sec), 2500, 8000) * (0.4 + 0.6 * (0.5 + 0.5 * np.sin(2 * np.pi * 0.75 * t_(sec))))
    x = norm(ch) + 0.45 * norm(hiss)
    save("Spider_ChaseLoop", loopify(x, 0.3), 0.7)


def spider_idle():
    sec = 6.0
    # quiet occasional chittering + faint breathing hiss
    groups = np.zeros(int(sec * SR))
    for st in rng.uniform(0.2, sec - 0.8, 4):
        g = chitter(0.5, 25)
        s = int(st * SR); groups[s:s + len(g)] += g * np.hanning(len(g))
    breath = bp(noise(sec), 1500, 5000) * (0.5 + 0.5 * np.sin(2 * np.pi * t_(sec) / 2.0)) ** 3
    x = norm(groups) + 0.3 * norm(breath)
    save("Spider_IdleLoop", loopify(x, 0.5), 0.5)


def spider_hiss():
    sec = 1.3
    tt = t_(sec)
    h = bp(noise(sec), 1800, 9000) * np.minimum(1, tt / 0.05) * np.exp(-tt / 0.5)
    v = formants(glottal(260 + 80 * smooth_rand(sec, 10), sec, 0.1, rough=1.5), [(1400, 3, 1), (3200, 5, 0.7)])
    v *= np.minimum(1, tt / 0.02) * np.exp(-tt / 0.35)
    ch = chitter(sec, 60) * np.exp(-tt / 0.4)
    x = norm(h) + 0.6 * drive(norm(v), 3) + 0.6 * norm(ch)
    save("Spider_Hiss", fade(x, 0.002, 0.2), 0.95)


# ------------------------------------------------------------------ lobby computer + shop
def key_click(i):
    sec = 0.12
    tt = t_(sec)
    press = peak(noise(sec) * np.exp(-tt / 0.0015), rng.uniform(2800, 3600), 4) * np.exp(-tt / 0.012)
    d = int(rng.uniform(0.018, 0.028) * SR)  # key bottoms out on the tray
    bottom = peak(noise(sec) * np.exp(-tt / 0.002), rng.uniform(900, 1300), 3) * np.exp(-tt / 0.02)
    x = 0.8 * press
    x[d:] += bottom[: len(x) - d]
    x += 0.4 * lp(noise(sec), 300) * np.exp(-np.maximum(0, tt - d / SR) / 0.02) * (tt > d / SR)
    save(f"Key_Click{i}", fade(x, 0.0003, 0.02), 0.8)


def shop_generate():
    sec = 1.05  # ShopBox shakes for 1.0 s
    tt = t_(sec)
    # motor spinning up, rattling metal panels, computer blips
    f = 70 + 140 * (tt / sec) ** 1.3
    motor = np.sign(np.sin(2 * np.pi * np.cumsum(f) / SR)) * 0.5 + np.sin(2 * np.pi * np.cumsum(f * 2) / SR)
    motor = lp(motor, 1200)
    rattle = np.zeros_like(tt)
    for st in np.arange(0.0, sec - 0.05, 0.035):
        c = click(0.05, rng.uniform(1500, 4000), 3, 0.01) * rng.uniform(0.3, 1)
        s = int((st + rng.uniform(0, 0.01)) * SR); rattle[s:s + len(c)] += c
    rattle *= np.sin(np.pi * tt / sec)
    blips = np.zeros_like(tt)
    for j, st in enumerate([0.05, 0.3, 0.55, 0.8]):
        bt = t_(0.07); b = np.sign(np.sin(2 * np.pi * (660 + 220 * j) * bt)) * np.exp(-bt / 0.04)
        s = int(st * SR); blips[s:s + len(b)] += b
    hum = np.sin(2 * np.pi * 50 * tt) + 0.5 * np.sin(2 * np.pi * 100 * tt)
    x = 0.8 * norm(motor) + 0.6 * norm(rattle) + 0.25 * norm(lp(blips, 4000)) + 0.3 * norm(hum)
    save("Shop_Generate", fade(x, 0.02, 0.06), 0.85)


def shop_door():
    sec = 1.3  # door slides for 1.1 s
    tt = t_(sec)
    ding_t = t_(0.9)
    ding = (np.sin(2 * np.pi * 1320 * ding_t) + 0.5 * np.sin(2 * np.pi * 1980 * ding_t)) * np.exp(-ding_t / 0.25)
    roll = bp(noise(sec), 120, 1400) * (0.6 + 0.4 * np.abs(smooth_rand(sec, 40)))
    clack = np.zeros_like(tt)  # shutter slats clacking past the rollers
    for st in np.arange(0.12, 1.15, 0.09):
        c = click(0.06, rng.uniform(600, 1200), 3, 0.015); s = int(st * SR); clack[s:s + len(c)] += c
    e = np.minimum(1, tt / 0.1) * np.minimum(1, np.maximum(0, 1.2 - tt) / 0.15)
    thunk_t = t_(0.2); thunk = lp(noise(0.2), 300) * np.exp(-thunk_t / 0.04)
    x = (0.6 * norm(roll) + 0.6 * norm(clack)) * e
    s = int(1.12 * SR); x[s:s + len(thunk)] += 0.8 * norm(thunk)[: len(x) - s]
    x[: len(ding)] += 0.5 * norm(ding)
    save("Shop_DoorOpen", fade(x, 0.002, 0.05), 0.85)


# ------------------------------------------------------------------ hands hitting the ground
def tap_snow(i):
    sec = 0.25
    tt = t_(sec)
    thump = lp(noise(sec), 220) * np.exp(-tt / 0.03)
    crunch = bp(noise(sec), 1200, 6000) * np.exp(-tt / 0.045)
    crunch *= (rng.random(len(tt)) < 0.25) * 1.0 + 0.2  # grainy, crackly snow
    crunch = lp(crunch, 7000)
    x = norm(thump) + 0.55 * norm(crunch)
    save(f"Tap_Snow{i}", fade(x, 0.0005, 0.05), 0.85)


def tap_stone(i):
    sec = 0.22
    tt = t_(sec)
    thump = lp(noise(sec), 350) * np.exp(-tt / 0.02)
    knock = peak(noise(sec) * np.exp(-tt / 0.002), rng.uniform(450, 750), 6) * np.exp(-tt / 0.05)
    grit = bp(noise(sec), 2500, 7000) * np.exp(-tt / 0.015)
    x = norm(thump) + 0.7 * norm(knock) + 0.25 * norm(grit)
    save(f"Tap_Stone{i}", fade(x, 0.0005, 0.04), 0.85)


def tap_wood(i):
    sec = 0.22
    tt = t_(sec)
    knock = peak(noise(sec) * np.exp(-tt / 0.002), rng.uniform(220, 320), 10) * np.exp(-tt / 0.07)
    knock2 = peak(noise(sec) * np.exp(-tt / 0.002), rng.uniform(800, 1100), 8) * np.exp(-tt / 0.03)
    x = norm(knock) + 0.5 * norm(knock2) + 0.4 * norm(lp(noise(sec), 250) * np.exp(-tt / 0.02))
    save(f"Tap_Wood{i}", fade(x, 0.0005, 0.04), 0.85)


# ------------------------------------------------------------------ mines ambience (fallback)
def mines_ambience():
    """deep cave rumble, slow wind, water drips and far-off creaks; used only when MinesAmbience isn't there"""
    sec = 24.0
    tt = t_(sec)
    rumble = lp(noise(sec), 70, 4) * (0.6 + 0.4 * smooth_rand(sec, 0.3, 0, 1))
    wind = bp(noise(sec), 180, 700) * (0.2 + 0.8 * smooth_rand(sec, 0.25, 0, 1) ** 2)
    drips = np.zeros_like(tt)
    for st in rng.uniform(0.5, sec - 0.5, 14):
        d = t_(0.25); f = rng.uniform(1100, 2200) * (1 + 0.6 * d / 0.25)
        b = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-d / 0.03)
        i = int(st * SR); drips[i:i + len(b)] += b * rng.uniform(0.3, 1)
    creaks = np.zeros_like(tt)
    for st in rng.uniform(1, sec - 3, 3):
        c = formants(glottal(rng.uniform(30, 45), 1.6, 0.2, rough=1.0), [(500, 6, 1), (1200, 8, 0.4)])
        c *= np.hanning(len(c)); i = int(st * SR); creaks[i:i + len(c)] += c
    x = norm(rumble) + 0.5 * norm(wind) + 0.25 * norm(drips) + 0.18 * norm(lp(creaks, 2000))
    save("Mines_AmbienceFallback", loopify(x, 2.0), 0.6)


# ------------------------------------------------------------------ forest ambience (fallback)
def forest_ambience():
    """cold wind through pines, creaking branches and a far-off owl; used only when ForestAmbience isn't there"""
    sec = 26.0
    tt = t_(sec)
    gust = 0.25 + 0.75 * smooth_rand(sec, 0.2, 0, 1) ** 2
    wind = bp(noise(sec), 300, 1800) * gust + 0.5 * bp(noise(sec), 2000, 6000) * gust ** 2
    low = lp(noise(sec), 90, 4) * 0.5
    creaks = np.zeros_like(tt)
    for st in rng.uniform(1, sec - 3, 4):
        c = formants(glottal(rng.uniform(20, 35), 1.2, 0.25, rough=1.2), [(700, 7, 1), (1500, 9, 0.4)])
        c *= np.hanning(len(c)); i = int(st * SR); creaks[i:i + len(c)] += c
    owl = np.zeros_like(tt)
    for st in (6.0, 18.5):
        for k, (d, f) in enumerate([(0.35, 380), (0.6, 360)]):
            ht = t_(d); h = np.sin(2 * np.pi * f * ht * (1 - 0.08 * ht / d)) * np.sin(np.pi * ht / d) ** 2
            i = int((st + k * 0.5) * SR); owl[i:i + len(h)] += h
    x = norm(wind) + 0.4 * norm(low) + 0.2 * norm(lp(creaks, 2500)) + 0.12 * norm(owl)
    save("Forest_AmbienceFallback", loopify(x, 2.0), 0.6)


if __name__ == "__main__":
    slush_idle(); slush_chase(); slush_screech()
    for i in range(1, 4): slush_moan(i)
    for i in range(1, 4): slush_drag(i)
    spider_idle(); spider_chase(); spider_hiss()
    for i in range(1, 5): spider_step(i)
    for i in range(1, 4): key_click(i)
    shop_generate(); shop_door()
    for i in range(1, 5): tap_snow(i)
    for i in range(1, 5): tap_stone(i)
    for i in range(1, 4): tap_wood(i)
    mines_ambience()
    forest_ambience()
