"""Build the Imprecator: meshes, cloak, hat, pin, halo, textures, rig, weights, animations, glTF.
python sculpt.py && python build.py pc && python build.py quest     (Blender 5 as a Python module: pip install bpy)
Writes out/Imprecator_PCVR.glb or out/Imprecator_Quest.glb, plus out/Imprecator_<lod>.blend for render.py."""
import sys, os, math, numpy as np
import bpy, bmesh
from mathutils import Matrix, Vector, Quaternion
from layout import *
import sculpt
from textures import cloak_texture, lining_texture

LOD = sys.argv[1] if len(sys.argv) > 1 else 'pc'
Q = LOD == 'quest'
BUDGET = dict(body=7000, hand=1000, ring=24, cloak=(44, 26), outline=.0055) if Q else \
         dict(body=18000, hand=2800, ring=48, cloak=(72, 40), outline=.0045)
TEX = 1024 if Q else 2048
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'out')
os.makedirs(OUT, exist_ok=True)
SCALE = None   # set after the hat is built (hat top -> HEIGHT metres)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

def ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

# ------------------------------------------------------------------ materials
def mat(name, base, rough=.5, emit=None, strength=0., metal=0., cull=True, tex=None, etex=None):
    m = bpy.data.materials.new(name); m.use_nodes = True; m.use_backface_culling = cull
    nt = m.node_tree; p = nt.nodes['Principled BSDF']
    p.inputs['Base Color'].default_value = (*base, 1); p.inputs['Roughness'].default_value = rough
    p.inputs['Metallic'].default_value = metal
    if emit is not None:
        p.inputs['Emission Color'].default_value = (*emit, 1); p.inputs['Emission Strength'].default_value = strength
    for img, sock in ((tex, 'Base Color'), (etex, 'Emission Color')):
        if img is not None:
            n = nt.nodes.new('ShaderNodeTexImage'); n.image = img; nt.links.new(n.outputs['Color'], p.inputs[sock])
    return m

def image(name, arr):
    from PIL import Image
    path = os.path.join(OUT, f'{name}_{LOD}.png')
    Image.fromarray((np.clip(arr, 0, 1) ** (1 / 2.2) * 255 + .5).astype(np.uint8)).save(path)
    img = bpy.data.images.load(path); img.pack(); return img

