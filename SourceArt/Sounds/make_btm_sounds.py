"""Snowman Imprection - Be the Monster sounds (procedural, free to ship).

Combat (punches, whooshes, grabs, the three finishers, wet gore splats), abilities (frost patch, web
shot), shapeshift, the tracker ping, blast doors (hits, break, motor, button),
round cues (countdown tick, hunt start, wins, alarm, heartbeat), Hoarclaw (growls, roar, heavy steps,
breathing loop), Broodpincer (clicks, screech) and the map ambience (Foundation, Cave, stream loop) with
random one-shots (Forest birds and branches, Cave drips and rocks, Foundation clanks).
Uses the helpers in make_sounds.py.
Run:  python3 make_btm_sounds.py <output folder>
"""
import numpy as np
import make_sounds as ms
from make_sounds import t_, bp, lp, hp, peak, fade, norm, save, loopify, smooth_rand, glottal, formants, drive, env, SR

rng = np.random.default_rng(2026)
def noise(sec): return rng.standard_normal(int(sec * SR))


def ring(tt, partials, decay):
    x = np.zeros_like(tt)
    for f, a, d in partials:
        x += a * np.sin(2 * np.pi * f * rng.uniform(0.985, 1.015) * tt + rng.uniform(0, 6.28)) * np.exp(-tt / (decay * d))
    return x


def thump(sec, f0, f1, decay):
    """a pitch-dropping body hit"""
    tt = t_(sec)
    f = f1 + (f0 - f1) * np.exp(-tt / 0.03)
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-tt / decay)


def place(out, x, at):
    i = int(at * SR)
    n = min(len(x), len(out) - i)
    if n > 0: out[i:i + n] += x[:n]


# ------------------------------------------------------------------ combat
def punch(i):
    sec = 0.45; tt = t_(sec)
    body = thump(sec, rng.uniform(170, 220), rng.uniform(55, 70), 0.09)
    slap = bp(noise(sec), 700, 4000) * np.exp(-tt / 0.012)
    snow = bp(noise(sec), 2500, 8000) * np.exp(-tt / 0.06) * 0.4  # the snowman's snow puffs out
    save(f"Btm_Punch{i}", fade(drive(body + 0.8 * slap + snow, 2.0), 0.0005, 0.05), 0.95)


def whoosh(i):
    sec = 0.4; tt = t_(sec)
    shape = np.sin(np.pi * tt / sec) ** 2
    f = np.linspace(rng.uniform(500, 700), rng.uniform(1600, 2200), len(tt))
    x = np.zeros_like(tt)
    n = noise(sec)
    for k in range(0, len(tt), 512):  # sweep a band through the noise
        seg = slice(k, min(len(tt), k + 512))
        c = f[k]
        x[seg] = bp(n, c * 0.6, c * 1.4)[seg]
    save(f"Btm_Whoosh{i}", fade(x * shape, 0.01, 0.05), 0.7)


def grab():
    sec = 0.5; tt = t_(sec)
    crunch = bp(noise(sec), 1500, 7000) * np.exp(-tt / 0.08) * (0.4 + (rng.random(len(tt)) < 0.12))
    squeeze = formants(glottal(np.linspace(140, 90, len(tt)), sec, 0.05, rough=0.8), [(400, 4, 1), (900, 6, 0.6)]) * np.exp(-tt / 0.15)
    save("Btm_Grab", fade(0.8 * crunch + 0.5 * lp(squeeze, 3000) + 0.6 * thump(sec, 140, 60, 0.05), 0.001, 0.08), 0.9)


# ------------------------------------------------------------------ gore (wet, not snowy)
def squelch(sec, f0=180, wet=0.08):
    """a wet squish: low-passed noise, bubbly crackle and a soft thump"""
    tt = t_(sec)
    body = lp(noise(sec), 900) * np.exp(-tt / wet)
    bub = np.zeros_like(tt)
    for st in rng.uniform(0.0, sec * 0.7, 10):
        b = t_(0.04)
        place(bub, np.sin(2 * np.pi * np.cumsum(rng.uniform(300, 900) * (1 + 2 * np.exp(-b / 0.006))) / SR) * np.exp(-b / 0.01) * rng.uniform(0.1, 0.35), st)
    return body + bub + 0.5 * thump(sec, f0, f0 * 0.4, wet * 0.6)


