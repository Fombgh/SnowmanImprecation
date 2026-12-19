"""Imprecator layout shared by the sculpt and the rig. Design units (head top ~1.70), Blender axes:
x = his left, -y = front, z = up. build.py scales everything by SCALE so the hat top lands at HEIGHT metres."""
import numpy as np
F = np.float32
HEIGHT = 15.75            # 1.5x ShardBorn (10.5 m); Singularity is ~9.5 m

def V(*a): return np.array(a, F)
def nrm(v): return v / np.linalg.norm(v)

# torso / head
PELVIS, WAIST, CHEST, NECK0, NECK1, HEADC = V(0,0,.95), V(0,0,1.06), V(0,0,1.21), V(0,.005,1.40), V(0,0,1.50), V(0,-.005,1.60)
HEAD_TOP = 1.728
# left side (x > 0); the right side is mirrored
CLAV = V(.03,.0,1.44)
S, E, W = V(.30,0,1.385), V(.41,.03,1.08), V(.47,0,.80)       # shoulder, elbow, wrist
H, K, A = V(.115,0,.90), V(.13,-.02,.50), V(.13,.03,.09)          # hip, knee, ankle
BALL, TOE = V(.135,-.085,.032), V(.14,-.15,.022)

# hand frame
D = nrm(W - E)                                   # along the hand
_n0 = V(-1, 0, 0)
N = nrm(_n0 - (_n0 @ D) * D)                     # palm normal (towards the thigh)
SIDE = nrm(np.cross(D, N))                       # across the knuckles
if SIDE[1] > 0: SIDE = -SIDE                     # +SIDE points to the front (index side)
PALM = W + .075 * D
FINGERS = []                                     # name, knuckle, mid, tip, claw tip
for name, s, spread, l1, l2 in [('Index', .038, .16, .056, .050), ('Middle', .013, .05, .062, .056),
                                ('Ring', -.013, -.07, .058, .052), ('Pinky', -.037, -.18, .046, .042)]:
    k = PALM + SIDE * s + N * .004
    d1 = nrm(D + SIDE * spread + N * .22)
    m = k + d1 * l1
    d2 = nrm(d1 + N * .30)
    t = m + d2 * l2
    d3 = nrm(d2 + N * .35)
    FINGERS.append((name, k, m, t, t + d3 * .04))
_tb = W + .02 * D + SIDE * .036 + N * .016
_td = nrm(D * .55 + SIDE * .65 + N * .45)
_tm = _tb + _td * .046
_td2 = nrm(_td + N * .35 - SIDE * .15)
_tt = _tm + _td2 * .04
FINGERS.append(('Thumb', _tb, _tm, _tt, _tt + nrm(_td2 + N * .3) * .042))

# cloak / halo / hat
HALO_C, HALO_R = V(0, .34, 1.65), .30
HAT_BASE = V(-.012, .004, 1.692)                 # centre of the hat's crown bottom
HAT_TILT = (-8.0, -13.0)                         # degrees about x (back) and y (towards his right)
