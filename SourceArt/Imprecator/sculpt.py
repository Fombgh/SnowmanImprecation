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
    # head
    hd = el(p, HEADC, (.115, .12, .128))
    hd = smin(hd, el(p, (0, -.04, 1.535), (.095, .085, .07)), .03)         # jaw
    hd = smin(hd, el(p, (.045, -.098, 1.642), (.05, .02, .016)), .02)      # brow ridge
    hd = smin(hd, el(p, (.075, -.07, 1.575), (.03, .025, .035)), .02)      # cheekbones
    hd = smax(hd, -el(p, (0, -.122, 1.535), (.088, .035, .011)), .006)     # mouth slit
    hd = smax(hd, -sph(p, (.042, -.112, 1.612), .017), .008)               # eye sockets
    d = smin(d, hd, .03)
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
        np.savez(f'out/sculpt_{lod}.npz', body_v=bv, body_f=bf, hand_v=hv, hand_f=hf)
        print(lod, 'body', len(bf), 'hand', len(hf))