M = dict(
    body=mat('Imprecator_Body', (.006, .006, .007), .55),
    claw=mat('Imprecator_Claw', (.030, .030, .034), .18),
    outline=mat('Imprecator_Outline', (1, 1, 1), 1., (1, 1, 1), 1.6),
    cloak=mat('Imprecator_Cloak', (.92, .92, .9), .72, tex=image('Imprecator_Cloak', cloak_texture(TEX, TEX // 2))),
    lining=mat('Imprecator_Lining', (0, 0, 0), .9, (1, 1, 1), 2.5,
               etex=image('Imprecator_Lining', lining_texture(TEX // 2, TEX // 4))),
    teeth=mat('Imprecator_Teeth', (.94, .93, .88), .3, (.94, .93, .88), .18),
    eyes=mat('Imprecator_Eyes', (1, 1, 1), .2, (1, 1, 1), 12.),
    hat=mat('Imprecator_Hat', (.95, .95, .94), .45),
    band=mat('Imprecator_HatBand', (.012, .012, .014), .3),
    pin=mat('Imprecator_Pin', (.012, .012, .014), .15, metal=.2),
    gold=mat('Imprecator_PinRing', (1, .9, .62), .2, (1, .9, .62), 3.5, metal=1.),
    halo=mat('Imprecator_Halo', (1, 1, 1), .3, (1, .97, .9), 4.5),
)

# ------------------------------------------------------------------ mesh helpers
def obj_from(name, v, f, mats, mi=None, uv=None, smooth=True):
    me = bpy.data.meshes.new(name); me.from_pydata([tuple(map(float, p)) for p in v], [], [tuple(map(int, x)) for x in f])
    for m in mats: me.materials.append(M[m])
    if mi is not None: me.polygons.foreach_set('material_index', np.asarray(mi, np.int32))
    if uv is not None:
        lay = me.uv_layers.new(name='UVMap'); li = np.zeros(len(me.loops), np.int32)
        me.loops.foreach_get('vertex_index', li); lay.data.foreach_set('uv', np.asarray(uv, np.float32)[li].ravel())
    me.polygons.foreach_set('use_smooth', np.full(len(me.polygons), smooth))
    me.update()
    o = bpy.data.objects.new(name, me); scene.collection.objects.link(o); return o

def bake(o, mods):
    for kind, kw in mods:
        m = o.modifiers.new(kind, kind)
        for k, val in kw.items(): setattr(m, k, val)
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    old = o.data; o.modifiers.clear(); o.data = me; bpy.data.meshes.remove(old); me.name = o.name
    return o

def verts(o):
    a = np.zeros(len(o.data.vertices) * 3, np.float32); o.data.vertices.foreach_get('co', a); return a.reshape(-1, 3)
def set_verts(o, p):
    o.data.vertices.foreach_set('co', np.asarray(p, np.float32).ravel()); o.data.update()
def vnormals(o):
    a = np.zeros(len(o.data.vertices) * 3, np.float32); o.data.vertex_normals.foreach_get('vector', a); return a.reshape(-1, 3)
def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)

def sculpted(v, f, name, target, flip=False):
    if flip:
        v = v * np.array([-1, 1, 1], np.float32); f = f[:, ::-1]
    o = obj_from(name, v, f, ['body'])
    bm = bmesh.new(); bm.from_mesh(o.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6); bm.to_mesh(o.data); bm.free()
    bake(o, [('SMOOTH', dict(factor=.5, iterations=2)), ('DECIMATE', dict(ratio=min(1., target / len(o.data.polygons))))])
    o.data.polygons.foreach_set('use_smooth', np.full(len(o.data.polygons), True))
    return o

def revolve(profile, n, mats_of=None):
    """profile: list of (r, z); returns verts, faces (closed fan caps where r == 0)"""
    v, f, mi = [], [], []
    rings = []
    for r, z in profile:
        if r == 0: rings.append([len(v)]); v.append((0, 0, z)); continue
        rings.append(list(range(len(v), len(v) + n)))
        v += [(r * math.cos(2 * math.pi * i / n), r * math.sin(2 * math.pi * i / n), z) for i in range(n)]
    for k in range(len(rings) - 1):
        a, b = rings[k], rings[k + 1]; m = mats_of(k) if mats_of else 0
        for i in range(n):
            j = (i + 1) % n
            if len(a) == 1: f.append((a[0], b[j], b[i]))
            elif len(b) == 1: f.append((a[i], a[j], b[0]))
            else: f.append((a[i], a[j], b[j], b[i]))
            mi.append(m)
    return np.array(v, np.float32), f, mi

def tube(path, radii, sides, tip=True):
    """a tapering tube along a polyline, ends capped (sharp tip if the last radius is 0)"""
    path = [np.asarray(p, np.float32) for p in path]; v, f = [], []
    up = np.array([0, 0, 1], np.float32)
    for i, (p, r) in enumerate(zip(path, radii)):
        d = nrm(path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)])
        a = np.cross(d, up); a = nrm(a) if np.linalg.norm(a) > 1e-4 else np.array([1, 0, 0], np.float32); b = np.cross(d, a)
        if r == 0: v.append(p); continue
        v += [p + r * (math.cos(2 * math.pi * k / sides) * a + math.sin(2 * math.pi * k / sides) * b) for k in range(sides)]
    nring = len(path) - (1 if radii[-1] == 0 else 0)
    for i in range(nring - 1):
        for k in range(sides):
            j = (k + 1) % sides; f.append((i * sides + k, i * sides + j, (i + 1) * sides + j, (i + 1) * sides + k))
    if radii[-1] == 0:
        t = len(v) - 1; i = nring - 1
        for k in range(sides): f.append((i * sides + k, i * sides + (k + 1) % sides, t))
    c = len(v); v.append(path[0]); f += [(c, (k + 1) % sides, k) for k in range(sides)]
    return np.array(v, np.float32), f

def place(v, R, t): return (np.asarray(v, np.float32) @ np.asarray(R, np.float32).T) + np.asarray(t, np.float32)
def rotm(rx=0, ry=0, rz=0):
    return np.array(Matrix.Rotation(math.radians(rz), 3, 'Z') @ Matrix.Rotation(math.radians(ry), 3, 'Y') @ Matrix.Rotation(math.radians(rx), 3, 'X'))
def frame(z):
    """rotation whose local z is the given direction"""
    z = nrm(np.asarray(z, np.float32)); x = np.cross([0, 0, 1], z) if abs(z[2]) < .95 else np.cross([0, 1, 0], z); x = nrm(x)
    return np.stack([x, np.cross(z, x), z], 1)

# ------------------------------------------------------------------ body + hands
S0 = np.load(os.path.join(OUT, f'sculpt_{LOD}.npz'))
body = sculpted(S0['body_v'], S0['body_f'], 'Body', BUDGET['body'])
handL = sculpted(S0['hand_v'], S0['hand_f'], 'Hand_L', BUDGET['hand'])
handR = sculpted(S0['hand_v'], S0['hand_f'], 'Hand_R', BUDGET['hand'], flip=True)

# claws: curved, sharp, glossy
cv, cf, cbone = [], [], []
for side, sx in (('L', 1), ('R', -1)):
    for name, k, m, t, c in FINGERS:
        d0 = nrm(t - m); ctrl = t + d0 * np.linalg.norm(c - t) * .55
        pts = [(1 - s) ** 2 * t + 2 * (1 - s) * s * ctrl + s * s * c for s in np.linspace(-.12, 1, 7)]
        rr = [.0092 if name == 'Thumb' else .0084] * 2 + [.0076, .0063, .0046, .0025, 0]
        v, f = tube(pts, rr, 5 if Q else 7)
        v = v * np.array([sx, 1, 1], np.float32); f = [x[::-1] for x in f] if sx < 0 else f
        cf += [tuple(i + len(cv) for i in x) for x in f]; cv += list(v); cbone += [f'{name}2_{side}'] * len(v)
claws = obj_from('Claws', np.array(cv), cf, ['claw']); claw_bone = np.array(cbone)

# ------------------------------------------------------------------ teeth (a curtain of long fangs)
rng = np.random.default_rng(7)
tv, tf = [], []
n_teeth = 13
for i in range(n_teeth):
    a = math.radians(-62 + 124 * i / (n_teeth - 1))
    base = np.array([.086 * math.sin(a), -.042 - .083 * math.cos(a), 1.546], np.float32)
    centre = 1 - abs(i - (n_teeth - 1) / 2) / ((n_teeth - 1) / 2)
    L = .065 + .095 * centre ** .8 + rng.uniform(-.018, .018)
    lean = np.array([-.18 * math.sin(a) + rng.uniform(-.06, .06), .05, -1], np.float32)
    out = np.array([math.sin(a), -math.cos(a), 0], np.float32)
    pts = [base + lean * L * s + out * .012 * math.sin(math.pi * s) * (.6 + centre) for s in np.linspace(0, 1, 6)]
    w = .0062 + .002 * centre
    rr = [w, w * .95, w * .8, w * .58, w * .3, 0]
    v, f = tube(pts, rr, 4 if Q else 5)
    v = v * np.array([1, 1, 1], np.float32)
    # flatten across (blade-like) so they read as teeth not spikes
    c0 = base; dv = v - c0; v = c0 + dv - np.outer(dv @ out, out) * .45
    tf += [tuple(j + len(tv) for j in x) for x in f]; tv += list(v)
teeth = obj_from('Teeth', np.array(tv), tf, ['teeth'])

# ------------------------------------------------------------------ eyes (two pinpricks of light)
ev, ef = [], []
for sx, dz in ((1, .004), (-1, 0)):
    me = bmesh.new(); bmesh.ops.create_uvsphere(me, u_segments=10, v_segments=6, radius=.0078)
    for vv in me.verts: vv.co = Vector((vv.co.x + sx * .042, vv.co.y - .103, vv.co.z + 1.612 + dz))
    off = len(ev); ev += [tuple(vv.co) for vv in me.verts]; ef += [tuple(off + vv.index for vv in fc.verts) for fc in me.faces]; me.free()
eyes = obj_from('Eyes', np.array(ev), ef, ['eyes'])

# ------------------------------------------------------------------ hat (tall white top hat, black band)
n = BUDGET['ring']
prof = [(0, .262), (.072, .262), (.088, .256), (.092, .245), (.088, .15), (.086, .058), (.086, .056), (.085, .016), (.085, .014),
        (.095, .006), (.13, .005), (.152, .013), (.162, .026), (.166, .022), (.158, .006), (.135, -.004), (.095, -.006), (0, -.008)]
hv, hf, hmi = revolve(prof, n, lambda k: 1 if 5 <= k <= 6 else 0)
r = np.linalg.norm(hv[:, :2], axis=1); brim = r > .09
hv[brim, 1] *= .86                                                           # oval brim
hv[brim, 2] += .028 * (hv[brim, 0] / np.maximum(r[brim], 1e-6)) ** 2 * ss(.09, .16, r[brim])   # curled up at the sides
hat_R = rotm(HAT_TILT[0], HAT_TILT[1], 0)
hv = place(hv, hat_R, HAT_BASE)
hat = obj_from('Hat', hv, hf, ['hat', 'band'], hmi)
hat_up = hat_R @ np.array([0, 0, 1], np.float32)
HAT_TOP = hv[:, 2].max()

# ------------------------------------------------------------------ halo: ring, sun rays, all-seeing eye
gv, gf = [], []
def add(v, f):
    global gv, gf
    gf += [tuple(j + len(gv) for j in x) for x in f]; gv += list(v)
Rh = np.array([[1, 0, 0], [0, 0, -1], [0, 1, 0]], np.float32)   # local xy plane -> world xz plane (faces front)
ring_n = 48 if Q else 96
for rad, tubr in ((HALO_R, .0075), (HALO_R * .82, .0032), (HALO_R * .9, .0018)):
    pts = [np.array([rad * math.cos(2 * math.pi * k / ring_n), rad * math.sin(2 * math.pi * k / ring_n), 0]) for k in range(ring_n + 1)]
    v, f = tube(pts, [tubr] * (ring_n + 1), 5 if Q else 6); add(place(v, Rh, HALO_C), f)
for k in range(24):
    ang = 2 * math.pi * k / 24; deg = (math.degrees(ang) + 90) % 360            # 0 deg = straight up
    if 125 < deg < 235 or deg < 10 or deg > 350: continue                         # none at the bottom (cloak) or the top (eye)
    L = (.15 if k % 2 == 0 else .075) * (1.3 if k % 6 == 0 else 1)
    d = np.array([math.cos(ang), math.sin(ang), 0]); s = np.array([-d[1], d[0], 0])
    a, b = d * (HALO_R + .008), d * (HALO_R + .008 + L)
    w = .014 if k % 2 == 0 else .009
    v = np.array([a, a + d * L * .25 + s * w, b, a + d * L * .25 - s * w, a + d * L * .25 + [0, 0, .004], a + d * L * .25 - [0, 0, .004]])
    f = [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4), (1, 0, 5), (2, 1, 5), (3, 2, 5), (0, 3, 5)]
    add(place(v, Rh, HALO_C), f)
eye_c = np.array([0, HALO_R + .085, 0])
lens = [np.array([.065 * math.cos(t), .03 * math.sin(t) * (1 - .15 * math.cos(t) ** 2), 0]) + eye_c for t in np.linspace(0, 2 * math.pi, 25)[:-1]]
v, f = tube(lens + [lens[0]], [.0045] * 25, 5); add(place(v, Rh, HALO_C), f)                 # eyelid outline
me = bmesh.new(); bmesh.ops.create_uvsphere(me, u_segments=12, v_segments=8, radius=.017)
add(place([tuple(vv.co) + eye_c for vv in me.verts], Rh, HALO_C), [tuple(vv.index for vv in fc.verts) for fc in me.faces]); me.free()
for k in range(7):                                                                            # lashes of light
    t = math.pi * (.2 + .6 * k / 6); d = np.array([math.cos(t), math.sin(t), 0])
    a = eye_c + np.array([.065 * math.cos(t), .03 * math.sin(t), 0]); v, f = tube([a, a + d * .04], [.0038, 0], 4); add(place(v, Rh, HALO_C), f)
halo = obj_from('Halo', np.array(gv), gf, ['halo'])

# ------------------------------------------------------------------ cloak + collar
def theta_max(v): return np.radians(163 - 47 * ss(0, 1, v))
def cloak_point(u, v):
    th = theta_max(v) * (2 * u - 1); a = np.abs(th)
    VS = .12
    cap = v < VS
    t_c = np.clip(v / VS, 0, 1); s = np.sin(t_c * np.pi / 2)
    t = np.clip((v - VS) / (1 - VS), 0, 1)
    rx = np.where(cap, .13 + (.44 - .13) * s, .44 + .46 * t ** .9)
    ry = np.where(cap, .12 + (.26 - .12) * s, .26 + .32 * t ** 1.1)
    zb = .012 + .2 * (a / theta_max(1.)) ** 3
    z = np.where(cap, 1.53 - .12 * t_c ** 2.2, 1.41 + (zb - 1.41) * t)
    z = z + .028 * np.exp(-((a - 1.57) / .3) ** 2) * np.sin(np.pi * t_c) * cap              # squared-off shoulders
    yc = .01 + .07 * t
    fold = 1 + t ** 1.2 * (.05 * np.sin(th * 7.5 + .7) + .02 * np.sin(th * 17 + 2)) * (1 - ss(.85, 1, a / theta_max(v)) * .7)
    saw = np.abs(((th * 9 / np.pi) % 2) - 1) * 2 - 1
    z = z + .032 * ss(.84, 1, t) ** 2 * saw
    z = np.maximum(z, .004)
    return np.stack([rx * fold * np.sin(th), yc + ry * fold * np.cos(th), z], -1)

def collar_point(u, w):
    th = np.radians(125) * (2 * u - 1); a = np.abs(th) / np.radians(125)
    h = .18 * (1 - a ** 1.6) * (.86 + .14 * np.abs(np.cos(th * 3.5)) ** 3) + .015
    rx = .135 + .075 * w ** 1.4; ry = .125 + .075 * w ** 1.4
    return np.stack([rx * np.sin(th), .03 + ry * np.cos(th), 1.51 + h * w], -1)

def grid(fn, nu, nv, u0=0., u1=1., v0=0., v1=1.):
    U, Vv = np.meshgrid(np.linspace(0, 1, nu + 1), np.linspace(0, 1, nv + 1), indexing='ij')
    P = fn(U, Vv).reshape(-1, 3)
    uv = np.stack([u0 + (u1 - u0) * U, 1 - (v0 + (v1 - v0) * Vv)], -1).reshape(-1, 2)
    idx = lambda i, j: i * (nv + 1) + j
    f = [(idx(i, j), idx(i, j + 1), idx(i + 1, j + 1), idx(i + 1, j)) for i in range(nu) for j in range(nv)]
    return P, f, uv, np.stack([U.ravel(), Vv.ravel()], -1)

nu, nv = BUDGET['cloak']
cp, cfc, cuv, cparam = grid(cloak_point, nu, nv)
# keep the cloth off the body: push any vertex closer than 2 cm (design) out along the SDF gradient
for _ in range(4):
    d = sculpt.body(cp); bad = d < .02
    if not bad.any(): break
    e = 1e-3; g = np.stack([(sculpt.body(cp[bad] + np.eye(3, dtype=np.float32)[k] * e) - d[bad]) / e for k in range(3)], -1)
    cp[bad] += (g / np.linalg.norm(g, axis=1, keepdims=True)) * (.02 - d[bad])[:, None]
ku, kw = (18, 5) if Q else (36, 8)
lp, lf, luv, lparam = grid(collar_point, ku, kw, 0, 1, 0, .03)
COLLAR0 = len(cp)
P = np.concatenate([cp, lp]); Fc = cfc + [tuple(i + COLLAR0 for i in x)[::-1] for x in lf]
cloak = obj_from('Cloak', P, Fc, ['cloak', 'lining'], uv=np.concatenate([cuv, luv]))
# make sure the faces point outwards (away from the body axis)
c = np.array([np.mean([P[i] for i in f], 0) for f in Fc[:200]]); nn = np.array([np.cross(P[f[1]] - P[f[0]], P[f[3]] - P[f[0]]) for f in Fc[:200]])
if (np.sum(nn[:, :2] * c[:, :2], 1) < 0).mean() > .5: cloak.data.flip_normals()
pin_i = int(np.argmin(np.linalg.norm(cparam - [.045, .22], axis=1)))
pin_p = cp[pin_i]
pin_n = nrm(np.cross(cp[pin_i + 1] - cp[pin_i], cp[pin_i + nv + 1] - cp[pin_i]))
if pin_n[1] > 0: pin_n = -pin_n
param = np.concatenate([cparam, np.c_[lparam[:, 0], -1 - lparam[:, 1]]])   # collar rows get v < 0
bake(cloak, [('SOLIDIFY', dict(thickness=.011, offset=-1, use_rim=True, material_offset=1, material_offset_rim=0, use_even_offset=True))])
# solidify appends the shell after the original vertices
nv0 = len(P); cloak_param = np.concatenate([param, param])[:len(cloak.data.vertices)]

# ------------------------------------------------------------------ the hat pin (a black bowler on a ring of gold)
pv, pf, pmi = [], [], []
def padd(v, f, m):
    global pv, pf, pmi
    pf += [tuple(j + len(pv) for j in x) for x in f]; pv += list(v); pmi += [m] * len(f)
pn = 20 if Q else 36
v, f, _ = revolve([(0, .0), (.052, .0), (.056, .004), (.054, .009), (.046, .010), (.045, .007), (0, .007)], pn); padd(v, f, 1)  # gold badge
v, f, _ = revolve([(0, .0072), (.0455, .0072), (0, .0072)][:2] + [(0, .0074)], pn); padd(v, f, 2)                            # white enamel
bow = [(-.037, -.020), (.037, -.020), (.040, -.016), (.037, -.012), (.024, -.011)]
bow += [(.024 * math.cos(t), -.011 + .034 * math.sin(t) ** .9) for t in np.linspace(0, math.pi, 13)[1:-1]]
bow += [(-.024, -.011), (-.037, -.012), (-.040, -.016)]
nb = len(bow); bv = [(x, y, .0074) for x, y in bow] + [(x, y, .0125) for x, y in bow]
bf = [tuple(range(nb))[::-1], tuple(range(nb, 2 * nb))] + [(i, (i + 1) % nb, nb + (i + 1) % nb, nb + i) for i in range(nb)]
padd(bv, bf, 0)
bv = [(x * 1.05, y * 1.1 - .002, .0127) for x, y in bow[:5]]                                                                    # hat band
padd([(-.025, -.011, .0127), (.025, -.011, .0127), (.025, -.003, .0127), (-.025, -.003, .0127)], [(0, 1, 2, 3)], 1)
pv = np.array(pv, np.float32)
up = np.array([0, 0, 1], np.float32); yax = nrm(up - (up @ pin_n) * pin_n); xax = np.cross(yax, pin_n)
pin = obj_from('Pin', place(pv, np.stack([xax, yax, pin_n], 1), pin_p + pin_n * .002), pf, ['pin', 'gold', 'hat'], pmi)

# ------------------------------------------------------------------ outline shell (the white line from the drawings)
def outline_of(objs):
    vs, fs, off = [], [], 0
    for o in objs:
        o = o.copy(); o.data = o.data.copy(); scene.collection.objects.link(o)
        bake(o, [('DECIMATE', dict(ratio=.5))])                       # the line only needs the silhouette
        hull.append(o)
        p = verts(o) + vnormals(o) * BUDGET['outline']
        f = [tuple(pl.vertices)[::-1] for pl in o.data.polygons]
        vs.append(p); fs += [tuple(i + off for i in x) for x in f]; off += len(p)
    return obj_from('Outline', np.concatenate(vs), fs, ['outline'])
hull = []
outline = outline_of([body, handL, handR])
outline_src = np.concatenate([np.full(len(o.data.vertices), i) for i, o in enumerate(hull)])

# ------------------------------------------------------------------ skeleton
mir = lambda p: np.array([-p[0], p[1], p[2]], np.float32)
BONES = [  # name, head, tail, parent, deform
    ('Root', V(0, 0, 0), V(0, 0, .12), None, False),
    ('Hips', PELVIS, WAIST, 'Root', True),
    ('Spine', WAIST, CHEST, 'Hips', True),
    ('Chest', CHEST, NECK0, 'Spine', True),
    ('Neck', NECK0, NECK1, 'Chest', True),
    ('Head', NECK1, V(0, 0, HEAD_TOP), 'Neck', True),
    ('Jaw', V(0, -.03, 1.565), V(0, -.11, 1.53), 'Head', True),
    ('Hat', HAT_BASE, HAT_BASE + hat_up * .25, 'Head', True),
    ('Halo', HALO_C, HALO_C + V(0, .08, 0), 'Chest', True),
    ('CloakBack1', V(0, .24, 1.40), V(0, .30, .95), 'Chest', True),
    ('CloakBack2', V(0, .30, .95), V(0, .38, .48), 'CloakBack1', True),
    ('CloakBack3', V(0, .38, .48), V(0, .48, .02), 'CloakBack2', True),
]
for sd, f in (('L', lambda p: np.asarray(p, np.float32)), ('R', mir)):
    BONES += [
        (f'Clavicle_{sd}', f(CLAV), f(S), 'Chest', True),
        (f'UpperArm_{sd}', f(S), f(E), f'Clavicle_{sd}', True),
        (f'ForeArm_{sd}', f(E), f(W), f'UpperArm_{sd}', True),
        (f'Hand_{sd}', f(W), f(PALM), f'ForeArm_{sd}', True),
        (f'Thigh_{sd}', f(H), f(K), 'Hips', True),
        (f'Shin_{sd}', f(K), f(A), f'Thigh_{sd}', True),
        (f'Foot_{sd}', f(A), f(BALL), f'Shin_{sd}', True),
        (f'Toe_{sd}', f(BALL), f(TOE), f'Foot_{sd}', True),
        (f'CloakSide1_{sd}', f(V(.41, .04, 1.37)), f(V(.62, .07, .78)), 'Chest', True),
        (f'CloakSide2_{sd}', f(V(.62, .07, .78)), f(V(.84, .09, .04)), f'CloakSide1_{sd}', True),
        (f'CloakFront1_{sd}', f(V(.2, -.2, 1.41)), f(V(.38, -.27, .78)), 'Chest', True),
        (f'CloakFront2_{sd}', f(V(.38, -.27, .78)), f(V(.64, -.33, .06)), f'CloakFront1_{sd}', True),
    ]
    for name, k, m, t, c in FINGERS:
        BONES += [(f'{name}1_{sd}', f(k), f(m), f'Hand_{sd}', True), (f'{name}2_{sd}', f(m), f(t), f'{name}1_{sd}', True)]
BI = {b[0]: b for b in BONES}

arm_data = bpy.data.armatures.new('Imprecator_Rig'); rig = bpy.data.objects.new('Imprecator', arm_data)
scene.collection.objects.link(rig); bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode='EDIT')
for name, h, t, par, dfm in BONES:
    eb = arm_data.edit_bones.new(name); eb.head = Vector(map(float, h)); eb.tail = Vector(map(float, t)); eb.use_deform = dfm
    eb.align_roll(Vector((0, -1, 0)) if abs(nrm(t - h)[1]) < .9 else Vector((0, 0, 1)))
for name, h, t, par, dfm in BONES:
    if par: arm_data.edit_bones[name].parent = arm_data.edit_bones[par]
bpy.ops.object.mode_set(mode='OBJECT')

# ------------------------------------------------------------------ weights
def seg_dist(p, a, b):
    d = b - a; t = np.clip(((p - a) @ d) / (d @ d), 0, 1); return np.linalg.norm(p - a - t[:, None] * d, axis=1)

def nearest_weights(p, cands, radius, tau=.22, keep=4):
    s = np.stack([seg_dist(p, BI[c][1], BI[c][2]) / radius[c] for c in cands], 1)
    w = np.exp(-(s - s.min(1, keepdims=True)) / tau)
    if s.shape[1] > keep:
        cut = -np.sort(-w, 1)[:, keep - 1:keep]; w = np.where(w >= cut, w, 0)
    w /= w.sum(1, keepdims=True); return {c: w[:, i] for i, c in enumerate(cands)}

def write_weights(o, wd):
    for bname, w in wd.items():
        vg = o.vertex_groups.get(bname) or o.vertex_groups.new(name=bname)
        for val in np.unique(np.round(w[w > .004], 3)):
            idx = np.nonzero(np.abs(np.round(w, 3) - val) < 1e-6)[0]
            vg.add(idx.tolist(), float(val), 'REPLACE')

RAD = dict(Hips=.13, Spine=.11, Chest=.18, Neck=.065, Head=.12)
for sd in 'LR':
    RAD.update({f'Clavicle_{sd}': .06, f'UpperArm_{sd}': .068, f'ForeArm_{sd}': .048, f'Hand_{sd}': .034, f'Thigh_{sd}': .09,
                f'Shin_{sd}': .05, f'Foot_{sd}': .04, f'Toe_{sd}': .022})
    for name, *_ in FINGERS: RAD[f'{name}1_{sd}'] = RAD[f'{name}2_{sd}'] = .0125

body_c = ['Hips', 'Spine', 'Chest', 'Neck', 'Head'] + [f'{b}_{sd}' for sd in 'LR' for b in
          ('Clavicle', 'UpperArm', 'ForeArm', 'Hand', 'Thigh', 'Shin', 'Foot', 'Toe')]
bw = nearest_weights(verts(body), body_c, RAD)
hp = verts(body); headish = ss(1.47, 1.52, hp[:, 2]) * (np.abs(hp[:, 0]) < .16)      # the whole head is rigid
for k in bw: bw[k] = bw[k] * (1 - headish) + (headish if k == 'Head' else 0)
write_weights(body, bw)
hand_c = lambda sd: [f'ForeArm_{sd}', f'Hand_{sd}'] + [f'{nm}{i}_{sd}' for nm, *_ in FINGERS for i in (1, 2)]
hlw = nearest_weights(verts(handL), hand_c('L'), RAD, tau=.15); write_weights(handL, hlw)
hrw = nearest_weights(verts(handR), hand_c('R'), RAD, tau=.15); write_weights(handR, hrw)
write_weights(claws, {b: (claw_bone == b).astype(np.float32) for b in np.unique(claw_bone)})
write_weights(teeth, {'Jaw': np.ones(len(teeth.data.vertices), np.float32)})
write_weights(eyes, {'Head': np.ones(len(eyes.data.vertices), np.float32)})
write_weights(hat, {'Hat': np.ones(len(hat.data.vertices), np.float32)})
write_weights(halo, {'Halo': np.ones(len(halo.data.vertices), np.float32)})

def cloak_weights(par):
    u, v = par[:, 0], par[:, 1]; collar = v < 0
    th = theta_max(np.clip(v, 0, 1)) * (2 * u - 1); a = np.degrees(np.abs(th)); left = th > 0
    w = {}
    def put(b, x): w[b] = w.get(b, 0) + x
    top = 1 - ss(.05, .24, v)
    put('Chest', top * (1 - .5 * ss(40, 90, a)))
    clav = top * .5 * ss(40, 90, a)
    put('Clavicle_L', clav * left); put('Clavicle_R', clav * ~left)
    rest = 1 - top
    armw = rest * .62 * ss(48, 85, a) * ss(.1, .22, v) * (1 - ss(.5, .85, v))
    put('UpperArm_L', armw * left); put('UpperArm_R', armw * ~left)
    rest = rest - armw
    back = 1 - ss(35, 70, a); front = ss(112, 140, a); side = 1 - back - front
    t3 = np.clip((v - .12) / .88, 0, 1) * 3
    for i in range(3):
        put(f'CloakBack{i + 1}', rest * back * np.clip(1 - np.abs(t3 - i - .5), 0, 1) ** .8 * (1 if 0 < i < 2 else 1))
    t2 = np.clip((v - .12) / .88, 0, 1) * 2
    for chain, amt in (('CloakSide', side), ('CloakFront', front)):
        for i in range(2):
            x = rest * amt * np.clip(1 - np.abs(t2 - i - .5), 0, 1) ** .8
            if i == 0: x = x + rest * amt * (t2 < .5)
            if i == 1: x = x + rest * amt * (t2 > 1.5)
            put(f'{chain}{i + 1}_L', x * left); put(f'{chain}{i + 1}_R', x * ~left)
    for i in range(3):
        if i == 0: put('CloakBack1', rest * back * (t3 < .5))
        if i == 2: put('CloakBack3', rest * back * (t3 > 2.5))
    # collar: Chest at the base, Neck at the top
    hgt = np.clip(-1 - v, 0, 1)
    for k in w: w[k] = np.where(collar, 0, w[k])
    w['Chest'] = np.where(collar, 1 - .45 * hgt, w['Chest']); w['Neck'] = np.where(collar, .45 * hgt, 0)
    tot = sum(w.values()); return {k: x / tot for k, x in w.items()}
cw = cloak_weights(cloak_param); write_weights(cloak, cw)
cv_ = verts(cloak); ni = int(np.argmin(np.linalg.norm(cv_[:nv0] - pin_p, axis=1)))
write_weights(pin, {k: np.full(len(pin.data.vertices), x[ni], np.float32) for k, x in cw.items() if x[ni] > .004})
hpos = verts(outline); ow = {}
for i, cands in enumerate([body_c, hand_c('L'), hand_c('R')]):
    m = outline_src == i
    wd = nearest_weights(hpos[m], cands, RAD, tau=.22 if i == 0 else .15)
    if i == 0:
        hh = ss(1.47, 1.52, hpos[m][:, 2]) * (np.abs(hpos[m][:, 0]) < .16)
        for k in wd: wd[k] = wd[k] * (1 - hh) + (hh if k == 'Head' else 0)
    for k, x in wd.items():
        if k not in ow: ow[k] = np.zeros(len(outline_src), np.float32)
        ow[k][m] = x
write_weights(outline, ow)
for o in hull: bpy.data.objects.remove(o)

# ------------------------------------------------------------------ join, scale to HEIGHT, bind
parts = [body, handL, handR, claws, teeth, eyes, hat, halo, cloak, pin, outline]
SCALE = HEIGHT / float(HAT_TOP)
for o in parts: o.select_set(True)
bpy.context.view_layer.objects.active = body
bpy.ops.object.join()
mesh = body; mesh.name = 'Imprecator_Mesh'; mesh.data.name = 'Imprecator_Mesh'
uvl = mesh.data.uv_layers['UVMap']; mesh.data.uv_layers.active = uvl; uvl.active_render = True
for o in (mesh, rig): o.select_set(True); o.scale = (SCALE,) * 3
bpy.context.view_layer.objects.active = rig
bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
mesh.parent = rig; mod = mesh.modifiers.new('Armature', 'ARMATURE'); mod.object = rig
print('triangles', tris(mesh), 'scale', SCALE, 'height', HAT_TOP * SCALE)

# ------------------------------------------------------------------ animations
FPS = 30; scene.render.fps = FPS
RESTM = {b.name: b.matrix_local.to_3x3() for b in arm_data.bones}
def q_world(name, rots):
    """rots: list of (axis xyz in rest armature space, degrees), applied in order"""
    R = Matrix.Identity(3)
    for ax, deg in rots: R = Matrix.Rotation(math.radians(deg), 3, Vector(ax).normalized()) @ R
    m = RESTM[name]; return (m.inverted() @ R @ m).to_quaternion()
X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)
FINGER_AXIS = {}
for sd, sx in (('L', 1), ('R', -1)):
    n_ = N * np.array([sx, 1, 1])
    for name, k, m, t, c in FINGERS:
        for i, (a, b) in enumerate(((k, m), (m, t))):
            d = nrm((b - a) * np.array([sx, 1, 1])); FINGER_AXIS[f'{name}{i + 1}_{sd}'] = tuple(nrm(np.cross(d, n_)))