def splat(i):
    save(f"Btm_Splat{i}", fade(squelch(0.5, rng.uniform(150, 220), rng.uniform(0.05, 0.09)), 0.0005, 0.06), 0.75)


def tear(sec):
    """tearing: dense crackle bursts under a ripping envelope"""
    tt = t_(sec)
    rip = bp(noise(sec), 400, 3500) * (rng.random(len(tt)) < 0.35) * np.sin(np.pi * np.clip(tt / sec, 0, 1)) ** 0.5
    return rip * np.exp(-tt / (sec * 0.6))


def elim_limb():
    """an arm torn off: a wet rip, a pop, then it thuds down"""
    sec = 1.0; tt = t_(sec)
    x = np.zeros_like(tt)
    place(x, tear(0.35) * 0.8, 0.0)
    place(x, squelch(0.4, 200, 0.07), 0.25)
    place(x, np.sin(2 * np.pi * np.cumsum(140 + 500 * np.exp(-t_(0.12) / 0.01)) / SR) * np.exp(-t_(0.12) / 0.03) * 0.7, 0.28)
    place(x, squelch(0.25, 120, 0.05) * 0.6, 0.7)
    save("Btm_ElimLimb", fade(x, 0.001, 0.1), 0.85)


def elim_head():
    """the head twisted off: crunching, a wet tear, then a heavy thud"""
    sec = 1.3; tt = t_(sec)
    x = np.zeros_like(tt)
    place(x, bp(noise(0.45), 500, 4000) * (rng.random(int(0.45 * SR)) < 0.2) * np.exp(-t_(0.45) / 0.2), 0.0)
    place(x, tear(0.3), 0.3)
    place(x, squelch(0.5, 220, 0.1), 0.45)
    place(x, thump(0.3, 160, 60, 0.07) * 0.8, 0.95)
    save("Btm_ElimHead", fade(x, 0.001, 0.12), 0.88)


def elim_body():
    """torn in half: a huge wet rip, a burst, the pieces slap down"""
    sec = 1.8; tt = t_(sec)
    x = np.zeros_like(tt)
    place(x, tear(0.6) * 1.1, 0.0)
    place(x, drive(squelch(0.8, 120, 0.2) + thump(0.8, 110, 35, 0.3), 1.6), 0.4)
    for st in rng.uniform(0.8, 1.5, 4):
        place(x, squelch(0.25, rng.uniform(120, 200), 0.05) * rng.uniform(0.3, 0.6), st)
    save("Btm_ElimBody", fade(x, 0.001, 0.2), 0.9)


# ------------------------------------------------------------------ abilities, shapeshift, pinger
def frost():
    """ice spreading over the ground: a cold hiss, crackling, a glassy ring"""
    sec = 1.4; tt = t_(sec)
    hiss = bp(noise(sec), 3000, 10000) * env(len(tt), 0.05, 0.6) * 0.5
    crackle = hp(noise(sec), 2000) * (rng.random(len(tt)) < 0.02) * np.exp(-tt / 0.8)
    chime = ring(tt, [(rng.uniform(1800, 2200), 0.4, 1), (rng.uniform(3100, 3500), 0.25, 0.6), (rng.uniform(4700, 5200), 0.15, 0.4)], 0.5)
    save("Btm_Frost", fade(hiss + crackle + chime * 0.4 + 0.4 * thump(sec, 160, 60, 0.1), 0.002, 0.2), 0.7)


def web_shoot():
    """thwip: a fast falling sweep and a stretchy twang"""
    sec = 0.4; tt = t_(sec)
    sweep = np.sin(2 * np.pi * np.cumsum(2500 * np.exp(-tt / 0.05) + 300) / SR) * np.exp(-tt / 0.08)
    air = bp(noise(sec), 1500, 6000) * np.exp(-tt / 0.06)
    twang = np.sin(2 * np.pi * np.cumsum(180 + 60 * np.sin(2 * np.pi * 18 * tt)) / SR) * np.exp(-tt / 0.12) * 0.4
    save("Btm_WebShoot", fade(sweep * 0.6 + air + twang, 0.0005, 0.06), 0.7)


