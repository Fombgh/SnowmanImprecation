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
CLAV = V(.03,.0,1.43)
S, E, W = V(.28,0,1.39), V(.43,.02,1.08), V(.53,-.01,.80)       # shoulder, elbow, wrist
H, K, A = V(.11,0,.90), V(.135,-.02,.50), V(.14,.03,.09)          # hip, knee, ankle
BALL, TOE = V(.15,-.11,.04), V(.16,-.26,.006)

# hand frame
D = nrm(W - E)                                   # along the hand
_n0 = V(-1, 0, 0)
N = nrm(_n0 - (_n0 @ D) * D)                     # palm normal (towards the thigh)
SIDE = nrm(np.cross(D, N))                       # across the knuckles
if SIDE[1] > 0: SIDE = -SIDE                     # +SIDE points to the front (index side)
PALM = W + .085 * D
FINGERS = []                                     # name, knuckle, mid, tip, claw tip
for name, s, spread, l1, l2 in [('Index', .036, .18, .072, .068), ('Middle', .012, .05, .082, .076),
                                ('Ring', -.012, -.07, .076, .070), ('Pinky', -.035, -.20, .060, .056)]:
    k = PALM + SIDE * s + N * .004
    d1 = nrm(D + SIDE * spread + N * .22)
    m = k + d1 * l1
    d2 = nrm(d1 + N * .30)
    t = m + d2 * l2
    d3 = nrm(d2 + N * .35)
    FINGERS.append((name, k, m, t, t + d3 * .05))
_tb = W + .022 * D + SIDE * .034 + N * .014
_td = nrm(D * .55 + SIDE * .65 + N * .45)
_tm = _tb + _td * .052
_td2 = nrm(_td + N * .35 - SIDE * .15)
_tt = _tm + _td2 * .046
FINGERS.append(('Thumb', _tb, _tm, _tt, _tt + nrm(_td2 + N * .3) * .042))

# cloak / halo / hat
HALO_C, HALO_R = V(0, .34, 1.65), .30
HAT_BASE = V(-.012, .004, 1.692)                 # centre of the hat's crown bottom
HAT_TILT = (-8.0, -13.0)                         # degrees about x (back) and y (towards his right)