def curl(sd, amt, thumb=None, only=None):
    out = {}
    for name, *_ in FINGERS:
        a = amt.get(name, amt.get('*', 0)) if isinstance(amt, dict) else amt
        if name == 'Thumb' and thumb is not None: a = thumb
        for i in (1, 2): out[f'{name}{i}_{sd}'] = [(FINGER_AXIS[f'{name}{i}_{sd}'], a * (1 if i == 1 else 1.2))]
    return out

def new_action(name):
    act = bpy.data.actions.new(name); act.use_fake_user = True
    rig.animation_data_create(); rig.animation_data.action = act
    for pb in rig.pose.bones:
        pb.rotation_mode = 'QUATERNION'; pb.rotation_quaternion = Quaternion(); pb.location = (0, 0, 0)
    return act

def key_pose(frame, pose, loc=None):
    for pb in rig.pose.bones:
        pb.rotation_quaternion = q_world(pb.name, pose.get(pb.name, []))
        pb.keyframe_insert('rotation_quaternion', frame=frame)
    for bn, off in (loc or {}).items():
        pb = rig.pose.bones[bn]; pb.location = RESTM[bn].inverted() @ Vector(off) * SCALE
        pb.keyframe_insert('location', frame=frame)

def merge(*ps):
    out = {}
    for p in ps:
        for k, v in p.items(): out[k] = out.get(k, []) + list(v)
    return out