def web_hit():
    """a sticky splat and the strands stretching"""
    sec = 0.7; tt = t_(sec)
    x = np.zeros_like(tt); place(x, squelch(0.3, 260, 0.05), 0)
    stretch = np.sin(2 * np.pi * np.cumsum(220 - 120 * tt / sec) / SR) * np.exp(-tt / 0.25) * 0.25
    save("Btm_WebHit", fade(x + stretch, 0.0005, 0.08), 0.75)


def shift():
    """shapeshift: flesh folding in on itself, a low warble"""
    sec = 1.2; tt = t_(sec)
    warble = np.sin(2 * np.pi * np.cumsum(90 + 40 * np.sin(2 * np.pi * 7 * tt)) / SR) * np.sin(np.pi * tt / sec)
    crack = np.zeros_like(tt)
    for st in rng.uniform(0.1, 1.0, 7):
        place(crack, bp(noise(0.05), 600, 3000) * np.exp(-t_(0.05) / 0.01) * rng.uniform(0.3, 0.7), st)
    goo = lp(noise(sec), 600) * np.sin(np.pi * tt / sec) * 0.6
    save("Btm_Shift", fade(warble * 0.6 + crack + goo, 0.02, 0.15), 0.7)


def ping():
    """the tracker ping: a soft sonar blip with two echoes"""
    sec = 1.4; tt = t_(sec)
    blip = np.sin(2 * np.pi * 1320 * tt) * np.exp(-tt / 0.09) + 0.4 * np.sin(2 * np.pi * 1980 * tt) * np.exp(-tt / 0.05)
    x = blip.copy(); place(x, blip * 0.35, 0.3); place(x, blip * 0.12, 0.6)
    save("Btm_Ping", fade(x, 0.002, 0.1), 0.5)


# ------------------------------------------------------------------ blast doors
def door_hit(i):
    sec = 1.3; tt = t_(sec)
    clang = ring(tt, [(rng.uniform(95, 115), 1, 1.0), (rng.uniform(230, 260), 0.7, 0.7), (rng.uniform(610, 690), 0.5, 0.4), (rng.uniform(1450, 1650), 0.25, 0.2)], 0.45)
    hit = lp(noise(sec), 400) * np.exp(-tt / 0.02) * 2
    save(f"Btm_DoorHit{i}", fade(drive(clang + hit, 1.5), 0.0005, 0.15), 0.95)


def door_break():
    sec = 3.0; tt = t_(sec)
    shriek = formants(glottal(np.linspace(300, 120, len(tt)), sec, 0.1, rough=1.5), [(900, 5, 1), (2100, 7, 0.5)]) * np.exp(-tt / 0.5)
    crash = ring(tt, [(70, 1, 1), (180, 0.8, 0.8), (430, 0.6, 0.5)], 0.8) * (tt > 0.5)
    slam = lp(noise(sec), 300) * np.exp(-(tt - 0.5).clip(0) / 0.05) * (tt > 0.5) * 3
    rubble = bp(noise(sec), 300, 3000) * np.exp(-(tt - 0.5).clip(0) / 0.6) * (tt > 0.5) * 0.5
    save("Btm_DoorBreak", fade(drive(0.5 * lp(shriek, 4000) + crash + slam + rubble, 1.6), 0.002, 0.3), 0.97)


def door_move():
    sec = 1.5; tt = t_(sec)
    motor = formants(glottal(55 + 10 * tt, sec, 0.01), [(220, 3, 1), (660, 5, 0.4)])
    grind = bp(noise(sec), 200, 1500) * 0.5
    clunk = np.zeros_like(tt)
    place(clunk, thump(0.4, 160, 50, 0.08) * 1.5, 1.25)
    x = (motor + grind) * np.minimum(1, tt / 0.1) * np.clip((1.3 - tt) / 0.1, 0, 1) + clunk
    save("Btm_DoorMove", fade(x, 0.01, 0.05), 0.85)


