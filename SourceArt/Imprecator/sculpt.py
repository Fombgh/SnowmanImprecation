"""Sculpt: the Imprecator's body and hand as signed-distance fields, meshed with marching cubes.
python sculpt.py [pc|quest|all]  ->  out/sculpt_<lod>.npz"""
import sys, os, numpy as np
from skimage.measure import marching_cubes
from layout import *

def ln(v): return np.sqrt((v * v).sum(-1))
def smin(a, b, k):
    h = np.clip(.5 + .5 * (b - a) / k, 0, 1); return b * (1 - h) + a * h - k * h * (1 - h)
def smax(a, b, k): return -smin(-a, -b, k)
def rc(p, a, b, ra, rb, flat=None):
    a = np.asarray(a, F); b = np.asarray(b, F); d = b - a
    t = np.clip(((p - a) @ d) / (d @ d), 0, 1); q = p - a - t[:, None] * d
    if flat is not None:
        ax = nrm(np.asarray(flat[0], F)); s = flat[1]; q = q + (q @ ax)[:, None] * ax * (1 / s - 1)
        return (ln(q) - (ra + (rb - ra) * t)) * s
    return ln(q) - (ra + (rb - ra) * t)
def el(p, c, r):
    q = p - np.asarray(c, F); r = np.asarray(r, F)
    k0 = ln(q / r); k1 = ln(q / (r * r)) + 1e-6; return k0 * (k0 - 1) / k1
def sph(p, c, r): return ln(p - np.asarray(c, F)) - r
def lerp(a, b, t): return a + (b - a) * t

def body(p):
    p = p.copy(); p[:, 0] = np.abs(p[:, 0]); z = p[:, 2]
    d = el(p, (0, .015, .955), (.15, .115, .10))                          # pelvis
    d = smin(d, el(p, (0, 0, 1.08), (.14, .10, .12)), .05)               # narrow waist
    d = smin(d, el(p, (0, .01, 1.26), (.22, .14, .17)), .05)            # ribcage
    d = smin(d, el(p, (.095, -.082, 1.30), (.11, .065, .08)), .03)        # pecs
    d = smin(d, el(p, (.155, .04, 1.22), (.095, .08, .15)), .04)          # lats
    for zz in (1.165, 1.10, 1.035):                                        # abs
        d = smin(d, el(p, (.034, -.084, zz), (.034, .016, .03)), .025)
    d = smin(d, el(p, (.065, -.045, .99), (.06, .045, .075)), .03)            # obliques
    d = smin(d, rc(p, (0, .03, 1.45), (.25, .03, 1.42), .085, .06), .05)  # traps
    d = smin(d, rc(p, NECK0 - V(0, 0, .04), NECK1 + V(0, 0, .02), .085, .065), .04)
    d = smin(d, el(p, (.29, 0, 1.385), (.105, .095, .10)), .04)          # deltoids
    # arm
    d = smin(d, rc(p, S, E, .09, .065), .03)
    d = smin(d, rc(p, lerp(S, E, .22) + V(0, -.02, 0), lerp(S, E, .7) + V(0, -.032, 0), .075, .058), .025)   # biceps
    d = smin(d, rc(p, lerp(S, E, .15) + V(.008, .026, 0), lerp(S, E, .65) + V(.004, .032, 0), .07, .05), .025)  # triceps
    d = smin(d, rc(p, E, W, .07, .042), .02)
    d = smin(d, rc(p, lerp(E, W, .08) + V(.014, -.006, 0), lerp(E, W, .5) + V(.01, -.004, 0), .07, .045), .02)  # forearm
    # leg
    d = smin(d, rc(p, H, K, .12, .07), .05)
    d = smin(d, rc(p, lerp(H, K, .15) + V(.01, -.03, 0), lerp(H, K, .78) + V(0, -.03, 0), .085, .06), .03)   # quads
    d = smin(d, el(p, (.09, .085, .93), (.10, .075, .09)), .04)           # glutes
    d = smin(d, el(p, K + V(0, -.048, .005), (.042, .03, .04)), .02)      # knee
    d = smin(d, rc(p, K, A, .065, .04), .02)
    d = smin(d, rc(p, K + V(0, .032, -.06), lerp(K, A, .5) + V(0, .04, 0), .065, .045), .03)                   # calves
    d = smin(d, el(p, (.13, .05, .042), (.045, .05, .042)), .03)           # heel
    d = smin(d, rc(p, A, BALL, .045, .04), .025)
    d = smin(d, rc(p, BALL, TOE, .04, .022, flat=((0, 0, 1), .6)), .015)                          # long pointed foot
    d = smax(d, -z, .004)                                                   # flat on the floor
    return d