def mirror_rots(rots):    # mirror a left-side rotation list onto the right side (x -> -x)
    return [((ax[0], -ax[1], -ax[2]), deg) for ax, deg in rots]

def idle_pose(t, T=4.):
    ph = 2 * math.pi * t / T; b = math.sin(ph)
    p = {
        'Hips': [(Z, 1.5 * math.sin(ph * .5 * 2))],
        'Spine': [(X, -1.2 * b)], 'Chest': [(X, -1.6 * b), (Z, 1.2 * math.sin(ph + 1))],
        'Neck': [(X, 1.5 * b)], 'Head': [(Z, 5 * math.sin(ph + .4)), (X, 3 * math.sin(2 * ph) - 2), (Y, 3 * math.sin(ph + 2))],
        'Jaw': [(X, 2.5 + 2.5 * math.sin(2 * ph))],
        'Halo': [(Y, 6 * math.sin(ph))],
        'Hat': [(X, .8 * math.sin(2 * ph))],
        'UpperArm_L': [(Y, -2 - 2 * b), (X, 2 * b)], 'UpperArm_R': mirror_rots([(Y, -2 - 2 * b), (X, 2 * b)]),
        'ForeArm_L': [(X, -6 - 3 * b)], 'ForeArm_R': [(X, -6 - 3 * b)],
    }
    for sd, o in (('L', 0), ('R', 1.3)):
        c = curl(sd, {'*': 18 + 10 * math.sin(ph * 2 + o), 'Index': 10 + 8 * math.sin(ph * 2 + o + 1)}, thumb=10)
        p = merge(p, c)
        sx = 1 if sd == 'L' else -1
        p[f'CloakSide1_{sd}'] = [(Y, -sx * 1.5 * math.sin(ph + .5))]; p[f'CloakSide2_{sd}'] = [(Y, -sx * 2 * math.sin(ph))]
        p[f'CloakFront2_{sd}'] = [(X, 1.5 * math.sin(ph + 1 + o))]
    for i in range(3): p[f'CloakBack{i + 1}'] = [(X, 1.5 * math.sin(ph - i * .7))]
    return p