def door_button(i):
    sec = 0.25; tt = t_(sec)
    x = ms.click(sec, rng.uniform(1400, 2000), 6, 0.02) + 0.5 * thump(sec, 400, 200, 0.02)
    x += 0.3 * np.sin(2 * np.pi * (880 if i == 1 else 660) * tt) * np.exp(-tt / 0.06) * (tt > 0.03)
    save(f"Btm_DoorButton{i}", fade(x, 0.0003, 0.03), 0.8)


# ------------------------------------------------------------------ round cues
def alarm():
    sec = 4.0; tt = t_(sec)
    f = 620 + 260 * (0.5 + 0.5 * np.sin(2 * np.pi * tt / 2.0 - np.pi / 2))  # a slow two-second whoop
    ph = np.cumsum(f) / SR
    x = np.sign(np.sin(2 * np.pi * ph)) * 0.4 + np.sin(2 * np.pi * ph * 2) * 0.3
    save("Btm_Alarm", loopify(lp(x, 3000), 0.05), 0.6)


def countdown():
    sec = 0.3; tt = t_(sec)
    x = ring(tt, [(1000, 1, 1), (2010, 0.3, 0.5)], 0.08)
    save("Btm_Countdown", fade(x, 0.001, 0.05), 0.6)


def hunt_start():
    sec = 3.0; tt = t_(sec)
    horn = formants(glottal(np.linspace(70, 62, len(tt)), sec, 0.01, rough=0.3), [(300, 3, 1), (800, 5, 0.6), (1600, 6, 0.3)])
    horn *= np.minimum(1, tt / 0.2) * np.exp(-(tt - 1.8).clip(0) / 0.4)
    boom = thump(sec, 90, 30, 0.6)
    save("Btm_HuntStart", fade(drive(lp(horn, 3500) + boom, 1.4), 0.01, 0.2), 0.9)


def win_monster():
    sec = 3.0; tt = t_(sec)
    x = np.zeros_like(tt)
    for k, f in enumerate([110, 104, 98, 73.4]):  # falling minor notes
        n = formants(glottal(f, 1.2, 0.01), [(400, 3, 1), (1000, 5, 0.4)]) * np.exp(-t_(1.2) / 0.5)
        place(x, n, k * 0.45)
    save("Btm_WinMonster", fade(lp(x, 3000), 0.005, 0.3), 0.85)


def win_survivors():
    sec = 2.4; tt = t_(sec)
    x = np.zeros_like(tt)
    for k, f in enumerate([523.3, 659.3, 784.0, 1046.5]):  # rising major arpeggio
        place(x, ring(t_(1.2), [(f, 1, 1), (f * 2, 0.3, 0.5)], 0.4), k * 0.14)
    save("Btm_WinSurvivors", fade(x, 0.002, 0.3), 0.8)


def heartbeat():
    sec = 1.6; x = np.zeros(int(sec * SR))
    for st, a in [(0.0, 1.0), (0.22, 0.7), (0.8, 1.0), (1.02, 0.7)]:  # lub-dub at ~75 bpm
        place(x, lp(thump(0.25, 80, 40, 0.06), 200) * a, st)
    save("Btm_Heartbeat", x, 0.8)


# ------------------------------------------------------------------ Hoarclaw (frost ape)
def hoar_growl(i):
    sec = rng.uniform(1.2, 1.8); tt = t_(sec)
    f0 = rng.uniform(55, 70) * (1 + 0.15 * np.sin(np.pi * tt / sec))
    g = formants(glottal(f0, sec, 0.05, rough=1.4), [(350, 3, 1), (800, 4, 0.7), (2200, 6, 0.2)])
    breath = bp(noise(sec), 300, 2500) * 0.3
    x = (drive(g, 2.5) + breath) * np.sin(np.pi * tt / sec) ** 0.6
    save(f"Hoar_Growl{i}", fade(lp(x, 4000), 0.02, 0.1), 0.9)


def hoar_roar():
    sec = 2.6; tt = t_(sec)
    f0 = 75 + 60 * np.sin(np.pi * np.minimum(1, tt / 1.4)) - 25 * (tt / sec)
    g = formants(glottal(f0, sec, 0.06, rough=2.0), [(500, 3, 1), (1100, 4, 0.8), (2600, 5, 0.4)])
    ice = bp(noise(sec), 3000, 9000) * 0.25 * np.exp(-tt / 1.2)  # a frosty hiss on top
    x = (drive(g, 3.0) + ice) * np.minimum(1, tt / 0.15) * np.exp(-(tt - 1.9).clip(0) / 0.25)
    save("Hoar_Roar", fade(lp(x, 5000), 0.01, 0.2), 0.95)


