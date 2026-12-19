"""Armour: jagged dark plate over the body, as distance fields (left side; the right is mirrored in build.py).
Gauntlets, vambraces with elbow spikes, layered spiked pauldrons (over the mantle), a breastplate, greaves + sabatons."""
import numpy as np
from layout import *
from sculpt import ln, smin, smax, rc, el, sph, lerp, body, hand

def cone(p, a, b, r): return rc(p, a, b, r, 0.)

def gauntlet(p):
    d = hand(p) - .0045
    for name, k, m, t, c in FINGERS:                                   # overlapping finger plates
        d = smin(d, rc(p, lerp(k, m, .18), lerp(k, m, .82), .0182, .0172), .002)
        d = smin(d, rc(p, lerp(m, t, .15), lerp(m, t, .8), .0158, .0135), .002)
        d = smin(d, el(p, k - N * .006, (.016, .016, .016)), .003)     # knuckle guards
    back = W + .045 * D - N * .016                                     # plate over the back of the hand
    d = smin(d, rc(p, W - N * .012, PALM - N * .013, .036, .032, flat=(N, .32)), .004)
    for s in (-.018, 0, .018):                                         # ridges
        d = smin(d, rc(p, W + SIDE * s - N * .029, PALM + SIDE * s * 1.2 - N * .026, .0035, .003), .003)
    d = smin(d, rc(p, W - .075 * D, W + .006 * D, .052, .058), .004)    # flared cuff
    out = nrm(-N + V(0, .4, 0))
    for s in (-.02, .02):
        d = smin(d, cone(p, W - .07 * D + SIDE * s - N * .045, W - .12 * D + SIDE * s - N * .07 + out * .01, .009), .003)
    return d

def vambrace(p):
    a, b = lerp(E, W, .12), lerp(E, W, .9)
    d = rc(p, a, b, .079, .052)
    out = nrm(np.cross(nrm(W - E), V(0, 1, 0))); out = out if out[0] > 0 else -out    # outer side
    back = V(0, 1, 0)
    for s in (-.5, 0, .5):                                             # ridges along the outer face
        off = out * .07 + back * .03 * s
        d = smin(d, rc(p, a + off * 1.02, b + off * .7, .0055, .004), .004)
    for i, t in enumerate((.3, .5, .7)):                               # jagged spikes up the ridge
        base = lerp(a, b, t) + out * (.075 - .022 * t)
        d = smin(d, cone(p, base, base + out * .05 + back * .03 - nrm(W - E) * .03, .012 - .002 * i), .004)
    cop = E + back * .045 + out * .02                                  # elbow cop and its spike
    d = smin(d, el(p, cop, (.06, .055, .06)), .012)
    d = smin(d, cone(p, cop + back * .04, cop + back * .17 + out * .04 + V(0, 0, .03), .024), .006)
    return d

PC_ = V(.37, .0, 1.43)
def pauldron(p):
    x, y, z = p.T; d = None
    for i in range(3):                                                 # three layered lames, stepping down the arm
        c = PC_ + V(.025 * i, 0, -.045 * i)
        e = np.abs(el(p, c, (.16 - .012 * i, .17 - .01 * i, .11 - .008 * i))) - .0075
        e = smax(e, (c[2] - .03 - .02 * i) - z, .006)                  # only the upper part
        e = smax(e, .24 + .03 * i - x, .006)                           # not over the neck
        saw = np.abs(((np.arctan2(y, x - c[0]) * 4 / np.pi) % 2) - 1) * .03
        e = smax(e, (c[2] - .01 - .02 * i + saw) - z, .004)            # jagged lower edge
        d = e if d is None else smin(d, e, .004)
    for i, (dx, dy, dz, L) in enumerate([(.05, 0, .1, .2), (.11, .07, .06, .15), (.11, -.07, .06, .15), (.15, 0, .0, .13)]):
        b0 = PC_ + V(dx * .5, dy * .5, .085)
        d = smin(d, cone(p, b0, b0 + nrm(V(dx, dy, dz)) * L, .026 - .003 * i), .008)
    d = smin(d, rc(p, PC_ + V(-.1, 0, .1), PC_ + V(.12, 0, .07), .012, .01), .006)   # crest
    return d

def breastplate(p):
    p2 = p.copy(); p2[:, 0] = np.abs(p2[:, 0]); x, y, z = p2.T
    d = body(p) - .012
    d = smax(d, np.maximum(np.maximum(x - .24, z - 1.47), 1.1 - z), .01)
    d = smin(d, rc(p2, (0, -.152, 1.45), (0, -.118, 1.1), .011, .009), .006)          # keel
    for zz in (1.215, 1.16):                                                           # lames
        d = smin(d, rc(p2, (0, -.12, zz), (.17, -.07, zz + .01), .006, .005), .006)
    d = smin(d, rc(p2, (.02, -.16, 1.44), (.2, -.11, 1.44), .007, .006), .006)         # collar edge
    for (rx, rz) in ((.06, 1.42), (.13, 1.40), (.06, 1.24), (.12, 1.23)):              # rivets
        d = smin(d, sph(p2, (rx, -.165 + rx * .3, rz), .0065), .002)
    return d

def greave(p):
    d = rc(p, lerp(K, A, .02), lerp(K, A, .93), .074, .052)
    d = smin(d, el(p, K + V(0, -.06, .01), (.06, .04, .055)), .012)                   # knee cop
    d = smin(d, cone(p, K + V(0, -.09, .03), K + V(0, -.17, .1), .018), .006)
    d = smin(d, rc(p, A, BALL, .056, .05), .01)                                        # sabaton
    d = smin(d, rc(p, BALL, TOE + V(0, -.03, 0), .05, .022, flat=((0, 0, 1), .6)), .01)
    for t in (.25, .55, .8):                                                           # lames over the foot
        c = lerp(A, TOE, t)
        d = smin(d, rc(p, c + V(-.045, 0, .03 - .02 * t), c + V(.045, 0, .03 - .02 * t), .006, .006), .004)
    d = smax(d, -p[:, 2] + .001, .003)
    return d

def mirror(fn):
    return lambda p: fn(p * np.array([-1, 1, 1], np.float32))

def armored(p):
    """the body with the armour the cloth must clear (not the pauldrons, which sit on top of the mantle)"""
    d = np.minimum(body(p), breastplate(p))
    for fn in (vambrace, greave, gauntlet):
        d = np.minimum(d, np.minimum(fn(p), mirror(fn)(p)))
    return d

_hp = np.array([q for f in FINGERS for q in f[1:]] + [W - .14 * D])
PARTS = {   # name: (fn, lo, hi, voxel at PC)
    'gauntlet': (gauntlet, _hp.min(0) - .07, _hp.max(0) + .07, .0011),
    'vambrace': (vambrace, np.minimum(E, W) - V(.14, .12, .05), np.maximum(E, W) + V(.16, .26, .1), .0017),
    'pauldron': (pauldron, PC_ - V(.17, .2, .16), PC_ + V(.32, .2, .32), .0018),
    'breast': (breastplate, V(-.27, -.2, 1.08), V(.27, .2, 1.5), .0022),
    'greave': (greave, V(.03, -.33, -.01), V(.24, .15, .62), .0018),
}