def walk_pose(t, T=2.4):
    ph = 2 * math.pi * t / T; s, c = math.sin(ph), math.cos(ph)
    p = {'Hips': [(Z, 5 * s), (Y, 2.5 * c)], 'Spine': [(Z, -3 * s), (X, 2)], 'Chest': [(Z, -4 * s), (X, 3)],
         'Neck': [(Z, 2 * s)], 'Head': [(Z, 3 * s), (X, -3 + 2 * math.cos(2 * ph))], 'Jaw': [(X, 3)],
         'Halo': [(Y, 3 * s)], 'Hat': [(X, 1.5 * math.cos(2 * ph))]}
    for sd, o in (('L', 0), ('R', math.pi)):
        sl, cl = math.sin(ph + o), math.cos(ph + o)
        thigh = 24 * sl; knee = 8 + 46 * max(0, cl) ** 1.6
        p[f'Thigh_{sd}'] = [(X, -thigh)]
        p[f'Shin_{sd}'] = [(X, knee)]
        p[f'Foot_{sd}'] = [(X, thigh - knee - 6 * max(0, -cl) + 10 * max(0, cl))]
        p[f'Toe_{sd}'] = [(X, -10 * max(0, -sl) * max(0, -cl))]
        sx = 1 if sd == 'L' else -1
        arm = -16 * sl
        p[f'UpperArm_{sd}'] = [(Y, -sx * 4), (X, -arm)]
        p[f'ForeArm_{sd}'] = [(X, -14 - 10 * max(0, -sl))]
        p = merge(p, curl(sd, 24, thumb=12))
        p[f'CloakSide1_{sd}'] = [(X, 6 + 3 * math.sin(2 * ph + o)), (Y, -sx * (2 + 2 * sl))]
        p[f'CloakSide2_{sd}'] = [(X, 5 + 4 * math.sin(2 * ph + o - .8))]
        p[f'CloakFront1_{sd}'] = [(X, 2 + 5 * max(0, -sl) - 4 * max(0, sl))]
        p[f'CloakFront2_{sd}'] = [(X, 4 + 6 * math.sin(ph + o - .6))]
    for i in range(3): p[f'CloakBack{i + 1}'] = [(X, 5 + 2 * i + 3.5 * math.sin(2 * ph - i * .9))]
    loc = {'Root': (0, 0, .012 * math.cos(2 * ph) - .006)}
    return p, loc