def hoar_step(i):
    sec = 0.5; tt = t_(sec)
    x = thump(sec, rng.uniform(90, 120), 35, 0.12) + 0.5 * bp(noise(sec), 300, 2500) * np.exp(-tt / 0.04)
    x += 0.25 * bp(noise(sec), 2500, 7000) * np.exp(-tt / 0.08)  # crunchy frost
    save(f"Hoar_Step{i}", fade(drive(x, 1.5), 0.0005, 0.05), 0.9)


def hoar_loop():
    sec = 6.0; tt = t_(sec)
    breath = np.zeros_like(tt)
    for st in np.arange(0, sec, 1.5):
        d = t_(1.3)
        b = bp(noise(1.3), 200, 1200) * np.sin(np.pi * d / 1.3) ** 2
        b += 0.4 * formants(glottal(48, 1.3, 0.05, rough=1.5), [(300, 3, 1)]) * np.sin(np.pi * d / 1.3) ** 3
        place(breath, b, st)
    save("Hoar_Loop", loopify(lp(breath, 3000), 0.3), 0.5)


# ------------------------------------------------------------------ Broodpincer (giant spider)
def brood_click(i):
    sec = 0.6; x = np.zeros(int(sec * SR))
    for k in range(rng.integers(3, 6)):
        place(x, ms.click(0.06, rng.uniform(2500, 4500), 9, 0.01) * rng.uniform(0.5, 1), k * rng.uniform(0.05, 0.09))
    save(f"Brood_Click{i}", fade(x, 0.0003, 0.05), 0.8)


def brood_screech():
    sec = 1.8; tt = t_(sec)
    f0 = 380 + 250 * np.sin(np.pi * np.minimum(1, tt / 0.8))
    g = formants(glottal(f0, sec, 0.08, rough=2.5), [(1800, 4, 1), (3500, 6, 0.6)])
    hiss = hp(noise(sec), 3000) * 0.5
    x = (drive(g, 3.0) + hiss) * np.minimum(1, tt / 0.05) * np.exp(-(tt - 1.2).clip(0) / 0.2)
    save("Brood_Screech", fade(x, 0.002, 0.15), 0.95)


# ------------------------------------------------------------------ map ambience
def foundation_ambience():
    """ventilation, an electrical hum, distant machinery"""
    sec = 20.0; tt = t_(sec)
    vent = bp(noise(sec), 120, 900) * (0.7 + 0.3 * smooth_rand(sec, 0.3, 0, 1))
    hum = np.sin(2 * np.pi * 60 * tt) * 0.5 + np.sin(2 * np.pi * 120 * tt) * 0.3 + np.sin(2 * np.pi * 180 * tt) * 0.1
    machine = np.zeros_like(tt)
    for st in np.arange(1.0, sec - 1.5, 3.7):
        place(machine, lp(thump(0.6, 90, 45, 0.2), 300) * 0.6, st)
    x = norm(vent) * 0.8 + norm(hum) * 0.25 + norm(machine) * 0.35
    save("Foundation_Ambience", loopify(x, 1.5), 0.55)


def cave_ambience():
    """deep rumble, wind through tunnels, far echoes"""
    sec = 20.0; tt = t_(sec)
    rumble = lp(noise(sec), 60, 4) * (0.6 + 0.4 * smooth_rand(sec, 0.25, 0, 1))
    wind = bp(noise(sec), 250, 900) * (0.15 + 0.85 * smooth_rand(sec, 0.15, 0, 1) ** 3)
    whistle = np.sin(2 * np.pi * np.cumsum(420 + 40 * smooth_rand(sec, 0.5)) / SR) * (smooth_rand(sec, 0.1, 0, 1) ** 4) * 0.3
    x = norm(rumble) + 0.6 * norm(wind) + 0.15 * whistle
    save("Cave_Ambience", loopify(x, 1.5), 0.55)


