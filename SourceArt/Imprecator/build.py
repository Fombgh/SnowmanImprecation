"""Build the Imprecator: meshes, cloak, hat, pin, halo, textures, rig, weights, animations, glTF.
python sculpt.py && python build.py pc && python build.py quest     (Blender 5 as a Python module: pip install bpy)
Writes out/Imprecator_PCVR.glb or out/Imprecator_Quest.glb, plus out/Imprecator_<lod>.blend for render.py."""
import sys, os, math, numpy as np
import bpy, bmesh
from mathutils import Matrix, Vector, Quaternion
from layout import *
import sculpt
from textures import cloak_texture, lining_texture, flame_texture
import armor

LOD = sys.argv[1] if len(sys.argv) > 1 else 'pc'
Q = LOD == 'quest'
BUDGET = dict(body=5000, skull=10000, jaw=2000, gauntlet=3000, vambrace=1600, pauldron=2800, breast=2600, greave=1600,
              ring=24, cloak=((50, 10), (60, 26), (18, 5)), sides=4, flames=26, link=4) if Q else \
         dict(body=24000, skull=48000, jaw=9000, gauntlet=14000, vambrace=8000, pauldron=13000, breast=14000, greave=8000,
              ring=64, cloak=((120, 28), (140, 64), (48, 10)), sides=8, flames=70, link=6)
TEX = 1024 if Q else 2048
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'out')
os.makedirs(OUT, exist_ok=True)
SCALE = None   # set after the hat is built (hat top -> HEIGHT metres)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

def ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

# ------------------------------------------------------------------ materials
def mat(name, base, rough=.5, emit=None, strength=0., metal=0., cull=True, tex=None, etex=None, vcol=False, alpha=None):
    m = bpy.data.materials.new(name); m.use_nodes = True; m.use_backface_culling = cull
    nt = m.node_tree; p = nt.nodes['Principled BSDF']
    if name in ('Imprecator_Bone', 'Imprecator_Teeth'): p.inputs['Specular IOR Level'].default_value = .2
    if vcol:
        n = nt.nodes.new('ShaderNodeVertexColor'); n.layer_name = 'Col'; nt.links.new(n.outputs['Color'], p.inputs['Base Color'])
    if alpha is not None:
        n = nt.nodes.new('ShaderNodeTexImage'); n.image = alpha; nt.links.new(n.outputs['Alpha'], p.inputs['Alpha'])
        nt.links.new(n.outputs['Color'], p.inputs['Base Color']); nt.links.new(n.outputs['Color'], p.inputs['Emission Color'])
        m.surface_render_method = 'BLENDED'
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
    a = np.clip(arr, 0, 1); a = np.concatenate([a[..., :3] ** (1 / 2.2), a[..., 3:]], -1)
    Image.fromarray((a * 255 + .5).astype(np.uint8)).save(path)
    img = bpy.data.images.load(path); img.pack(); return img