def blend(pa, pb, t):
    t = t * t * (3 - 2 * t); out = {}
    for k in set(pa) | set(pb):
        qa = Quaternion(); qb = Quaternion()
        for ax, d in pa.get(k, []): qa = Quaternion(Vector(ax).normalized(), math.radians(d)) @ qa
        for ax, d in pb.get(k, []): qb = Quaternion(Vector(ax).normalized(), math.radians(d)) @ qb
        q = qa.slerp(qb, t); ax, ang = q.to_axis_angle(); out[k] = [(tuple(ax), math.degrees(ang))]
    return out

def judgement_poses():
    base = idle_pose(0)
    raise_ = merge({
        'UpperArm_R': mirror_rots([(Y, -118), (X, -18)]), 'ForeArm_R': [(X, -28)], 'Hand_R': [(X, 10)],
        'UpperArm_L': [(Y, -48), (X, -8)], 'ForeArm_L': [(X, -18)],
        'Chest': [(X, -7), (Z, 8)], 'Spine': [(X, -4)], 'Head': [(X, -14), (Z, -6)], 'Neck': [(X, -4)],
        'Jaw': [(X, 12)], 'Halo': [(Y, -12)], 'Hips': [(Z, 4)],
        'CloakSide1_L': [(Y, -10)], 'CloakSide1_R': [(Y, 14)], 'CloakBack1': [(X, 6)], 'CloakBack2': [(X, 4)],
    }, curl('R', -8, thumb=-10), curl('L', 5, thumb=0))
    point = merge({
        'UpperArm_R': mirror_rots([(Y, -14), (X, -62)]), 'ForeArm_R': [(X, -8)], 'Hand_R': [(X, 8)],
        'UpperArm_L': [(Y, -30), (X, 10)], 'ForeArm_L': [(X, -30)],
        'Chest': [(X, 10), (Z, -10)], 'Spine': [(X, 5)], 'Head': [(X, 16), (Z, -8)], 'Neck': [(X, 5)],
        'Jaw': [(X, 16)], 'Halo': [(Y, 10)], 'Hips': [(Z, -4)],
        'CloakSide1_L': [(Y, -8), (X, 6)], 'CloakFront1_R': [(X, -10)], 'CloakBack1': [(X, 3)], 'CloakBack2': [(X, 6)],
    }, curl('R', {'Index': 0, '*': 78}, thumb=40), curl('L', 55, thumb=30))
    return [(0, base), (.9, raise_), (1.25, raise_), (1.6, point), (2.6, point), (3.6, base)]