def skull(p):
    """his head is a skull: cranium, temporal hollows, brow, deep sockets, nasal cavity, cheekbones, upper jaw"""
    p = p.copy(); p[:, 0] = np.abs(p[:, 0]); z = p[:, 2]
    d = el(p, (0, .012, 1.636), (.112, .132, .118))                                 # cranium
    d = smin(d, el(p, (0, .07, 1.615), (.09, .07, .09)), .03)                        # occipital
    d = smax(d, -el(p, (.122, -.03, 1.60), (.03, .055, .042)), .02)                  # temporal hollows
    d = smin(d, el(p, (0, -.072, 1.558), (.074, .058, .05)), .03)                    # upper jaw (maxilla)
    d = smin(d, rc(p, (0, -.114, 1.657), (.082, -.098, 1.652), .021, .017), .016)    # brow ridge
    d = smin(d, rc(p, (.068, -.098, 1.586), (.108, -.045, 1.584), .017, .013), .012) # cheekbones
    d = smin(d, rc(p, (.108, -.045, 1.584), (.108, .01, 1.598), .012, .009), .01)    # zygomatic arch
    d = smax(d, -el(p, (.078, -.062, 1.538), (.03, .04, .03)), .014)                 # hollow cheeks
    d = smax(d, -el(p, (.044, -.128, 1.608), (.036, .055, .033)), .008)              # eye sockets
    d = smax(d, -el(p, (.009, -.13, 1.566), (.011, .045, .024)), .004)               # nasal cavity
    d = smax(d, -el(p, (0, -.13, 1.588), (.006, .045, .014)), .004)
    d = smax(d, -el(p, (0, -.11, 1.498), (.08, .06, .016)), .006)                    # flat under the teeth
    return d

def mandible(p):
    p = p.copy(); p[:, 0] = np.abs(p[:, 0])
    d = rc(p, (0, -.097, 1.462), (.058, -.074, 1.466), .018, .016)                    # chin bar
    d = smin(d, rc(p, (.058, -.074, 1.466), (.088, -.012, 1.474), .016, .014), .01)   # jaw body
    d = smin(d, rc(p, (.088, -.012, 1.474), (.096, .004, 1.552), .014, .01), .012)    # ramus
    d = smin(d, el(p, (0, -.104, 1.452), (.026, .016, .016)), .01)                    # chin
    d = smin(d, sph(p, (.096, .004, 1.555), .013), .006)                              # condyle
    return d

def hand(p):
    """the left hand (x > 0) with a stub of forearm that stays inside the body mesh"""
    d = rc(p, W - .07 * D, W + .01 * D, .04 * .92, .04 * .92)
    d = smin(d, rc(p, W + .004 * D, PALM, .046, .043, flat=(N, .5)), .012)
    for name, k, m, t, c in FINGERS:
        th = name == 'Thumb'
        d = smin(d, rc(p, PALM - .03 * D if not th else W, k, .015, .0145, flat=(N, .6)), .008)
        d = smin(d, rc(p, k, m, .016 if th else .0145, .013), .006)
        d = smin(d, rc(p, m, t, .013, .0095), .004)
        d = smin(d, sph(p, k - N * .002, .017), .004)                      # knuckles
        d = smin(d, sph(p, m - N * .002, .0138), .003)
    return d

def mesh(fn, lo, hi, h, chunk=24):
    lo = np.asarray(lo, F); hi = np.asarray(hi, F)
    n = np.ceil((hi - lo) / h).astype(int) + 1
    xs, ys, zs = [lo[i] + np.arange(n[i], dtype=F) * h for i in range(3)]
    vol = np.empty(n, F)
    X, Y = np.meshgrid(xs, ys, indexing='ij')
    for k0 in range(0, n[2], chunk):
        zz = zs[k0:k0 + chunk]
        P = np.stack(np.broadcast_arrays(X[..., None], Y[..., None], zz[None, None, :]), -1).reshape(-1, 3)
        vol[:, :, k0:k0 + chunk] = fn(P).reshape(n[0], n[1], len(zz))
    v, f, _, _ = marching_cubes(vol, 0, spacing=(h, h, h))
    return (v + lo).astype(F), f[:, ::-1].astype(np.int32)

if __name__ == '__main__':
    lods = {'pc': (.0034, .0015), 'quest': (.006, .0026)}
    which = sys.argv[1] if len(sys.argv) > 1 else 'all'
    os.makedirs('out', exist_ok=True)
    pts = np.array([q for f in FINGERS for q in f[1:]] + [W - .08 * D])
    hlo, hhi = pts.min(0) - .03, pts.max(0) + .03
    for lod, (hb, hh) in lods.items():
        if which not in ('all', lod): continue
        bv, bf = mesh(body, (-.63, -.31, -.01), (.63, .18, 1.75), hb)
        hv, hf = mesh(hand, hlo, hhi, hh)
        sv, sf = mesh(skull, (-.15, -.17, 1.47), (.15, .17, 1.77), hh)
        mv, mf = mesh(mandible, (-.12, -.13, 1.42), (.12, .03, 1.58), hh)
        np.savez(f'out/sculpt_{lod}.npz', body_v=bv, body_f=bf, hand_v=hv, hand_f=hf, skull_v=sv, skull_f=sf, jaw_v=mv, jaw_f=mf)
        print(lod, 'body', len(bf), 'hand', len(hf), 'skull', len(sf), 'jaw', len(mf))