def cave_stream():
    sec = 6.0; tt = t_(sec)
    x = bp(noise(sec), 400, 3000) * (0.7 + 0.3 * smooth_rand(sec, 3, 0, 1)) + 0.4 * ms.gurgle(sec, 25, 400, 1400)
    save("Cave_Stream", loopify(x, 0.5), 0.5)


def cave_drip(i):
    sec = 0.8; tt = t_(sec)
    d = t_(0.2); f = rng.uniform(900, 1800) * (1 + 0.8 * d / 0.2)
    b = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-d / 0.03)
    x = np.zeros_like(tt); place(x, b, 0.0)
    for k, a in enumerate([0.35, 0.18, 0.08]):  # cave echoes
        place(x, b * a, 0.13 + k * 0.17)
    save(f"Cave_Drip{i}", x, 0.6)


def cave_rock(i):
    sec = 1.5; x = np.zeros(int(sec * SR))
    for st in np.sort(rng.uniform(0, 0.9, 7)):
        place(x, thump(0.3, rng.uniform(200, 500), 80, 0.04) * rng.uniform(0.3, 1) + bp(noise(0.3), 500, 3000) * np.exp(-t_(0.3) / 0.02) * 0.3, st)
    save(f"Cave_Rock{i}", fade(lp(x, 3000), 0.001, 0.2), 0.7)


def forest_bird(i):
    sec = 1.2; x = np.zeros(int(sec * SR))
    base = rng.uniform(1800, 3200)
    for k in range(rng.integers(2, 5)):
        d = rng.uniform(0.08, 0.18); tt = t_(d)
        f = base * (1 + rng.uniform(-0.3, 0.3) * tt / d)
        place(x, np.sin(2 * np.pi * np.cumsum(f) / SR) * np.sin(np.pi * tt / d) ** 2, k * rng.uniform(0.15, 0.25))
    save(f"Forest_Bird{i}", x, 0.5)


def forest_branch(i):
    sec = 0.6; tt = t_(sec)
    snap = bp(noise(sec), 1500, 7000) * np.exp(-tt / 0.01) * 2
    crackle = bp(noise(sec), 800, 5000) * (rng.random(len(tt)) < 0.04) * np.exp(-tt / 0.15)
    save(f"Forest_Branch{i}", fade(snap + crackle + 0.3 * thump(sec, 300, 150, 0.03), 0.0005, 0.05), 0.7)


def fnd_clank(i):
    sec = 1.6; tt = t_(sec)
    x = ring(tt, [(rng.uniform(150, 250), 1, 1), (rng.uniform(500, 700), 0.6, 0.6), (rng.uniform(1300, 1700), 0.3, 0.3)], 0.5)
    x = x * np.exp(-tt / 0.004).clip(0.02) + lp(noise(sec), 500) * np.exp(-tt / 0.01)
    echo = np.zeros_like(x); place(echo, x * 0.3, 0.25); place(echo, x * 0.12, 0.55)
    save(f"Fnd_Clank{i}", fade(lp(x + echo, 4000), 0.001, 0.2), 0.6)


if __name__ == "__main__":
    for i in range(1, 4): punch(i)
    for i in range(1, 3): whoosh(i)
    grab(); elim_limb(); elim_head(); elim_body()
    for i in range(1, 4): door_hit(i)
    door_break(); door_move()
    for i in range(1, 3): door_button(i)
    alarm(); countdown(); hunt_start(); win_monster(); win_survivors(); heartbeat()
    for i in range(1, 4): hoar_growl(i)
    hoar_roar(); hoar_loop()
    for i in range(1, 4): hoar_step(i)
    for i in range(1, 3): brood_click(i)
    brood_screech()
    foundation_ambience(); cave_ambience(); cave_stream()
    for i in range(1, 4): cave_drip(i)
    for i in range(1, 3): cave_rock(i)
    for i in range(1, 4): forest_bird(i)
    for i in range(1, 3): forest_branch(i)
    for i in range(1, 4): fnd_clank(i)
    for i in range(1, 4): splat(i)
    frost(); web_shoot(); web_hit(); shift(); ping()