def apply_pose(pose):
    for pb in rig.pose.bones: pb.rotation_quaternion = q_world(pb.name, pose.get(pb.name, []))
    bpy.context.view_layer.update()

def rot_between(a, b):
    return Vector(a).normalized().rotation_difference(Vector(b).normalized()).to_matrix()

def as_rots(m3):
    ax, ang = m3.to_quaternion().to_axis_angle(); return [(tuple(ax), math.degrees(ang))]

def arm_ik(pose, sd, target, pole):
    """two-bone IK in design units: returns pose with UpperArm/ForeArm set so the wrist reaches target"""
    apply_pose({k: v for k, v in pose.items() if not k.startswith(('UpperArm', 'ForeArm', 'Hand_'))})
    up, fo, par = rig.pose.bones[f'UpperArm_{sd}'], rig.pose.bones[f'ForeArm_{sd}'], rig.pose.bones[f'Clavicle_{sd}']
    Rp = par.matrix.to_3x3() @ par.bone.matrix_local.to_3x3().inverted()
    Sw = Vector(up.head); T = Vector(target) * SCALE
    rest_u = up.bone.tail_local - up.bone.head_local; rest_f = fo.bone.tail_local - fo.bone.head_local
    Lu, Lf = rest_u.length, rest_f.length
    dv = T - Sw; d = min(dv.length, (Lu + Lf) * .999); dn = dv.normalized()
    ca = (Lu * Lu + d * d - Lf * Lf) / (2 * Lu * d); a = math.acos(max(-1, min(1, ca)))
    pl = Vector(pole); pl = (pl - dn * pl.dot(dn)).normalized()
    Eb = Sw + (dn * math.cos(a) + pl * math.sin(a)) * Lu
    Gu = rot_between(Rp @ rest_u, Eb - Sw) @ Rp
    Gf = rot_between(Gu @ rest_f, (Sw + dn * d) - Eb) @ Gu
    out = dict(pose); out[f'UpperArm_{sd}'] = as_rots(Rp.inverted() @ Gu); out[f'ForeArm_{sd}'] = as_rots(Gu.inverted() @ Gf)
    return out