M = dict(
    body=mat('Imprecator_Body', (.006, .006, .007), .55),
    skull=mat('Imprecator_Bone', (1, 1, 1), .62, vcol=True),
    armor=mat('Imprecator_Armor', (1, 1, 1), .36, metal=.85, vcol=True),
    claw=mat('Imprecator_Talons', (.05, .048, .05), .25, metal=.9),
    ember=mat('Imprecator_Embers', (1, .4, .08), .5, (1, .36, .06), 9.),
    flame=mat('Imprecator_Flames', (1, 1, 1), 1., (1, 1, 1), 3., cull=False, alpha=image('Imprecator_Flames', flame_texture(32, 256))),
    cloak=mat('Imprecator_Cloak', (.92, .92, .9), .72, tex=image('Imprecator_Cloak', cloak_texture(TEX, TEX // 2))),
    lining=mat('Imprecator_Lining', (0, 0, 0), .9, (1, 1, 1), 2.5,
               etex=image('Imprecator_Lining', lining_texture(TEX // 2, TEX // 4))),
    teeth=mat('Imprecator_Teeth', (1, 1, 1), .4, vcol=True),
    eyes=mat('Imprecator_Eyes', (1, .5, .15), .2, (1, .25, .03), 9.),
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
    if radii[-1] != 0:
        i = nring - 1; c = len(v); v.append(path[-1]); f += [(i * sides + k, i * sides + (k + 1) % sides, c) for k in range(sides)]
    return np.array(v, np.float32), f

def place(v, R, t): return (np.asarray(v, np.float32) @ np.asarray(R, np.float32).T) + np.asarray(t, np.float32)
def rotm(rx=0, ry=0, rz=0):
    return np.array(Matrix.Rotation(math.radians(rz), 3, 'Z') @ Matrix.Rotation(math.radians(ry), 3, 'Y') @ Matrix.Rotation(math.radians(rx), 3, 'X'))
def frame(z):
    """rotation whose local z is the given direction"""
    z = nrm(np.asarray(z, np.float32)); x = np.cross([0, 0, 1], z) if abs(z[2]) < .95 else np.cross([0, 1, 0], z); x = nrm(x)
    return np.stack([x, np.cross(z, x), z], 1)

# ------------------------------------------------------------------ body + armour
S0 = np.load(os.path.join(OUT, f'sculpt_{LOD}.npz'))
body = sculpted(S0['body_v'], S0['body_f'], 'Body', BUDGET['body'])

def set_colors(o, rgb):
    ca = o.data.color_attributes.new('Col', 'FLOAT_COLOR', 'POINT')
    ca.data.foreach_set('color', np.c_[np.clip(rgb, 0, 1), np.ones(len(rgb))].astype(np.float32).ravel())

def hnoise(p, f):
    """cheap smooth pseudo-noise in 0..1"""
    p = p * f
    return .5 + .25 * (np.sin(p[:, 0] * 1.7 + np.sin(p[:, 1] * 2.3)) * np.cos(p[:, 1] * 1.3 + p[:, 2] * .7) +
                       np.sin(p[:, 2] * 2.9 + np.cos(p[:, 0] * 1.1) * 2))

def occlusion(o, sdf, step):
    """0 = deep crevice .. 1 = open; and how much each vertex sits on a ridge"""
    p, n = verts(o), vnormals(o); occ = np.zeros(len(p), np.float32)
    for i in range(1, 6):
        h = step * i; occ += (h - sdf(p + n * h)) * .5 ** i / step
    return np.clip(1 - 1.2 * occ, 0, 1), np.clip(-occ * 3, 0, 1)

def armor_part(name, flip=False, fn=None):
    o = sculpted(S0[f'{name}_v'], S0[f'{name}_f'], name + ('_R' if flip else '_L' if name != 'breast' else ''), BUDGET[name], flip=flip)
    o.data.materials[0] = M['armor']
    f = fn or dict(gauntlet=armor.gauntlet, vambrace=armor.vambrace, pauldron=armor.pauldron, breast=armor.breastplate,
                   greave=armor.greave)[name]
    if flip: f = armor.mirror(f)
    ao, ridge = occlusion(o, f, .004)
    p = verts(o); nz = hnoise(p, 60)
    base = np.array([.034, .034, .037]) * (.75 + .5 * nz[:, None])           # blackened iron
    worn = np.array([.26, .255, .25])                                         # bare steel on the edges
    rust = np.array([.07, .025, .012])                                        # dried blood / rust in the seams
    c = base + (worn - base) * (ridge ** 1.5 * .9)[:, None]
    c = c * (.25 + .75 * ao)[:, None] + rust * ((1 - ao) * .35 * (hnoise(p + 7, 25) > .62))[:, None]
    set_colors(o, c); return o
armor_objs = {}
for nm in ('gauntlet', 'vambrace', 'pauldron', 'greave'):
    armor_objs[nm + '_L'] = armor_part(nm); armor_objs[nm + '_R'] = armor_part(nm, flip=True)
armor_objs['breast'] = armor_part('breast')

# claws: curved, sharp, glossy
cv, cf, cbone = [], [], []
for side, sx in (('L', 1), ('R', -1)):
    for name, k, m, t, c in FINGERS:
        d0 = nrm(t - m); ctrl = t + d0 * np.linalg.norm(c - t) * .55
        pts = [(1 - s) ** 2 * t + 2 * (1 - s) * s * ctrl + s * s * c for s in np.linspace(-.12, 1, 7)]
        rr = [.0125 if name == 'Thumb' else .0115] * 2 + [.0098, .0078, .0055, .003, 0]
        v, f = tube(pts, rr, 5 if Q else 7)
        v = v * np.array([sx, 1, 1], np.float32); f = [x[::-1] for x in f] if sx < 0 else f
        cf += [tuple(i + len(cv) for i in x) for x in f]; cv += list(v); cbone += [f'{name}2_{side}'] * len(v)
claws = obj_from('Talons', np.array(cv), cf, ['claw']); claw_bone = np.array(cbone)

# ------------------------------------------------------------------ skull + jaw: charred bone
SKO, SK = sculpt.SKO, sculpt.SK
to_world = lambda q: SKO + SK * np.asarray(q, np.float32)
def bone_part(name, fn):
    o = sculpted(S0[f'{name}_v'], S0[f'{name}_f'], name.title(), BUDGET[name]); o.data.materials[0] = M['skull']
    ao, ridge = occlusion(o, fn, .0035)
    p = verts(o); n1, n2 = hnoise(p, 90), hnoise(p + 3, 260)
    char = np.array([.035, .028, .022]); bone = np.array([.42, .35, .25]); soot = np.array([.008, .007, .006])
    lz = (p[:, 2] - SKO[2]) / SK
    n3 = hnoise(p + 9, 700)
    burn = ss(.0, .09, lz) * .6 + ss(.6, .85, n1) * .18 + ss(.55, .8, n3) * .25         # scorched toward the crown, fine char speckle
    t = np.clip(.85 + ridge * .6 - burn, 0, 1) ** 1.2
    c = char + (bone - char) * t[:, None]
    c = soot + (c - soot) * (.15 + .85 * ao ** 1.4)[:, None]                              # soot in every hollow
    set_colors(o, c); return o
skull = bone_part('skull', sculpt.skull)
jaw = bone_part('jaw', sculpt.mandible)

rng = np.random.default_rng(7)
def tooth_set(upper):
    """real teeth: incisors, canine, premolars, molars on each side, along a parabolic arch (skull frame, metres)"""
    W_ = [.0086, .0068, .0079, .0071, .0069, .0098, .0094, .0088] if upper else [.0056, .006, .0071, .007, .0071, .0105, .0102, .0095]
    Hc = [.0118, .0104, .0128, .0094, .0088, .0076, .0072, .0068] if upper else [.0098, .0096, .0112, .0088, .0086, .0074, .007, .0066]
    yf, aa, z0 = (-.1005, 50., -.0915) if upper else (-.094, 44., -.108)
    tv, tf, kinds = [], [], []
    for sx in (1, -1):
        sacc = .0004
        for i, (w, h) in enumerate(zip(W_, Hc)):
            sacc += w / 2
            x = sacc; xs = np.linspace(0, .045, 400); arc = np.concatenate([[0], np.cumsum(np.hypot(np.diff(xs), np.diff(2 * aa * 0 + aa * xs ** 2)))])
            xi = np.interp(sacc, arc, xs); yi = yf + aa * xi ** 2
            tang = nrm(np.array([1, 2 * aa * xi, 0], np.float32)); out = nrm(np.array([tang[1], -tang[0], 0], np.float32))
            if out[1] > 0: out = -out
            sacc += w / 2 + .0003
            h *= rng.uniform(.88, 1.04) * (.7 if rng.random() < .08 else 1)              # a few broken ones
            dz = -1 if upper else 1
            th = .55 if i < 2 else .75 if i == 2 else .92                                  # front teeth are thin blades
            tip = .75 if i < 2 else .3 if i == 2 else .85
            path = [np.array([xi * sx, yi, z0 - dz * .005]), np.array([xi * sx, yi, z0]),
                    np.array([xi * sx, yi + out[1] * .0008, z0 + dz * h * .55]), np.array([xi * sx, yi + out[1] * .001, z0 + dz * h * .9]),
                    np.array([xi * sx, yi + out[1] * .0008, z0 + dz * h])]
            radii = [w * .38, w * .46, w * .52, w * .48 * (.6 + .4 * tip), w * .4 * tip]
            v, f = tube(path, radii, BUDGET['sides'])
            o3 = np.array([out[0] * sx, out[1], 0], np.float32); o3 = nrm(o3)
            c = np.array([xi * sx, yi, z0], np.float32); dv = v - c; v = c + dv - np.outer(dv @ o3, o3) * (1 - th)
            if sx < 0: f = [x[::-1] for x in f]
            tf += [tuple(j + len(tv) for j in x) for x in f]; tv += list(v)
            kinds += [((np.asarray(v)[:, 2] - z0) * dz / h)]
    tv = to_world(np.array(tv)); o = obj_from('Teeth' if upper else 'TeethLow', tv, tf, ['teeth'])
    q = np.clip(np.concatenate(kinds), 0, 1)                                              # 0 at the gum, 1 at the tip
    enamel = np.array([.62, .55, .42]); stain = np.array([.18, .12, .07])
    set_colors(o, stain + (enamel - stain) * (ss(0, .5, q) * (.75 + .25 * hnoise(tv, 300)))[:, None]); return o
teeth = tooth_set(True); teeth_low = tooth_set(False)

# glowing cracks: random walks over the skull's surface, sunk into it
def project(q, fn, inset=0.):
    for _ in range(4):
        d = fn(q); e = 1e-4
        g = np.stack([(fn(q + np.eye(3, dtype=np.float32)[k] * e) - d) / e for k in range(3)], -1)
        g /= np.linalg.norm(g, axis=1, keepdims=True); q = q - g * (d + inset)[:, None]
    return q
kv, kf = [], []
starts = [(.02, -.082, .045), (-.025, -.08, .05), (.064, -.035, .02), (-.066, -.03, .012), (.05, -.07, -.04), (-.05, -.072, -.042),
          (0, -.088, .06), (.04, .06, .03), (-.045, .07, .0), (.0, .09, .03), (.03, -.04, .072)]
for s0 in starts:
    for branch in range(2 if Q else 3):
        q = np.array([s0], np.float32); path = [q[0]]; dirn = nrm(rng.normal(size=3)).astype(np.float32)
        for step in range(14 if branch == 0 else 7):
            dirn = nrm(dirn + rng.normal(size=3).astype(np.float32) * .7)
            q = project(q + dirn * .0042, sculpt.skull_local, .0004); path.append(q[0])
        rr = [.0011 * (1 - .6 * i / len(path)) for i in range(len(path))]
        v, f = tube(path, rr, 4 if Q else 5)
        kf += [tuple(j + len(kv) for j in x) for x in f]; kv += list(v)
        s0 = path[len(path) // 2]
cracks = obj_from('Embers', to_world(np.array(kv)), kf, ['ember'])

# eyes: embers deep in the sockets
ev, ef = [], []
for sx in (1, -1):
    me = bmesh.new(); bmesh.ops.create_uvsphere(me, u_segments=12, v_segments=8, radius=.0034)
    for vv in me.verts: vv.co = Vector(to_world((vv.co.x + sx * .029, vv.co.y - .068, vv.co.z - .026)))
    off = len(ev); ev += [tuple(vv.co) for vv in me.verts]; ef += [tuple(off + vv.index for vv in fc.verts) for fc in me.faces]; me.free()
eyes = obj_from('Eyes', np.array(ev), ef, ['eyes'])

# fire: tongues of flame pouring up and back off the skull (UV v runs base -> tip for the flame texture)
sp, sn = verts(skull), vnormals(skull)
loc = (sp - SKO) / SK
_hR = rotm(HAT_TILT[0], HAT_TILT[1], 0); _hu = _hR @ np.array([0, 0, 1], np.float32)
hh_ = (sp - HAT_BASE) @ _hu
ok = (hh_ > -.075) & (hh_ < .012) & (loc[:, 1] > -.045)                                # a band under the brim, sides + back
cand = np.nonzero(ok)[0]; pick = rng.choice(cand, min(BUDGET['flames'], len(cand)), replace=False)
fv, ff, fuv, fbone, fs = [], [], [], [], []
FLAME_BONES = [(f'Flame{i}', a) for i, a in enumerate(np.linspace(0, 2 * np.pi, 8, endpoint=False))]
for k in pick:
    root, nrm_ = sp[k], sn[k]
    rad = sp[k] - HAT_BASE; rad = nrm(rad - _hu * (rad @ _hu))
    out_ = nrm(rad * .9 + nrm_ * .3 + np.array([0, .25, 0]))
    L = rng.uniform(.16, .34) * (1.2 if loc[k, 1] > .02 else 1); w = rng.uniform(.022, .04); ph = rng.uniform(0, 6.3)
    side = nrm(np.cross(out_, [0, 0, 1]) + 1e-3)
    ts = np.linspace(0, 1, 8)
    path = [root - out_ * .006 + out_ * L * .55 * min(1, t * 1.8) + np.array([0, .45, 1.]) * L * t * t * .9
            + side * .025 * math.sin(ph + t * 5) * t for t in ts]
    dirn = out_
    radii = [w * (.7 + .3 * math.sin(math.pi * min(1, t * 1.6))) * (1 - t) ** .7 for t in ts]; radii[-1] = 0
    v, f = tube(path, radii, 4)
    c = root; dv = v - c; flat = nrm(np.cross(dirn, side)); v = c + dv - np.outer(dv @ flat, flat) * .6
    n_r = 7; vv_ = np.concatenate([np.repeat(ts[:-1], 4), [1., 0.]])                       # rings, tip, cap
    uu = np.concatenate([np.tile(np.arange(4) / 4, n_r), [.5, .5]])
    ang = math.atan2(loc[k, 1], loc[k, 0]) % (2 * math.pi)
    bi = int(np.argmin([min(abs(ang - a), 2 * math.pi - abs(ang - a)) for _, a in FLAME_BONES]))
    ff += [tuple(j + len(fv) for j in x) for x in f]; fv += list(v); fuv += list(np.c_[uu, vv_]); fbone += [bi] * len(v); fs += list(vv_)
flames = obj_from('Flames', np.array(fv), ff, ['flame'], uv=np.array(fuv), smooth=True)
flame_bone, flame_s = np.array(fbone), np.array(fs)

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

# ------------------------------------------------------------------ cloak: shoulder mantle + collar + a robe wrapped round him
def mantle_max(v): return np.radians(172 - 24 * ss(0, 1, v))
def mantle_point(u, v):
    """the short cape over his shoulders and upper arms; u 0..1 = his right front edge .. his left, v down"""
    th = mantle_max(v) * (2 * u - 1); a = np.abs(th)
    VS = .34; cap = v < VS
    t_c = np.clip(v / VS, 0, 1); s = np.sin(t_c * np.pi / 2); t = np.clip((v - VS) / (1 - VS), 0, 1)
    rx = np.where(cap, .15 + (.48 - .15) * s, .48 + .10 * t)
    ry = np.where(cap, .14 + (.30 - .14) * s, .30 + .06 * t)
    zb = .96 + .2 * (a / np.radians(150)) ** 2
    z = np.where(cap, 1.555 - .135 * t_c ** 2.2, 1.42 + (zb - 1.42) * t)
    z = z - .11 * ss(115, 170, np.degrees(a)) * (1 - t_c) * cap                         # open at the throat so the jaw shows
    z = z + .03 * np.exp(-((a - 1.57) / .3) ** 2) * np.sin(np.pi * t_c) * cap              # squared-off shoulders
    fold = 1 + t * (.035 * np.sin(th * 7 + .7) + .012 * np.sin(th * 15 + 2))
    saw = np.abs(((th * 8 / np.pi) % 2) - 1) * 2 - 1
    z = z + .02 * ss(.8, 1, t) ** 2 * saw
    yc = .01 + .02 * t
    return np.stack([rx * fold * np.sin(th), yc + ry * fold * np.cos(th), z], -1)

WRAP_Z = np.array([1.36, 1.05, .90, .50, 0.], np.float32)
WRAP_RX = np.array([.28, .24, .29, .33, .45], np.float32)
WRAP_RY = np.array([.20, .17, .21, .24, .33], np.float32)
def wrap_span(v):   # (right edge, left edge) in degrees: the left flap crosses over the right one down to the knees
    left = 194 - 42 * ss(.55, 1, v); right = np.minimum(left, 176 - 24 * ss(.55, 1, v)); return right, left
def wrap_point(u, v):
    r_, l_ = wrap_span(v); th = np.radians(-r_ + (r_ + l_) * u); dg = np.degrees(th)
    ztop = 1.36 - .17 * ss(110, 185, np.abs(dg))                                             # V neckline at the front
    z = ztop + (.012 - ztop) * v
    zq = np.clip(z, 0, 1.36)
    rx = np.interp(-zq, -WRAP_Z, WRAP_RX); ry = np.interp(-zq, -WRAP_Z, WRAP_RY)
    over = 1 + .05 * ss(160, 192, dg)                                                        # the top flap lies on the other
    fold = over * (1 + v ** 1.3 * (.03 * np.sin(th * 9 + .4) + .012 * np.sin(th * 19 + 1.3)))
    saw = np.abs(((th * 10 / np.pi) % 2) - 1) * 2 - 1
    z = np.maximum(z + .026 * ss(.88, 1, v) ** 2 * saw, .004)
    return np.stack([rx * fold * np.sin(th), .04 * v + ry * fold * np.cos(th), z], -1)

def collar_point(u, w):
    th = np.radians(125) * (2 * u - 1); a = np.abs(th) / np.radians(125)
    h = .18 * (1 - a ** 1.6) * (.86 + .14 * np.abs(np.cos(th * 3.5)) ** 3) + .015
    rx = .15 + .075 * w ** 1.4; ry = .14 + .075 * w ** 1.4
    return np.stack([rx * np.sin(th), .03 + ry * np.cos(th), 1.54 + h * w], -1)

def grid(fn, nu, nv, u0=0., u1=1., v0=0., v1=1., flip=False, torn=None):
    U, Vv = np.meshgrid(np.linspace(0, 1, nu + 1), np.linspace(0, 1, nv + 1), indexing='ij')
    P = fn(U, Vv).reshape(-1, 3)
    uv = np.stack([u0 + (u1 - u0) * U, 1 - (v0 + (v1 - v0) * Vv)], -1).reshape(-1, 2)
    idx = lambda i, j: i * (nv + 1) + j
    f = [(idx(i, j), idx(i, j + 1), idx(i + 1, j + 1), idx(i + 1, j)) for i in range(nu) for j in range(nv)
         if torn is None or not torn((i + .5) / nu, (j + .5) / nv)]
    if flip: f = [x[::-1] for x in f]
    par = np.stack([U.ravel(), Vv.ravel()], -1)
    used = np.unique(np.array(f).ravel()); remap = -np.ones(len(P), int); remap[used] = np.arange(len(used))
    f = [tuple(remap[i] for i in x) for x in f]
    return P[used], f, uv[used], par[used]

def tatters(seed, bands, depth, holes=0, hole_v=(.55, .95)):
    """rips up from the hem (V-shaped, random depth per band) and a few holes"""
    r = np.random.default_rng(seed); dep = depth * r.random(bands) ** 1.6; off = r.random(bands)
    hs = [(r.uniform(0, 1), r.uniform(*hole_v), r.uniform(.008, .022), r.uniform(.015, .05)) for _ in range(holes)]
    def torn(u, v):
        b = min(int(u * bands), bands - 1); fr = u * bands - b
        if v > 1 - dep[b] * (1 - abs(2 * ((fr + off[b] * .5) % 1) - 1)) * 1.0: return True
        return any(((u - hu) / ru) ** 2 + ((v - hv) / rv) ** 2 < 1 for hu, hv, ru, rv in hs)
    return torn

def push_out(p, gap=.02):
    """keep the cloth off the body: move anything closer than gap (design units) out along the SDF gradient"""
    for _ in range(5):
        d = armor.armored(p); bad = d < gap
        if not bad.any(): break
        e = 1e-3; g = np.stack([(armor.armored(p[bad] + np.eye(3, dtype=np.float32)[k] * e) - d[bad]) / e for k in range(3)], -1)
        p[bad] += (g / np.linalg.norm(g, axis=1, keepdims=True)) * (gap - d[bad])[:, None]
    return p

(mu, mv), (wu, wv), (ku, kw) = BUDGET['cloak']
mp, mf, muv, mpar = grid(mantle_point, mu, mv, 0, 1, 0, .30, torn=tatters(5, 34, .3, 3, (.5, .9)))
wp, wf, wuv, wpar = grid(wrap_point, wu, wv, 0, 1, .30, 1., torn=tatters(9, 46, .2, 9))
lp, lf, luv, lpar = grid(collar_point, ku, kw, 0, 1, 0, .02, flip=True)
mp = push_out(mp, .022); wp = push_out(wp, .018)
# the mantle must also clear the robe beneath it
parts_ = [(mp, mf, muv, mpar, 0), (wp, wf, wuv, wpar, 1), (lp, lf, luv, lpar, 2)]
P, Fc, UV, PAR = [], [], [], []
for p, f, uv, par, k in parts_:
    off = sum(len(x) for x in P); P.append(p); UV.append(uv); PAR.append(np.c_[par, np.full(len(par), k)])
    Fc += [tuple(i + off for i in x) for x in f]
P = np.concatenate(P); PAR = np.concatenate(PAR)
cloak = obj_from('Cloak', P, Fc, ['cloak', 'lining'], uv=np.concatenate(UV))
# faces must point outwards (away from the body axis); checked on the mantle
c = np.array([np.mean([P[i] for i in f], 0) for f in Fc[:200]]); nn = np.array([np.cross(P[f[1]] - P[f[0]], P[f[3]] - P[f[0]]) for f in Fc[:200]])
if (np.sum(nn[:, :2] * c[:, :2], 1) < 0).mean() > .5: cloak.data.flip_normals()
pin_i = int(np.argmin(np.linalg.norm(mpar - [.05, .55], axis=1)))
pin_p = mp[pin_i]
nb = np.argsort(np.linalg.norm(mp - pin_p, axis=1))[1:7]
_, _, vt = np.linalg.svd(mp[nb] - mp[nb].mean(0)); pin_n = vt[2].astype(np.float32)
if pin_n[1] > 0: pin_n = -pin_n
bake(cloak, [('SOLIDIFY', dict(thickness=.009, offset=-1, use_rim=True, material_offset=1, material_offset_rim=0, use_even_offset=True))])
nv0 = len(P); cloak_param = np.concatenate([PAR, PAR])[:len(cloak.data.vertices)]   # solidify appends the shell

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

# ------------------------------------------------------------------ a heavy chain across his chest, over the cloak
cloth_outer = P
def chain_path():
    ctrl = [(.34, 1.47), (.2, 1.38), (.06, 1.28), (-.08, 1.18), (-.22, 1.08), (-.32, .99)]
    xs = np.interp(np.linspace(0, 1, 60), np.linspace(0, 1, len(ctrl)), [c[0] for c in ctrl])
    zs = np.interp(np.linspace(0, 1, 60), np.linspace(0, 1, len(ctrl)), [c[1] for c in ctrl])
    pts = []
    for x, z in zip(xs, zs):
        near = np.hypot(cloth_outer[:, 0] - x, cloth_outer[:, 2] - z) < .03
        near &= cloth_outer[:, 1] < 0
        y = cloth_outer[near, 1].min() - .018 if near.any() else -.3
        pts.append([x, y, z])
    pts = np.array(pts, np.float32)
    for _ in range(6): pts[1:-1] = (pts[:-2] + pts[1:-1] * 2 + pts[2:]) / 4
    seg = np.r_[0, np.cumsum(np.linalg.norm(np.diff(pts, axis=0), axis=1))]
    n = int(seg[-1] / .021)
    return np.stack([np.interp(np.linspace(0, seg[-1], n), seg, pts[:, k]) for k in range(3)], -1)
cp_ = chain_path(); chv, chf = [], []
for i in range(len(cp_) - 1):
    a_, b_ = cp_[i], cp_[i + 1]; t_ = nrm(b_ - a_); c_ = (a_ + b_) / 2
    sidev = nrm(np.cross(t_, [0, 1, 0])) if i % 2 == 0 else nrm(np.cross(t_, nrm(np.cross(t_, [0, 1, 0]))))
    loop = [c_ + t_ * .015 * math.cos(q) + sidev * .0085 * math.sin(q) for q in np.linspace(0, 2 * math.pi, 13)]
    v, f = tube(loop, [.0034] * 13, BUDGET['link'])
    chf += [tuple(j + len(chv) for j in x) for x in f]; chv += list(v)
chain = obj_from('Chain', np.array(chv), chf, ['claw'])

# ------------------------------------------------------------------ skeleton
mir = lambda p: np.array([-p[0], p[1], p[2]], np.float32)
BONES = [  # name, head, tail, parent, deform
    ('Root', V(0, 0, 0), V(0, 0, .12), None, False),
    ('Hips', PELVIS, WAIST, 'Root', True),
    ('Spine', WAIST, CHEST, 'Hips', True),
    ('Chest', CHEST, NECK0, 'Spine', True),
    ('Neck', NECK0, NECK1, 'Chest', True),
    ('Head', NECK1, V(0, 0, HEAD_TOP), 'Neck', True),
    ('Jaw', V(0, .0035, 1.545), V(0, -.11, 1.46), 'Head', True),
    ('Hat', HAT_BASE, HAT_BASE + hat_up * .25, 'Head', True),
    ('Halo', HALO_C, HALO_C + V(0, .08, 0), 'Chest', True),
    ('CloakBack1', V(0, .24, 1.05), V(0, .25, .72), 'Hips', True),
    ('CloakBack2', V(0, .25, .72), V(0, .27, .38), 'CloakBack1', True),
    ('CloakBack3', V(0, .27, .38), V(0, .32, .02), 'CloakBack2', True),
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
        (f'CloakSide1_{sd}', f(V(.27, .02, 1.0)), f(V(.30, .03, .52)), 'Hips', True),
        (f'CloakSide2_{sd}', f(V(.30, .03, .52)), f(V(.38, .05, .02)), f'CloakSide1_{sd}', True),
        (f'CloakFront1_{sd}', f(V(.12, -.2, 1.0)), f(V(.14, -.23, .52)), 'Hips', True),
        (f'CloakFront2_{sd}', f(V(.14, -.23, .52)), f(V(.19, -.29, .02)), f'CloakFront1_{sd}', True),
    ]
    for name, k, m, t, c in FINGERS:
        BONES += [(f'{name}1_{sd}', f(k), f(m), f'Hand_{sd}', True), (f'{name}2_{sd}', f(m), f(t), f'{name}1_{sd}', True)]
for fname, a in FLAME_BONES:
    fh = SKO + SK * np.array([.07 * math.cos(a), .07 * math.sin(a), .03], np.float32)
    BONES.append((fname, fh, fh + np.array([0, .03, .12], np.float32), 'Head', True))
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
for nm_, o in armor_objs.items():
    sd = nm_[-1] if nm_[-2] == '_' else None
    if nm_.startswith('gauntlet'): cands = hand_c(sd)
    elif nm_.startswith('pauldron'): cands = ['Chest', f'Clavicle_{sd}', f'UpperArm_{sd}']
    else: cands = body_c
    wd = nearest_weights(verts(o), cands, RAD, tau=.15 if nm_.startswith('gauntlet') else .22)
    if nm_.startswith('pauldron'):          # plate stays rigid-ish: lean on the upper arm and clavicle
        for k in wd: wd[k] = wd[k] * (.5 if k == 'Chest' else 1)
        tot = sum(wd.values()); wd = {k: x / tot for k, x in wd.items()}
    write_weights(o, wd)
one = lambda o, b: write_weights(o, {b: np.ones(len(o.data.vertices), np.float32)})
one(cracks, 'Head')
write_weights(claws, {bn: (claw_bone == bn).astype(np.float32) for bn in np.unique(claw_bone)})
fw = ss(0, .35, flame_s).astype(np.float32); fwd = {'Head': 1 - fw}
for i, (fname, _) in enumerate(FLAME_BONES): fwd[fname] = fw * (flame_bone == i)
write_weights(flames, fwd)
write_weights(teeth, {'Head': np.ones(len(teeth.data.vertices), np.float32)})
write_weights(teeth_low, {'Jaw': np.ones(len(teeth_low.data.vertices), np.float32)})
write_weights(skull, {'Head': np.ones(len(skull.data.vertices), np.float32)})
write_weights(jaw, {'Jaw': np.ones(len(jaw.data.vertices), np.float32)})
write_weights(eyes, {'Head': np.ones(len(eyes.data.vertices), np.float32)})
write_weights(hat, {'Hat': np.ones(len(hat.data.vertices), np.float32)})
write_weights(halo, {'Halo': np.ones(len(halo.data.vertices), np.float32)})

def cloak_weights(par):
    u, v, part = par[:, 0], par[:, 1], par[:, 2].astype(int)
    w = {}
    def put(b, x): w[b] = w.get(b, 0) + x
    # mantle: chest + collarbones at the top, the upper arms along the sides (it lifts with them), back chain behind
    th = mantle_max(v) * (2 * u - 1); a = np.degrees(np.abs(th)); left = th > 0; m = part == 0
    top = 1 - ss(.15, .45, v)
    put('Chest', m * top * (1 - .5 * ss(40, 90, a)))
    clav = m * top * .5 * ss(40, 90, a); put('Clavicle_L', clav * left); put('Clavicle_R', clav * ~left)
    rest = m * (1 - top)
    armw = rest * .5 * ss(40, 75, a) * (1 - ss(145, 165, a)); put('UpperArm_L', armw * left); put('UpperArm_R', armw * ~left)
    rest = rest - armw
    put('Chest', rest)
    # robe: chest and spine above the waist, then the cloth chains (back / sides / front flaps) down to the hem
    r_, l_ = wrap_span(v); dg = -r_ + (r_ + l_) * u; a = np.abs(dg); left = dg > 0; m = part == 1
    flapL = m * ss(150, 175, dg)                         # the crossing flap belongs to his left side
    z = 1.36 - 1.35 * v
    torso = m * ss(1.0, 1.15, z)
    put('Chest', torso * ss(1.15, 1.28, z)); put('Spine', torso * (1 - ss(1.15, 1.28, z)))
    rest = m * (1 - ss(1.0, 1.15, z))
    hips = rest * (1 - ss(.75, .95, 1 - (z / 1.0)))       # just below the waist the hips carry it
    put('Hips', rest * (1 - ss(.0, .25, (1.0 - z) / .9)))
    rest = rest * ss(.0, .25, (1.0 - z) / .9)
    back = 1 - ss(35, 75, a); front = ss(115, 150, a); side = 1 - back - front
    t3 = np.clip((1.0 - z) / 1.0, 0, 1) * 3; t2 = np.clip((1.0 - z) / 1.0, 0, 1) * 2
    for i in range(3):
        x = rest * back * np.clip(1 - np.abs(t3 - i - .5), 0, 1)
        if i == 0: x = x + rest * back * (t3 < .5)
        if i == 2: x = x + rest * back * (t3 > 2.5)
        put(f'CloakBack{i + 1}', x)
    isl = np.where(flapL > .5, True, left)
    for chain, amt in (('CloakSide', side), ('CloakFront', front)):
        for i in range(2):
            x = rest * amt * np.clip(1 - np.abs(t2 - i - .5), 0, 1)
            if i == 0: x = x + rest * amt * (t2 < .5)
            if i == 1: x = x + rest * amt * (t2 > 1.5)
            put(f'{chain}{i + 1}_L', x * isl); put(f'{chain}{i + 1}_R', x * ~isl)
    # collar: Chest at the base, Neck at the top
    m = part == 2; hgt = v
    put('Chest', m * (1 - .45 * hgt)); put('Neck', m * .45 * hgt)
    tot = sum(w.values()) + 1e-9; return {k: x / tot for k, x in w.items()}
cw = cloak_weights(cloak_param); write_weights(cloak, cw)
cv_ = verts(cloak); ni = int(np.argmin(np.linalg.norm(cv_[:nv0] - pin_p, axis=1)))
write_weights(pin, {k: np.full(len(pin.data.vertices), x[ni], np.float32) for k, x in cw.items() if x[ni] > .004})
chp = verts(chain); ci = np.argmin(np.linalg.norm(cv_[:nv0][None, ::7] - chp[::1, None], axis=2), axis=1) * 7
write_weights(chain, {k: x[ci].astype(np.float32) for k, x in cw.items() if (x[ci] > .004).any()})

# ------------------------------------------------------------------ join, scale to HEIGHT, bind
parts = [body, *armor_objs.values(), skull, jaw, claws, teeth, teeth_low, cracks, eyes, flames, chain, hat, halo, cloak, pin]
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

def hunch():
    """not a graceful god: shoulders forward and up, head thrust down and forward, knees bent, fists clenched"""
    p = {'Spine': [(X, 7)], 'Chest': [(X, 11)], 'Neck': [(X, 12)], 'Head': [(X, -14)],
         'Clavicle_L': [(Z, -9), (Y, -7)], 'Clavicle_R': mirror_rots([(Z, -9), (Y, -7)]),
         'UpperArm_L': [(X, -8), (Y, -7)], 'UpperArm_R': mirror_rots([(X, -8), (Y, -7)]),
         'ForeArm_L': [(X, -24)], 'ForeArm_R': [(X, -24)], 'Hand_L': [(X, -8)], 'Hand_R': [(X, -8)],
         'Thigh_L': [(X, -9), (Y, -4)], 'Thigh_R': mirror_rots([(X, -9), (Y, -4)]),
         'Shin_L': [(X, 16)], 'Shin_R': [(X, 16)], 'Foot_L': [(X, -7), (Y, 4)], 'Foot_R': mirror_rots([(X, -7), (Y, 4)])}
    return p

def idle_pose(t, T=4.):
    ph = 2 * math.pi * t / T; b = math.sin(ph)
    p = {
        'Hips': [(Z, 1.5 * math.sin(ph * .5 * 2))],
        'Spine': [(X, -2 * b)], 'Chest': [(X, -3.2 * b), (Z, 1.5 * math.sin(ph + 1))],
        'Neck': [(X, 1.5 * b)], 'Head': [(Z, 5 * math.sin(ph + .4)), (X, 3 * math.sin(2 * ph) - 2), (Y, 3 * math.sin(ph + 2))],
        'Jaw': [(X, 2.5 + 2.5 * math.sin(2 * ph))],
        'Halo': [(Y, 6 * math.sin(ph))],
        'Hat': [(X, .8 * math.sin(2 * ph))],
        'UpperArm_L': [(Y, -2 - 2 * b), (X, 2 * b)], 'UpperArm_R': mirror_rots([(Y, -2 - 2 * b), (X, 2 * b)]),
        'ForeArm_L': [(X, -6 - 3 * b)], 'ForeArm_R': [(X, -6 - 3 * b)],
    }
    for sd, o in (('L', 0), ('R', 1.3)):
        c = curl(sd, {'*': 70 + 6 * math.sin(ph * 2 + o), 'Index': 64 + 8 * math.sin(ph * 2 + o + 1)}, thumb=42)
        p = merge(p, c)
        sx = 1 if sd == 'L' else -1
        p[f'CloakSide1_{sd}'] = [(Y, -sx * 1.5 * math.sin(ph + .5))]; p[f'CloakSide2_{sd}'] = [(Y, -sx * 2 * math.sin(ph))]
        p[f'CloakFront2_{sd}'] = [(X, 1.5 * math.sin(ph + 1 + o))]
    for i in range(3): p[f'CloakBack{i + 1}'] = [(X, 1.5 * math.sin(ph - i * .7))]
    return merge(hunch(), p)

def walk_pose(t, T=2.4):
    ph = 2 * math.pi * t / T; s, c = math.sin(ph), math.cos(ph)
    p = {'Hips': [(Z, 7 * s), (Y, 4 * c)], 'Spine': [(Z, -3 * s), (X, 2)], 'Chest': [(Z, -4 * s), (X, 3)],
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
        arm = -9 * sl
        p[f'UpperArm_{sd}'] = [(Y, -sx * 4), (X, -arm)]
        p[f'ForeArm_{sd}'] = [(X, -14 - 10 * max(0, -sl))]
        p = merge(p, curl(sd, 70, thumb=42))
        p[f'CloakSide1_{sd}'] = [(X, -.35 * thigh + 2), (Y, -sx * 1.5)]
        p[f'CloakSide2_{sd}'] = [(X, 3 + 3 * math.sin(2 * ph + o - .8))]
        p[f'CloakFront1_{sd}'] = [(X, -.75 * thigh)]
        p[f'CloakFront2_{sd}'] = [(X, .25 * thigh + .3 * knee)]
    for i in range(3): p[f'CloakBack{i + 1}'] = [(X, 3 + 2 * i + 3 * math.sin(2 * ph - i * .9))]
    loc = {'Root': (0, 0, .02 * math.cos(2 * ph) - .022)}
    return merge(hunch(), p), loc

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
        'CloakBack1': [(X, 4)], 'CloakBack2': [(X, 3)],
    }, curl('R', -8, thumb=-10), curl('L', 5, thumb=0))
    point = merge({
        'UpperArm_R': mirror_rots([(Y, -14), (X, -62)]), 'ForeArm_R': [(X, -8)], 'Hand_R': [(X, 8)],
        'UpperArm_L': [(Y, -30), (X, 10)], 'ForeArm_L': [(X, -30)],
        'Chest': [(X, 10), (Z, -10)], 'Spine': [(X, 5)], 'Head': [(X, 16), (Z, -8)], 'Neck': [(X, 5)],
        'Jaw': [(X, 16)], 'Halo': [(Y, 10)], 'Hips': [(Z, -4)],
        'CloakFront1_R': [(X, -6)], 'CloakBack1': [(X, 3)], 'CloakBack2': [(X, 4)],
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
        t = fr / FPS; pose, loc = fn(t); pose = dict(pose)
        for i, (fname, a) in enumerate(FLAME_BONES):     # flicker: whole cycles per clip, so loops stay seamless
            c1, c2 = (3 + i % 3) * length / 2.4, (5 + i % 2) * length / 2.4
            ph = 2 * math.pi * t / length
            pose[fname] = [(X, 9 * math.sin(round(c1) * ph + i)), (Y, 7 * math.sin(round(c2) * ph + 2 * i))]
        key_pose(fr + 1, pose, loc)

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
