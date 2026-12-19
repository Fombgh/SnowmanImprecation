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

# ---- the skull: modelled in real anatomical metres in its own frame (origin mid-braincase, x side, -y front, z up),
# then scaled by SK and placed at SKO
SKO, SK = V(0, -.005, 1.633), 1.22
def _loc(p): return (p - SKO) / SK

def skull_local(p):
    p = p.copy(); p[:, 0] = np.abs(p[:, 0]); z = p[:, 2]
    d = el(p, (0, .012, .02), (.071, .094, .078))                                   # braincase
    d = smin(d, el(p, (0, -.045, .028), (.062, .05, .062)), .02)                    # frontal bone
    d = smin(d, el(p, (0, .05, -.035), (.058, .06, .04)), .02)                       # cranial base
    d = smax(d, -el(p, (.076, -.035, -.006), (.016, .036, .034)), .012)              # temporal fossa
    d = smin(d, el(p, (0, -.07, -.062), (.046, .042, .044)), .018)                   # face
    d = smin(d, el(p, (.047, -.07, -.043), (.014, .02, .016)), .014)                # cheekbone
    d = smin(d, rc(p, (.056, -.06, -.042), (.068, -.012, -.036), .0068, .006), .006) # zygomatic arch
    d = smin(d, rc(p, (.068, -.012, -.036), (.066, .006, -.03), .006, .006), .006)
    d = smin(d, el(p, (.052, .026, -.062), (.009, .011, .017)), .008)                # mastoid
    arch = [(0, -.098), (.018, -.093), (.028, -.08), (.032, -.06), (.033, -.04)]      # upper tooth row ridge
    for (x0, y0), (x1, y1) in zip(arch, arch[1:]):
        d = smin(d, rc(p, (x0, y0, -.087), (x1, y1, -.087), .0105, .0105), .008)
    d = smax(d, -el(p, (.024, -.099, -.068), (.012, .012, .013)), .008)              # canine fossa
    d = smax(d, -el(p, (.044, -.074, -.076), (.013, .02, .014)), .01)                # hollow under the cheekbone
    # brow: a heavy ridge slanting down to the glabella, the sockets in deep shadow under it
    d = smin(d, rc(p, (.052, -.078, -.003), (.004, -.093, -.013), .0082, .0098), .015)
    d = smin(d, el(p, (0, -.093, -.012), (.013, .01, .012)), .008)
    # orbits: rounded-square openings that narrow into cones
    d = smax(d, -el(p, (.032, -.098, -.028), (.0195, .03, .0165)), .0035)
    d = smax(d, -rc(p, (.031, -.09, -.027), (.022, -.04, -.022), .016, .007), .004)
    # nose: nasal bones above a pear-shaped opening, and the nasal spine
    d = smin(d, rc(p, (0, -.093, -.021), (0, -.104, -.037), .0058, .005), .004)
    d = smax(d, -el(p, (0, -.106, -.057), (.0118, .03, .0172)), .0025)
    d = smax(d, -el(p, (0, -.103, -.04), (.0062, .03, .0105)), .0025)
    d = smin(d, sph(p, (0, -.104, -.0745), .0028), .002)
    d = smax(d, -.0965 - z, .003)                                                  # the palate's underside
    return d

def mandible_local(p):
    p = p.copy(); p[:, 0] = np.abs(p[:, 0]); z = p[:, 2]
    arch = [(0, -.09), (.019, -.086), (.031, -.073), (.041, -.047), (.047, -.012)]
    d = None
    for (x0, y0), (x1, y1) in zip(arch, arch[1:]):
        for zz, r in ((-.113, .0082), (-.128, .0105)):                                # tall jaw body
            e = rc(p, (x0, y0, zz), (x1, y1, zz), r, r); d = e if d is None else smin(d, e, .006)
    d = smin(d, el(p, (0, -.088, -.136), (.017, .011, .013)), .008)                  # chin
    d = smin(d, rc(p, (.013, -.091, -.141), (0, -.095, -.143), .006, .006), .006)     # mental protuberance
    d = smin(d, rc(p, (.047, -.008, -.13), (.052, .006, -.076), .0085, .0075, flat=((1, 0, 0), .55)), .008)   # ramus
    d = smin(d, rc(p, (.046, -.02, -.108), (.044, -.028, -.079), .0055, .0035, flat=((1, 0, 0), .6)), .004)   # coronoid
    d = smin(d, el(p, (.053, .007, -.072), (.008, .006, .0055)), .004)                # condyle
    d = smax(d, z + .1035, .002)                                                    # flat tooth row
    return d

def skull(p): return skull_local(_loc(p)) * SK
def mandible(p): return mandible_local(_loc(p)) * SK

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
        out = dict(body=(bv, bf), hand=(hv, hf))
        import armor
        fine = .00085 if lod == 'pc' else .0017
        out['skull'] = mesh(skull, (-.11, -.15, 1.44), (.11, .155, 1.765), fine)
        out['jaw'] = mesh(mandible, (-.08, -.13, 1.43), (.08, .03, 1.56), fine)
        for name, (fn, lo_, hi_, h_) in armor.PARTS.items():
            out[name] = mesh(fn, lo_, hi_, h_ * (1 if lod == 'pc' else 1.9))
        np.savez(f'out/sculpt_{lod}.npz', **{f'{k}_v': v[0] for k, v in out.items()}, **{f'{k}_f': v[1] for k, v in out.items()})
        print(lod, {k: len(v[1]) for k, v in out.items()})