def hattip_poses():
    base = idle_pose(0)
    reach = merge({'Hand_R': mirror_rots([(X, -15)]), 'Head': [(X, 4), (Z, -4)], 'Chest': [(Z, -5)],
                   'Clavicle_R': mirror_rots([(Y, -10)])},
                  curl('R', {'Index': 24, 'Middle': 30, '*': 45}, thumb=30))
    reach = arm_ik(reach, 'R', (-.22, -.15, 1.585), (-1, .4, -.5))
    tip = merge({k: v for k, v in reach.items() if not k.startswith(('UpperArm_R', 'ForeArm_R'))},
                {'Hat': [(X, 22), (Y, -6)], 'Head': [(X, 14), (Z, -6)], 'Neck': [(X, 6)], 'Chest': [(X, 6), (Z, -5)]})
    tip = arm_ik(tip, 'R', (-.2, -.2, 1.62), (-1, .4, -.5))
    return [(0, base), (.55, reach), (1.0, tip), (1.45, tip), (1.85, reach), (2.4, base)], \
           {'Hat': [(0, 0), (.55, 0), (1.0, .045), (1.45, .045), (1.85, 0), (2.4, 0)]}

def bake_keys(name, length, fn, step=2):
    new_action(name)
    nfr = int(round(length * FPS))
    for fr in list(range(0, nfr, step)) + [nfr]:
        pose, loc = fn(fr / FPS); key_pose(fr + 1, pose, loc)

def from_keys(keys, hatlift=None):
    def fn(t):
        for (t0, p0), (t1, p1) in zip(keys, keys[1:]):
            if t <= t1 + 1e-6:
                pose = blend(p0, p1, (t - t0) / max(t1 - t0, 1e-6)); break
        loc = {}
        if hatlift:
            for (t0, a), (t1, b) in zip(hatlift['Hat'], hatlift['Hat'][1:]):
                if t <= t1 + 1e-6:
                    x = np.clip((t - t0) / max(t1 - t0, 1e-6), 0, 1); x = x * x * (3 - 2 * x)
                    lift = a + (b - a) * x; loc['Hat'] = tuple(hat_up * lift); break
        return pose, loc
    return fn

new_action('RestPose'); key_pose(1, {}); key_pose(2, {})
bake_keys('Idle', 4.0, lambda t: (idle_pose(t), {}))
bake_keys('Walk', 2.4, walk_pose)
bake_keys('Judgement', 3.6, from_keys(judgement_poses()))
hk, hl = hattip_poses(); bake_keys('HatTip', 2.4, from_keys(hk, hl))
rig.animation_data.action = bpy.data.actions['RestPose']

# ------------------------------------------------------------------ export
name = 'Imprecator_Quest' if Q else 'Imprecator_PCVR'
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, f'Imprecator_{LOD}.blend'))
for o in scene.objects: o.select_set(o in (rig, mesh))
bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, name + '.glb'), export_format='GLB', use_selection=True,
                          export_animation_mode='ACTIONS', export_force_sampling=True, export_def_bones=False,
                          export_skins=True, export_yup=True, export_apply=False, export_image_format='AUTO',
                          export_morph=False)
print('wrote', name, os.path.getsize(os.path.join(OUT, name + '.glb')) / 1e6, 'MB')
