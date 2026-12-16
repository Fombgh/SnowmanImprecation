# Slushcrawler: a melted, crawling zombie snowman built from the Snowman player model.
# Left arm torn off at the shoulder (splintered stick stump in a torn socket); the right arm holds the severed
# left arm by its broken end, so the left mitten at the far end gives it a much longer reach.
# Usage: python build_slushcrawler.py <SnowmanPlayer.blend> <out_dir>
# Blender space: forward = -Y, character's left = +X, up = +Z. 1 unit = 1 m.
import bpy, bmesh, sys, os, math, random
from mathutils import Vector, Matrix, Quaternion, noise

src, out = sys.argv[1], sys.argv[2]
os.makedirs(out, exist_ok=True)
random.seed(7)
bpy.ops.wm.open_mainfile(filepath=src)
scene = bpy.context.scene
FPS = 30
scene.render.fps = FPS

def sstep(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)

def nz(p, s=1.0):
    return noise.noise(Vector(p) * s)

def nzv(p, s=1.0):
    return noise.noise_vector(Vector(p) * s)

# ---------------------------------------------------------------- materials
def mat(name, rgb, rough=0.8, emit=None, alpha=1.0, vcol=False, metal=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    b = nt.nodes.new("ShaderNodeBsdfPrincipled")
    o = nt.nodes.new("ShaderNodeOutputMaterial")
    nt.links.new(b.outputs[0], o.inputs[0])
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if vcol:
        c = nt.nodes.new("ShaderNodeVertexColor")
        c.layer_name = "Col"
        nt.links.new(c.outputs["Color"], b.inputs["Base Color"])
    if emit:
        b.inputs["Emission Color"].default_value = (*emit[0], 1)
        b.inputs["Emission Strength"].default_value = emit[1]
    if alpha < 1:
        b.inputs["Alpha"].default_value = alpha
        try: m.surface_render_method = "BLENDED"
        except Exception: pass
    m.diffuse_color = (*rgb, alpha)
    return m

M_SNOW = mat("SC_Snow", (1, 1, 1), 0.42, vcol=True)
M_COAL = mat("SC_Coal", (0.02, 0.02, 0.025), 0.45)
M_CARROT = mat("SC_Carrot", (0.55, 0.20, 0.04), 0.75)
M_HAT = mat("SC_Hat", (0.03, 0.03, 0.035), 0.75)
M_MITTEN = mat("SC_Mitten", (0.40, 0.025, 0.035), 0.95)
M_CUFF = mat("SC_MittenCuff", (0.62, 0.60, 0.58), 1.0)
M_STICK = mat("SC_Stick", (0.20, 0.11, 0.05), 0.9)
M_RAWWOOD = mat("SC_BrokenWood", (0.78, 0.62, 0.40), 0.85)
M_MAW = mat("SC_Maw", (0.010, 0.012, 0.02), 0.35, emit=((0.25, 0.55, 1.0), 0.12))
M_WOUND = mat("SC_Wound", (0.20, 0.26, 0.33), 0.2)
M_ICE = mat("SC_Ice", (0.62, 0.80, 0.95), 0.06, alpha=0.85)
M_WATER = mat("SC_Meltwater", (0.40, 0.55, 0.68), 0.03, alpha=0.55)
M_GLOW = mat("SC_EyeGlow", (0.6, 0.9, 1.0), 0.3, emit=((0.55, 0.85, 1.0), 25.0))
MATS = [M_SNOW, M_COAL, M_CARROT, M_HAT, M_MITTEN, M_CUFF, M_STICK, M_RAWWOOD, M_MAW, M_WOUND, M_ICE, M_WATER, M_GLOW]
MI = {m.name: i for i, m in enumerate(MATS)}

# ---------------------------------------------------------------- source parts from the player model
player = bpy.data.objects["SnowmanPlayer"]
pb_player = player.pose.bones
# close the right mitten fully around the stick; left (severed) mitten half-curled like a claw
for sfx, amt in (("R", 1.0), ("L", 0.55)):
    for part in ("Fingers", "Thumb"):
        rest = player.data.bones[f"{part}_{sfx}"].matrix_local
        closed = player.data.bones[f"{part}_{sfx}_Closed"].matrix_local
        q = (rest.to_quaternion().inverted() @ closed.to_quaternion())
        pb_player[f"{part}_{sfx}"].rotation_mode = "QUATERNION"
        pb_player[f"{part}_{sfx}"].rotation_quaternion = Quaternion().slerp(q, amt)
bpy.context.view_layer.update()
dg = bpy.context.evaluated_depsgraph_get()

def grab(objname, mats=None):
    """Evaluated mesh of a player part (world space) -> list of (verts, faces, matnames)."""
    o = bpy.data.objects[objname].evaluated_get(dg)
    me = o.to_mesh()
    mw = o.matrix_world
    verts = [mw @ v.co for v in me.vertices]
    faces = []
    for p in me.polygons:
        mn = o.material_slots[p.material_index].material.name
        if mats is None or mn in mats:
            faces.append((list(p.vertices), mn))
    o.to_mesh_clear()
    return verts, faces

def island(verts, faces):
    """Keep only verts used by faces, reindex."""
    used = sorted({i for f, _ in faces for i in f})
    remap = {o: n for n, o in enumerate(used)}
    return [verts[i].copy() for i in used], [([remap[i] for i in f], m) for f, m in faces]

def split_islands(verts, faces):
    parent = list(range(len(verts)))
    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]; a = parent[a]
        return a
    for f, _ in faces:
        for i in f[1:]:
            ra, rb = find(f[0]), find(i)
            if ra != rb: parent[ra] = rb
    groups = {}
    for f, m in faces:
        groups.setdefault(find(f[0]), []).append((f, m))
    return [island(verts, fs) for fs in groups.values()]

HEAD_C0 = Vector((0, 0, 0.547)); BODY_C0 = Vector((0, 0, 0.21)); R0 = 0.21
hv, hf = grab("Snowman_Head")
bv, bf = grab("Snowman_Body")
hat = island(hv, [f for f in hf if f[1] in ("M_Hat", "M_Scarf")])      # hat + its red band
_bs = [bv[i] for f, m in bf if m == "M_Snow" for i in f]
BODY_C0 = Vector(((max(v.x for v in _bs) + min(v.x for v in _bs)) / 2, (max(v.y for v in _bs) + min(v.y for v in _bs)) / 2,
                  (max(v.z for v in _bs) + min(v.z for v in _bs)) / 2))
RB0 = (max(v.x for v in _bs) - min(v.x for v in _bs)) / 2
scarf = [f for f in bf if f[1] in ("M_Scarf", "M_ScarfStripe")]
scarf = island(bv, scarf) if scarf else None
for nm in ("M_Scarf", "M_ScarfStripe"):        # keep the player's scarf colours
    if nm in bpy.data.materials:
        m = bpy.data.materials[nm]; m.name = "SC_" + nm[2:]
        MATS.append(m); MI[m.name] = len(MATS) - 1
print("body", BODY_C0, RB0, "scarf", bool(scarf))
carrot = island(hv, [f for f in hf if f[1] == "M_Carrot"])
eyes = split_islands(*island(hv, [f for f in hf if f[1] == "M_Coal"]))
buttons = split_islands(*island(bv, [f for f in bf if f[1] == "M_Coal"]))
print("eyes", len(eyes), "buttons", len(buttons))

mit_R = island(*grab("Mitten_R"))
mit_L = island(*grab("Mitten_L"))
HAND_R0 = player.data.bones["Hand_R"].matrix_local.copy()
HAND_L0 = player.data.bones["Hand_L"].matrix_local.copy()
WRIST_R0 = player.data.bones["Wrist_R"].head_local.copy()
WRIST_L0 = player.data.bones["Wrist_L"].head_local.copy()

# remove the player model from the file; we build a fresh object
for o in list(bpy.data.objects):
    bpy.data.objects.remove(o)

# ---------------------------------------------------------------- part builder
PARTS = []   # dict(verts, faces[(idx, matname)], weights: fn(i, co) -> {bone: w}, smooth)

def add_part(verts, faces, weights, smooth=True, colors=None):
    if colors is None: colors = lambda i, co: snow_color(co)
    PARTS.append(dict(verts=verts, faces=faces, weights=weights, smooth=smooth, colors=colors))

def uv_sphere(center, r, segs, rings):
    verts, faces = [], []
    verts.append(center + Vector((0, 0, -r)))
    for j in range(1, rings):
        th = -math.pi / 2 + math.pi * j / rings
        for i in range(segs):
            ph = 2 * math.pi * i / segs
            verts.append(center + Vector((math.cos(th) * math.cos(ph) * r, math.cos(th) * math.sin(ph) * r, math.sin(th) * r)))
    verts.append(center + Vector((0, 0, r)))
    top = len(verts) - 1
    ring = lambda j, i: 1 + (j - 1) * segs + (i % segs)
    for i in range(segs):
        faces.append([0, ring(1, i + 1), ring(1, i)])
        faces.append([top, ring(rings - 1, i), ring(rings - 1, i + 1)])
    for j in range(1, rings - 1):
        for i in range(segs):
            faces.append([ring(j, i), ring(j, i + 1), ring(j + 1, i + 1), ring(j + 1, i)])
    return verts, faces

def frame_from(primary, secondary):
    """Orthonormal 3x3 with column0 = primary, column1 = secondary made orthogonal."""
    a = primary.normalized()
    b = (secondary - a * secondary.dot(a)).normalized()
    c = a.cross(b)
    return Matrix((a, b, c)).transposed()

def tube(a, b, r0, r1, segs=8, cap=True):
    d = b - a; n = d.normalized()
    q = n.to_track_quat("Z", "Y").to_matrix()
    verts, faces = [], []
    for k, (p, r) in enumerate(((a, r0), (b, r1))):
        for i in range(segs):
            ang = 2 * math.pi * i / segs
            verts.append(p + q @ Vector((math.cos(ang) * r, math.sin(ang) * r, 0)))
    for i in range(segs):
        faces.append([i, (i + 1) % segs, segs + (i + 1) % segs, segs + i])
    if cap:
        faces.append(list(reversed(range(segs))))
        faces.append(list(range(segs, 2 * segs)))
    return verts, faces

def splintered_stick(a, b, r0, r1, segs=7, splinter=0.03, seed=0):
    """Stick from a to b whose b end is snapped: a jagged crown of splinters in raw wood."""
    rnd = random.Random(seed)
    d = b - a; n = d.normalized(); L = d.length
    q = n.to_track_quat("Z", "Y").to_matrix()
    verts, faces = [], []
    for k, (z, r) in enumerate(((0, r0), (L, r1))):
        for i in range(segs):
            ang = 2 * math.pi * i / segs
            jit = rnd.uniform(-0.25, 0.25) * splinter if k else 0
            verts.append(a + q @ Vector((math.cos(ang) * r, math.sin(ang) * r, z + jit)))
    for i in range(segs):
        faces.append(([i, (i + 1) % segs, segs + (i + 1) % segs, segs + i], "SC_Stick"))
    faces.append((list(reversed(range(segs))), "SC_Stick"))
    c = len(verts); verts.append(a + q @ Vector((0, 0, L - splinter * 0.25)))
    for i in range(segs):
        ang = 2 * math.pi * (i + 0.5) / segs
        rr = r1 * rnd.uniform(0.35, 0.8)
        tip = a + q @ Vector((math.cos(ang) * rr, math.sin(ang) * rr, L + splinter * rnd.uniform(0.3, 1.0)))
        t = len(verts); verts.append(tip)
        i0, i1 = segs + i, segs + (i + 1) % segs
        faces.append(([i0, i1, t], "SC_BrokenWood"))
        faces.append(([i1, c, t], "SC_BrokenWood"))
        faces.append(([c, i0, t], "SC_BrokenWood"))
    return verts, faces

def rigid(bone):
    return lambda i, co: {bone: 1.0}

# ---------------------------------------------------------------- layout (rest pose = crawling)
BODY_C = Vector((0.0, 0.06, 0.115))
BODY_S = Vector((1.22, 1.38, 0.60))
HEAD_C = Vector((0.03, -0.20, 0.25))
HEAD_ROT = (Matrix.Rotation(math.radians(-14), 3, "Y") @ Matrix.Rotation(math.radians(5), 3, "X")
            @ Matrix.Rotation(math.radians(8), 3, "Z"))       # roll toward its left, nose pitched down, looking slightly to its right
SHOULDER_R = Vector((-0.235, -0.07, 0.165))
SOCKET_L = Vector((0.245, -0.05, 0.165))
GRIP_R = Vector((-0.17, -0.50, 0.085))        # where the right fist holds the severed arm
SEV_DIR = Vector((0.06, -1.0, -0.13)).normalized()
SEV_LEN = 0.36
SEV_BREAK = GRIP_R - SEV_DIR * 0.055          # snapped end sticks out behind the fist
SEV_END = GRIP_R + SEV_DIR * SEV_LEN          # left wrist at the far end
ELBOW_R = Vector((-0.39, -0.24, 0.30))

def head_world(p_local_from_c):
    return HEAD_C + HEAD_ROT @ p_local_from_c

# ---------------------------------------------------------------- melt fields
def melt_body(p):
    """Original body-sphere point -> slumped, melted body."""
    l = (p - BODY_C0B) / R0             # unit sphere
    q = Vector((l.x * BODY_S.x, l.y * BODY_S.y, l.z * BODY_S.z)) * R0
    q = q + BODY_C
    t = sstep(-0.01, 0.20, q.z)
    spread = 1 + 0.38 * (1 - t) ** 2
    q.x = BODY_C.x + (q.x - BODY_C.x) * spread
    q.y = BODY_C.y + (q.y - BODY_C.y) * (1 + 0.25 * (1 - t) ** 2)
    if q.y > 0.12:                      # dragged trail behind it
        e = q.y - 0.12
        q.y += e * 0.75
        q.z *= max(0.35, 1 - e * 1.6)
        q.x *= 1 - min(0.25, e * 0.6)
    ang = math.atan2(q.y - BODY_C.y, q.x - BODY_C.x)
    lobe = 1 + 0.22 * (1 - t) ** 2 * nz(Vector((math.cos(ang), math.sin(ang), 0)) * 2.2 + Vector((4, 4, 0)), 1)
    q.x = BODY_C.x + (q.x - BODY_C.x) * lobe
    q.y = BODY_C.y + (q.y - BODY_C.y) * lobe
    nrm = Vector((q.x - BODY_C.x, q.y - BODY_C.y, 0))
    if nrm.length > 1e-6:
        ridge = abs(nz(Vector((ang * 2.6, 0, q.z * 1.2)), 3)) * t * (1 - t) * 4
        q += nrm.normalized() * 0.014 * ridge
    q += nzv(q, 7) * 0.022 + nzv(q, 19) * 0.006
    q.z -= 0.025 * (1 - t)
    q.z = max(q.z, 0.004 + 0.003 * nz(q, 30))
    return q

def melt_head_local(l):
    """Head-local point (relative to head centre, original orientation, front = -Y) -> drooped."""
    r = R0; q = l.copy()
    below = max(0.0, -q.z / r)
    q.z -= 0.045 * below ** 1.4
    bulge = 1 + 0.22 * below ** 1.5
    q.x *= bulge; q.y *= 1 + 0.12 * below ** 1.5
    # face slides down, more on its left (+X) side
    front = max(0.0, -q.y / r)
    lside = max(0.0, q.x / r)
    q.z -= front * (0.022 + 0.085 * lside * (0.6 + 0.4 * (1 - q.z / r)))
    q.z -= 0.05 * lside * below
    q.x += 0.02 * lside * front
    q += nzv(q + Vector((3, 1, 2)), 9) * 0.014 + nzv(q, 25) * 0.004
    return q

# ---------------------------------------------------------------- body
SEG, RING = 72, 44
BODY_C0B = Vector((0, 0, 0.21))
bvts, bfcs = uv_sphere(BODY_C0B, R0, SEG, RING)
bvts = [melt_body(v) for v in bvts]
body_faces = [(f, "SC_Snow") for f in bfcs]
# torn socket where the left arm was
sock_pt = min(bvts, key=lambda v: (v - SOCKET_L).length)
SOCKET = sock_pt.copy()
sock_n = (SOCKET - Vector((BODY_C.x, BODY_C.y, 0.10))).normalized()
wound_v = set()
for i, v in enumerate(bvts):
    d = (v - SOCKET).length
    rad = 0.085 * (1 + 0.28 * nz(v, 40))
    if d < rad:
        k = 1 - (d / rad) ** 2
        bvts[i] = v - sock_n * 0.055 * k + nzv(v, 50) * 0.004
        if d < rad * 0.82:
            wound_v.add(i)
body_faces = [(f, "SC_Wound" if all(i in wound_v for i in f) else m) for f, m in body_faces]
def body_w(i, co):
    b = sstep(0.0, 0.30, co.y)
    return {"Body": 1 - b, "Tail": b} if b > 0 else {"Body": 1.0}
add_part(bvts, body_faces, body_w)

BODY_C0B = Vector((0, 0, 0.21))
for bv_, bf_ in buttons:      # coal buttons slid down the melted belly
    vs = []
    c0 = sum(bv_, Vector()) / len(bv_)
    for v in bv_:
        q = melt_body(BODY_C0B + (c0 - BODY_C0) / RB0 * R0) + (v - c0) * 0.9
        q.z -= 0.012
        vs.append(q)
    add_part(vs, bf_, body_w)

# ---------------------------------------------------------------- head
hvts, hfcs = uv_sphere(Vector((0, 0, 0)), R0, SEG, RING)
MOUTH_V0 = math.radians(-19)
MOUTH_HW = 0.92                               # half width of the grin (radians around the head)
def saw(x):                                   # jagged 0..1 sawtooth for torn lips
    return abs((x % 1.0) * 2 - 1)
def mouth_mid(h):                             # corners curl UP into a grin
    return MOUTH_V0 + 0.36 * abs(h / MOUTH_HW) ** 2.2
def mouth_edges(h):
    u = min(1.0, abs(h) / MOUTH_HW)
    half = 0.15 * (1 - u ** 2) ** 0.7 + 0.012
    top = mouth_mid(h) + half + 0.022 * saw(h * 4.3 + 0.2) - 0.011
    bot = mouth_mid(h) - half * 1.15 - 0.022 * saw(h * 3.7 + 0.6) + 0.011
    return top, bot
maw_v = set()
for i, l in enumerate(hvts):
    h = math.atan2(l.x, -l.y)                 # 0 at the front
    v = math.asin(max(-1, min(1, l.z / R0)))
    if abs(h) > MOUTH_HW + 0.08: continue
    top, bot = mouth_edges(h)
    if abs(h) < MOUTH_HW and bot < v < top:
        mid = (top + bot) / 2; hh = max(0.01, (top - bot) / 2)
        e = max(((v - mid) / hh) ** 2, (h / MOUTH_HW) ** 6)
        depth = 0.08 * math.sqrt(max(0.0, 1 - e)) + 0.012
        hvts[i] = l * (1 - depth / R0)
        if e < 0.85: maw_v.add(i)
    else:                                     # snarling lip ridge just outside the edge
        d = min(abs(v - top), abs(v - bot)) if abs(h) < MOUTH_HW else abs(h) - MOUTH_HW
        if d < 0.07:
            hvts[i] = l * (1 + 0.035 * (1 - d / 0.07) ** 2)
hvts_m = [melt_head_local(l) for l in hvts]
head_faces = [(f, "SC_Maw" if all(i in maw_v for i in f) else "SC_Snow") for f in hfcs]
hw_ = [head_world(l) for l in hvts_m]
def head_w(i, co):
    k = 1 - sstep(0.06, 0.15, co.z)
    return {"Head": 1 - 0.6 * k, "Body": 0.6 * k} if k > 0 else {"Head": 1.0}
EYE_L = [sum(ev, Vector()) / len(ev) - HEAD_C0 for ev, _ in eyes]
def head_col(i, co):
    l = hvts[i]; ex = 0.0
    if l.y < 0:
        for e in EYE_L:
            dx = l.x - e.x - 0.008 * math.sin(l.z * 70 + e.x * 40)
            if l.z < e.z:
                ex += 1.6 * math.exp(-(dx / 0.013) ** 2) * (1 - sstep(0.0, 0.17, e.z - l.z))
        h = math.atan2(l.x, -l.y); vv = math.asin(max(-1, min(1, l.z / R0)))
        ex += 0.7 * math.exp(-((h / 1.0) ** 2 + ((vv - mouth_mid(h)) / 0.25) ** 2))
        for e in EYE_L:
            ex += 1.2 * math.exp(-((l - e).length / 0.045) ** 2)
    return snow_color(co, ex)
add_part(hw_, head_faces, head_w, colors=head_col)

def on_head(p_orig_world):
    """Accessory point in original player space -> world, following the head melt."""
    return head_world(melt_head_local(p_orig_world - HEAD_C0))

# eyes (left one sags with the face) + cold glowing pinpoints
for ev, ef in eyes:
    c0 = sum(ev, Vector()) / len(ev)
    cw = on_head(c0)
    vs = [cw + HEAD_ROT @ (v - c0) for v in ev]
    add_part(vs, ef, rigid("Head"))
    outward = HEAD_ROT @ (c0 - HEAD_C0).normalized()
    er = max((v - c0).length for v in ev)
    gv, gf = uv_sphere(cw + outward * (er - 0.005), 0.013, 10, 6)
    add_part(gv, [(f, "SC_EyeGlow") for f in gf], rigid("Head"))

# carrot nose bent down and drooping
cv, cf = carrot
base_y = max(v.y for v in cv)       # back of the carrot (toward the head)
tip_y = min(v.y for v in cv)
cvs = []
for v in cv:
    t = (base_y - v.y) / (base_y - tip_y)
    piv = Vector((0, base_y, v.z if False else 0.535))
    R = Matrix.Rotation(math.radians(-48 * t ** 1.3), 3, "X") @ Matrix.Rotation(math.radians(18 * t), 3, "Z")
    cvs.append(on_head(piv) + HEAD_ROT @ (R @ (v - piv)))
add_part(cvs, cf, rigid("Head"))

# hat: crushed and slipping off to its right side
hv_, hf_ = hat
hb = min(v.z for v in hv_)
hcen = Vector((0, 0, hb))
Rh = Matrix.Rotation(math.radians(-28), 3, "Y") @ Matrix.Rotation(math.radians(10), 3, "X")
hvs = []
for v in hv_:
    p = v - hcen
    p.z *= 0.8 - 0.12 * max(0, p.x / 0.15)          # crushed on one side
    p += nzv(v, 25) * 0.004 * min(1, p.z / 0.1)
    hvs.append(on_head(hcen + Vector((-0.05, 0.015, -0.03))) + HEAD_ROT @ (Rh @ p))
add_part(hvs, hf_, rigid("Head"))

# the player's scarf, slipped down and wrapped loosely under the drooping head
if scarf:
    sv_, sf_ = scarf
    zc = sum(v.z for v in sv_) / len(sv_)
    piv = Vector((0, 0, zc))
    out_ = []
    for v in sv_:
        p = v - piv
        p = Vector((p.x * 1.05, p.y * 1.05, p.z)) + nzv(v, 20) * 0.004
        out_.append(head_world(Vector((0, 0.01, -0.17)) + p))
    add_part(out_, sf_, head_w)

# icicle fangs along both jaws: uneven, with two long fangs in each corner of the grin
def fang(h, top, length, r):
    t_, b_ = mouth_edges(h)
    vv = (t_ - 0.012) if top else (b_ + 0.012)
    dirl = Vector((math.sin(h) * math.cos(vv), -math.cos(h) * math.cos(vv), math.sin(vv)))
    root = dirl * (R0 - 0.01)
    mid = mouth_mid(h)
    down = Vector((0, 0, -1 if top else 1))
    tipl = root + down * length - dirl * 0.016
    a = head_world(melt_head_local(root))
    b = a + HEAD_ROT @ (tipl - root)
    tv, tf = tube(a, b, r, 0.0008, 6)
    add_part(tv, [(f, "SC_Ice") for f in tf], rigid("Head"))
for k in range(13):
    h = -0.78 + 1.56 * k / 12 + random.uniform(-0.025, 0.025)
    long_ = abs(abs(h) - 0.5) < 0.07
    fang(h, True, (0.075 if long_ else random.uniform(0.028, 0.05)), 0.011 if long_ else random.uniform(0.006, 0.009))
for k in range(10):
    h = -0.66 + 1.32 * k / 9 + random.uniform(-0.03, 0.03)
    long_ = abs(abs(h) - 0.36) < 0.08
    fang(h, False, (0.055 if long_ else random.uniform(0.02, 0.038)), 0.009 if long_ else random.uniform(0.006, 0.008))

# ---------------------------------------------------------------- drips + icicles
def drip(p, length, r, bone):
    tv, tf = tube(p + Vector((0, 0, 0.004)), p - Vector((0, 0, length)), r, r * 0.12, 7)
    add_part(tv, [(f, "SC_Ice") for f in tf], rigid(bone))
cands = [(i, v) for i, v in enumerate(hw_) if 0.10 < v.z < 0.2 and (v - HEAD_C).z < -0.09]
random.shuffle(cands)
used = []
for i, v in cands:
    if len(used) >= 7: break
    if any((v - u).length < 0.05 for u in used): continue
    used.append(v); drip(v, random.uniform(0.03, min(0.09, v.z - 0.05)), random.uniform(0.008, 0.013), "Head")
for k in range(5):   # icicles hanging under the torn socket
    p = SOCKET + Vector((random.uniform(-0.03, 0.03), random.uniform(-0.03, 0.03), -0.05 + random.uniform(-0.01, 0.01)))
    p = min(bvts, key=lambda v: (v - p).length) + Vector((0.006, 0, 0))
    drip(p, random.uniform(0.025, 0.06), random.uniform(0.006, 0.01), "Body")

# slush chunks crusted around the socket rim
for k in range(7):
    a = 2 * math.pi * k / 7 + random.uniform(-0.2, 0.2)
    t1 = sock_n.cross(Vector((0, 0, 1))).normalized(); t2 = sock_n.cross(t1)
    p = SOCKET + (t1 * math.cos(a) + t2 * math.sin(a)) * 0.07 + sock_n * 0.005
    cv_, cf_ = uv_sphere(Vector((0, 0, 0)), 1, 7, 5)
    sc = Vector((random.uniform(0.012, 0.022), random.uniform(0.01, 0.018), random.uniform(0.008, 0.014)))
    Rr = Matrix.Rotation(random.uniform(0, 6.28), 3, sock_n)
    vs = [p + Rr @ Vector((v.x * sc.x, v.y * sc.y, v.z * sc.z)) + nzv(v * 3 + p * 10, 1) * 0.003 for v in cv_]
    add_part(vs, [(f, "SC_Snow") for f in cf_], rigid("Body"))

# ---------------------------------------------------------------- left arm stump
STUB_TIP = SOCKET + (sock_n * 1.0 + Vector((0, -0.25, -0.45))).normalized() * 0.10
sv, sf = splintered_stick(SOCKET - sock_n * 0.04, STUB_TIP, 0.019, 0.017, 7, 0.04, seed=3)
add_part(sv, sf, rigid("Stump_L"), smooth=False)
# a torn twig hanging off the stump
tv, tf = splintered_stick(STUB_TIP - (STUB_TIP - SOCKET) * 0.4, STUB_TIP - (STUB_TIP - SOCKET) * 0.4 + Vector((0.02, 0.012, -0.035)), 0.006, 0.005, 5, 0.01, seed=4)
add_part(tv, tf, rigid("Stump_L"), smooth=False)

# ---------------------------------------------------------------- right hand + arm
def place_hand(verts, faces, src_origin, src_primary, src_secondary, dst_origin, dst_primary, dst_secondary):
    R = frame_from(dst_primary, dst_secondary) @ frame_from(src_primary, src_secondary).transposed()
    return [dst_origin + R @ (v - src_origin) for v in verts], R

# right fist: its tube axis (grip W) runs along the severed stick, palm facing in and down
W_R = (HAND_R0.to_3x3() @ Vector((0, 1, 0)))            # bone Y = grip forward
up_R = HAND_R0.to_3x3() @ Vector((0, 0, 1))
tube_R = (W_R + up_R * 0.6).normalized()
palm_R = Vector((1, 0, 0))                               # right palm faces +X (inward) in the player
rv, Rr = place_hand(mit_R[0], mit_R[1], HAND_R0.translation, tube_R, palm_R,
                    GRIP_R, SEV_DIR, Vector((0.75, 0.0, -0.65)))
WRIST_R = GRIP_R + Rr @ (WRIST_R0 - HAND_R0.translation)
cen = sum(rv, Vector()) / len(rv)
on_line = GRIP_R + SEV_DIR * (cen - GRIP_R).dot(SEV_DIR)
shift = on_line - cen
rv = [v + shift for v in rv]; WRIST_R = WRIST_R + shift
print("fist shift", shift.length)
add_part(rv, mit_R[1], rigid("Hand_R"))

# right stick arm: shoulder -> elbow -> wrist with a few twigs
sv, sf = tube(SHOULDER_R - Vector((-0.03, 0, 0)), ELBOW_R, 0.016, 0.013, 8)
add_part(sv, [(f, "SC_Stick") for f in sf], rigid("UpperArm_R"), smooth=False)
kv, kf = uv_sphere(ELBOW_R, 0.016, 8, 6)
add_part(kv, [(f, "SC_Stick") for f in kf], rigid("ForeArm_R"), smooth=False)
sv, sf = tube(ELBOW_R, WRIST_R, 0.013, 0.010, 8)
add_part(sv, [(f, "SC_Stick") for f in sf], rigid("ForeArm_R"), smooth=False)
for (a, b, t, off, ln, bone) in ((SHOULDER_R, ELBOW_R, 0.55, Vector((-0.4, 0.2, 1)), 0.06, "UpperArm_R"),
                                 (ELBOW_R, WRIST_R, 0.45, Vector((-1, 0.3, 0.6)), 0.05, "ForeArm_R")):
    p = a + (b - a) * t
    tv, tf = tube(p, p + ((b - a).normalized() + off.normalized()).normalized() * ln, 0.006, 0.002, 5)
    add_part(tv, [(f, "SC_Stick") for f in tf], rigid(bone), smooth=False)

# ---------------------------------------------------------------- severed left arm (held by its broken end)
# left mitten on the far end: palm down, clawing at the ground
a_src = (HAND_L0.translation - WRIST_L0)
palm_L = Vector((-1, 0, 0))
dst_a = (SEV_DIR + Vector((0.15, 0, -0.55))).normalized()
lv, Rl = place_hand(mit_L[0], mit_L[1], WRIST_L0, a_src, palm_L, SEV_END, dst_a, Vector((0.2, 0, -1)))
lift = 0.004 - min(v.z for v in lv)
lv = [v + Vector((0, 0, lift)) for v in lv]
SEV_END = SEV_END + Vector((0, 0, lift))     # raise the stick end with the hand so they stay joined
SEV_DIR = (SEV_END - GRIP_R).normalized()
SEV_HAND_TIP = min(lv, key=lambda v: v.y)
add_part(lv, mit_L[1], rigid("SeveredHand"))
sv, sf = splintered_stick(SEV_END, SEV_BREAK, 0.011, 0.0135, 7, 0.03, seed=11)
add_part(sv, sf, rigid("SeveredArm"), smooth=False)
p = SEV_END + (SEV_BREAK - SEV_END) * 0.6
tv, tf = tube(p, p + (Vector((0.5, 0, 1)).normalized() + (SEV_BREAK - SEV_END).normalized() * 0.3).normalized() * 0.05, 0.005, 0.0018, 5)
add_part(tv, [(f, "SC_Stick") for f in tf], rigid("SeveredArm"), smooth=False)

print("hand lift", lift, "reach (m from body centre):", (SEV_HAND_TIP - BODY_C).length)

# ---------------------------------------------------------------- meltwater puddle under + behind it
pv, pf = [], []
NP = 48
pv.append(Vector((0, 0.10, 0.003)))
for i in range(NP):
    a = 2 * math.pi * i / NP
    d = Vector((math.cos(a), math.sin(a), 0))
    rx = 0.33 + 0.07 * nz(d * 2 + Vector((5, 0, 0)), 1.5)
    ry = 0.40 + (0.22 if d.y > 0 else 0.0) * d.y ** 2 + 0.06 * nz(d * 3, 1.2)
    pv.append(Vector((d.x * rx, 0.10 + d.y * ry, 0.003)))
for i in range(NP):
    pf.append(([0, 1 + i, 1 + (i + 1) % NP], "SC_Meltwater"))
add_part(pv, pf, rigid("Root"))

# ---------------------------------------------------------------- vertex colours for the snow (dirty, wet slush)
def snow_color(co, extra=0.0):
    clean = Vector((0.66, 0.70, 0.77)); dirty = Vector((0.06, 0.055, 0.05)); wet = Vector((0.30, 0.40, 0.52))
    z = co.z
    dirt = 0.9 * (1 - sstep(0.0, 0.16, z)) + 0.45 * max(0, nz(co, 9)) + 0.25 * max(0, nz(co, 31))
    dirt += 0.35 * (1 - sstep(0.0, 0.09, (co - SOCKET).length))
    dirt += 0.25 * sstep(0.15, 0.4, co.y) + extra
    dirt = min(1, max(0, dirt))
    c = clean.lerp(dirty, dirt)
    c = c.lerp(wet, 0.35 * (1 - sstep(0.0, 0.05, z)))
    return (c.x, c.y, c.z, 1.0)

# ---------------------------------------------------------------- armature
arm = bpy.data.armatures.new("SlushcrawlerRig")
rig = bpy.data.objects.new("Slushcrawler", arm)
scene.collection.objects.link(rig)
bpy.context.view_layer.objects.active = rig
rig.select_set(True)
bpy.ops.object.mode_set(mode="EDIT")
eb = arm.edit_bones
UP = Vector((0, 0, 1)); FWD = Vector((0, -1, 0))
def bone(name, h, t, parent=None, roll=UP, deform=True, connect=False):
    b = eb.new(name); b.head = h; b.tail = t; b.align_roll(roll)
    if parent: b.parent = eb[parent]; b.use_connect = connect
    b.use_deform = deform
    return b
bone("Root", Vector((0, 0, 0)), Vector((0, -0.12, 0)))
bone("Body", Vector((0, 0.05, 0.10)), Vector((0, -0.12, 0.17)), "Root")
bone("Tail", Vector((0, 0.18, 0.08)), Vector((0, 0.45, 0.03)), "Body")
bone("Head", HEAD_C, HEAD_C + HEAD_ROT @ Vector((0, -0.15, 0)), "Body", roll=HEAD_ROT @ UP)
bone("EyeCenter", head_world(Vector((0, -0.10, 0.04))), head_world(Vector((0, -0.15, 0.04))), "Head", roll=HEAD_ROT @ UP, deform=False)
bone("Stump_L", SOCKET, STUB_TIP, "Body", roll=UP)
bone("UpperArm_R", SHOULDER_R, ELBOW_R, "Body", roll=Vector((0, -1, 0)))
bone("ForeArm_R", ELBOW_R, WRIST_R, "UpperArm_R", roll=Vector((0, 0, 1)), connect=True)
bone("Hand_R", WRIST_R, GRIP_R, "ForeArm_R", roll=Vector((0, 0, 1)), connect=True)
bone("SeveredArm", GRIP_R, SEV_END, "Hand_R", roll=Vector((0, 0, 1)), connect=False)
bone("SeveredHand", SEV_END, SEV_HAND_TIP, "SeveredArm", roll=Vector((0, 0, 1)), connect=True)
bpy.ops.object.mode_set(mode="OBJECT")

# ---------------------------------------------------------------- one skinned mesh
bm = bmesh.new()
col = bm.loops.layers.float_color.new("Col")
dl = bm.verts.layers.deform.verify()
cl = bm.verts.layers.float_color.new("vc")
bone_names = [b.name for b in arm.bones]
bidx = {n: i for i, n in enumerate(bone_names)}
for part in PARTS:
    vs = [bm.verts.new(v) for v in part["verts"]]
    for i, v in enumerate(vs):
        v[cl] = part["colors"](i, v.co)
        for bn, w in part["weights"](i, v.co).items():
            if w > 0: v[dl][bidx[bn]] = w
    for f, m in part["faces"]:
        try:
            face = bm.faces.new([vs[i] for i in f])
        except ValueError:
            continue
        face.material_index = MI[m if m in MI else {"M_Coal": "SC_Coal", "M_Hat": "SC_Hat", "M_Carrot": "SC_Carrot",
                                                     "M_Mitten": "SC_Mitten", "M_MittenCuff": "SC_MittenCuff",
                                                     "M_Scarf": "SC_Scarf", "M_ScarfStripe": "SC_ScarfStripe"}[m]]
        face.smooth = part["smooth"]
bmesh.ops.remove_doubles(bm, verts=[v for v in bm.verts], dist=0.00001)
bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
for f in bm.faces:
    for lp in f.loops:
        lp[col] = tuple(lp.vert[cl]) if f.material_index == MI["SC_Snow"] else (1, 1, 1, 1)
me = bpy.data.meshes.new("Slushcrawler_Mesh")
bm.verts.layers.float_color.remove(cl)
bm.to_mesh(me); bm.free()
for m in MATS: me.materials.append(m)
mesh_obj = bpy.data.objects.new("Slushcrawler_Mesh", me)
scene.collection.objects.link(mesh_obj)
for n in bone_names:
    mesh_obj.vertex_groups.new(name=n)
mesh_obj.parent = rig
mod = mesh_obj.modifiers.new("Armature", "ARMATURE"); mod.object = rig
# drop unused material slots
used_mi = {p.material_index for p in me.polygons}
print("TRIS", sum(len(p.vertices) - 2 for p in me.polygons), "VERTS", len(me.vertices))

# ---------------------------------------------------------------- animation helpers
bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode="POSE")
PB = rig.pose.bones
for p in PB: p.rotation_mode = "QUATERNION"
def restq(name): return rig.data.bones[name].matrix_local.to_quaternion()

def set_rot(name, *rots):
    """rots: (world_axis, degrees) applied relative to the parent's posed frame, in rest-world axes."""
    q = Quaternion()
    for ax, deg in rots:
        q = Quaternion(Vector(ax).normalized(), math.radians(deg)) @ q
    B = restq(name)
    PB[name].rotation_quaternion = B.inverted() @ q @ B

def set_loc(name, v):
    PB[name].location = restq(name).inverted() @ Vector(v)

def key_all(frame):
    for p in PB:
        if p.name == "EyeCenter": continue
        p.keyframe_insert("rotation_quaternion", frame=frame)
        p.keyframe_insert("location", frame=frame)

def reset_pose():
    for p in PB:
        p.rotation_quaternion = Quaternion(); p.location = Vector(); p.scale = Vector((1, 1, 1))

# IK for the long arm (target = left wrist at the end of the severed arm), baked into FK afterwards
ik_t = bpy.data.objects.new("IK_Target", None); scene.collection.objects.link(ik_t)
pole = bpy.data.objects.new("IK_Pole", None); scene.collection.objects.link(pole)
pole.location = ELBOW_R + Vector((-0.6, 0.1, 0.6))
pole.parent = rig; pole.parent_type = "BONE"; pole.parent_bone = "Body"
pole.matrix_world = Matrix.Translation(ELBOW_R + Vector((-0.6, 0.1, 0.6)))
ik = PB["SeveredArm"].constraints.new("IK")
ik.target = ik_t; ik.chain_count = 4; ik.use_tail = True; ik.use_stretch = False
ik.pole_target = pole; ik.pole_angle = 0
PB["SeveredArm"].lock_ik_x = PB["SeveredArm"].lock_ik_y = PB["SeveredArm"].lock_ik_z = True   # held rigidly in the fist
PB["Hand_R"].lock_ik_y = True
PB["Hand_R"].ik_stiffness_x = PB["Hand_R"].ik_stiffness_z = 0.75
PB["UpperArm_R"].ik_stiffness_y = PB["ForeArm_R"].ik_stiffness_y = 0.8

# measure the natural pole angle so the rest pose is unchanged under IK
ik_t.location = SEV_END
def arm_err():
    bpy.context.view_layer.update()
    return (rig.matrix_world @ PB["ForeArm_R"].head - ELBOW_R).length + (rig.matrix_world @ PB["SeveredArm"].tail - SEV_END).length
best = None
for deg in range(-180, 180, 5):
    ik.pole_angle = math.radians(deg); e = arm_err()
    if best is None or e < best[0]: best = (e, deg)
for deg in [best[1] + d * 0.5 for d in range(-10, 11)]:
    ik.pole_angle = math.radians(deg); e = arm_err()
    if e < best[0]: best = (e, deg)
ik.pole_angle = math.radians(best[1])
print("pole angle", best)

def key_target(frame, pos):
    ik_t.location = pos
    ik_t.keyframe_insert("location", frame=frame)

def bake(action_name, f0, f1):
    """Bake the IK-driven pose into plain FK keys on a fresh action."""
    mats = {}
    order = [b.name for b in rig.data.bones]   # parents before children
    for f in range(f0, f1 + 1):
        scene.frame_set(f)
        mats[f] = {n: PB[n].matrix.copy() for n in order}
    rig.animation_data.action = None
    ik.mute = True
    act = bpy.data.actions.new(action_name)
    rig.animation_data.action = act
    for f in range(f0, f1 + 1):
        reset_pose()
        for n in order:
            PB[n].matrix = mats[f][n]
            bpy.context.view_layer.update()
        for p in PB:
            if p.name == "EyeCenter": continue
            p.keyframe_insert("rotation_quaternion", frame=f, group=p.name)
            p.keyframe_insert("location", frame=f, group=p.name)
    ik.mute = False
    act.use_fake_user = True
    if ik_t.animation_data: ik_t.animation_data.action = None
    return act

def lerpv(a, b, t): return a + (b - a) * t
X = (1, 0, 0); Y = (0, 1, 0); Z = (0, 0, 1)

def author(name, f0, f1, body_fn, target_fn):
    rig.animation_data_create()
    act = bpy.data.actions.new(name + "_src")
    rig.animation_data.action = act
    ik_t.animation_data_create()
    ik_t.animation_data.action = bpy.data.actions.new(name + "_ik")
    for f in range(f0, f1 + 1):
        reset_pose()
        body_fn(f)
        key_all(f)
        key_target(f, target_fn(f))
    for a in (act, ik_t.animation_data.action):
        for fc in getattr(a, "fcurves", []):
            for kp in fc.keyframe_points: kp.interpolation = "LINEAR"
    out_act = bake(name, f0, f1)
    return out_act

# ---------------------------------------------------------------- clips
REST_T = SEV_END.copy()
# Idle: 2.4 s loop. Slow wet breathing, dragging fingers, a sudden head twitch.
IDLE_N = 72
def idle_body(f):
    t = f / IDLE_N; s = math.sin(2 * math.pi * t)
    set_loc("Body", (0, 0, 0.008 * s))
    set_rot("Body", (X, 2.5 * s))
    set_rot("Tail", (X, -3 * s), (Z, 3 * math.sin(2 * math.pi * t + 1)))
    tw = math.exp(-((f - 44) / 1.6) ** 2) * 16 + math.exp(-((f - 49) / 1.2) ** 2) * -9
    set_rot("Head", (Y, 6 * math.sin(2 * math.pi * t + 0.6) + tw), (X, -3 * s), (Z, 5 * math.sin(2 * math.pi * t * 0.5 * 2)))
    set_rot("Stump_L", (Y, 10 * math.exp(-((f - 22) / 1.5) ** 2) - 6 * math.exp(-((f - 26) / 1.5) ** 2)), (X, 4 * s))
    set_rot("SeveredHand", (X, 6 * math.sin(2 * math.pi * t * 2)))
def idle_target(f):
    t = f / IDLE_N
    return REST_T + Vector((0.025 * math.sin(2 * math.pi * t), 0.03 * (math.cos(2 * math.pi * t) - 1) * 0.5, 0))

# Crawl: 1.0 s loop. Plant the far mitten, drag the melted body forward, reach again.
CRAWL_N = 30
STRIDE = 0.46
PULL = 17
CRAWL_SPEED = STRIDE / (PULL / FPS)        # ground speed while the hand is planted
AVG_SPEED = STRIDE / (CRAWL_N / FPS)       # root motion speed to move the object at
def crawl_target(f):
    front = REST_T + Vector((0.02, -STRIDE * 0.55, 0))
    back = REST_T + Vector((-0.02, STRIDE * 0.45, 0))
    if f <= PULL:
        return lerpv(front, back, f / PULL)
    t = (f - PULL) / (CRAWL_N - PULL)
    e = t * t * (3 - 2 * t)
    p = lerpv(back, front, e)
    p.z += 0.17 * math.sin(math.pi * t) ** 1.2
    p.x -= 0.06 * math.sin(math.pi * t)
    return p
def crawl_body(f):
    t = f / CRAWL_N
    if f <= PULL:
        u = f / PULL; surge = math.sin(math.pi * u)
        set_loc("Body", (0.012 * surge, -0.055 * surge, 0.02 * surge))
        set_rot("Body", (Y, -7 * surge), (X, -4 * surge))
        set_rot("Tail", (X, 5 * surge), (Z, -7 * surge))
        set_rot("Head", (X, -8 * surge), (Y, 6 * math.sin(math.pi * 2 * u)), (Z, -6 * surge))
        set_rot("SeveredHand", (X, -10 * surge))
        set_rot("Stump_L", (Z, 14 * surge), (X, -8 * surge))
    else:
        u = (f - PULL) / (CRAWL_N - PULL); lift = math.sin(math.pi * u)
        set_loc("Body", (0, 0.01 * lift, -0.004 * lift))
        set_rot("Body", (Y, 3 * lift))
        set_rot("Tail", (Z, 6 * lift))
        set_rot("Head", (X, 7 * lift), (Z, 5 * lift))
        set_rot("SeveredHand", (X, 35 * lift))     # dangles while it swings forward
        set_rot("Stump_L", (Z, -10 * lift), (Y, 8 * lift))

# Attack: 1.4 s. Rears up, whips the long arm overhead and slams it down far in front.
ATK_N = 42
def atk_target(f):
    keys = [(0, REST_T), (11, Vector((-0.42, -0.30, 0.62))), (14, Vector((-0.30, -0.75, 0.55))),
            (17, Vector((-0.06, -1.10, 0.03))), (25, Vector((-0.06, -1.06, 0.03))), (42, REST_T)]
    for (fa, a), (fb, b) in zip(keys, keys[1:]):
        if fa <= f <= fb:
            t = (f - fa) / (fb - fa); t = t * t * (3 - 2 * t)
            return lerpv(a, b, t)
    return REST_T
def atk_body(f):
    def env(fa, fb, fc, fd):
        if f < fa or f > fd: return 0.0
        if f < fb: return sstep(fa, fb, f)
        if f <= fc: return 1.0
        return 1 - sstep(fc, fd, f)
    rear = env(0, 11, 12, 16); lunge = env(13, 17, 24, 40)
    set_loc("Body", (0, 0.03 * rear - 0.10 * lunge, 0.07 * rear - 0.03 * lunge))
    set_rot("Body", (X, 14 * rear - 10 * lunge), (Y, -8 * rear + 6 * lunge))
    set_rot("Tail", (X, -8 * rear + 6 * lunge))
    set_rot("Head", (X, 24 * rear - 16 * lunge), (Y, -10 * rear))
    set_rot("Stump_L", (Z, 25 * rear - 10 * lunge))
    set_rot("SeveredHand", (X, -40 * rear + 50 * env(14, 16, 16, 20) - 10 * lunge))

# Death: 2.0 s, collapses and slumps into the puddle (ends still).
DIE_N = 60
def die_target(f):
    t = sstep(0, 40, f)
    return lerpv(REST_T, REST_T + Vector((-0.10, 0.06, 0)), t) + Vector((0, 0, 0.18 * math.sin(math.pi * sstep(0, 14, f)) * (f < 14)))
def die_body(f):
    t = sstep(4, 46, f); jerk = math.exp(-((f - 6) / 2.5) ** 2)
    set_loc("Body", (0.02 * t, 0.02 * t, -0.055 * t + 0.03 * jerk))
    set_rot("Body", (Y, 14 * t), (X, 10 * jerk))
    set_rot("Tail", (X, -6 * t))
    hd = sstep(18, 44, f)
    set_loc("Head", (0.03 * hd, -0.02 * hd, -0.07 * hd))
    set_rot("Head", (Y, 30 * hd + 12 * jerk), (X, -26 * hd), (Z, 12 * hd))
    set_rot("Stump_L", (Z, -25 * t))
    set_rot("SeveredHand", (X, 20 * sstep(30, 50, f)))

def ease(t): t = min(1.0, max(0.0, t)); return t * t * (3 - 2 * t)
# Jumpscare: 1.4 s. Rears up into the camera, long arm raised over its head, head thrashing, maw forward.
JS_N = 42
def js_target(f):
    up_ = ease(f / 6)
    p = lerpv(REST_T, Vector((-0.30, -0.42, 0.78)), up_)
    p += Vector((0.04 * math.sin(f * 1.7), 0.03 * math.sin(f * 2.3), 0.03 * math.sin(f * 1.9))) * up_
    return p
def js_body(f):
    up_ = ease(f / 6)
    sh = up_ * (1 - 0.4 * ease((f - 30) / 12))
    set_loc("Body", (0, 0.03 * up_, 0.13 * up_))
    set_rot("Body", (X, -12 * up_), (Y, 4 * math.sin(f * 2.1) * sh))
    set_rot("Head", (X, 4 * up_ - 6 * math.sin(f * 1.3) * sh), (Y, 14 * math.sin(f * 2.7) * sh), (Z, 10 * math.sin(f * 3.3 + 1) * sh))
    set_rot("Stump_L", (Z, 30 * up_ + 15 * math.sin(f * 3.1) * sh), (X, -10 * up_))
    set_rot("SeveredHand", (X, -35 * up_ + 15 * math.sin(f * 2.5) * sh))
    set_rot("Tail", (X, -10 * up_))

clips = [("Idle", IDLE_N, idle_body, idle_target), ("Crawl", CRAWL_N, crawl_body, crawl_target),
         ("Attack", ATK_N, atk_body, atk_target), ("Death", DIE_N, die_body, die_target),
         ("Jumpscare", JS_N, js_body, js_target)]
actions = []
for name, n, bf_, tf_ in clips:
    actions.append(author(name, 0, n, bf_, tf_))
# ================================================================ infection: kill the player, the player turns
# The player snowman (victim) stands in front of the Slushcrawler. KillPlayer: hooked with the severed arm,
# yanked off its base, pinned and bitten. PlayerTurns: the corpse twitches, melts, loses its left arm and sinks
# into the puddle, and a new Slushcrawler rises out of it. Both clips drive three skeletons together.
PLAYER_POS = Vector((0.0, -1.10, 0.0))
VR_B = RB0 * 0.9                       # how high the victim's body centre sits when it lies on its back
import shutil, tempfile
victim_src = os.path.join(tempfile.mkdtemp(), "victim.blend"); shutil.copy(src, victim_src)
with bpy.data.libraries.load(victim_src) as (lib_src, lib_dst):
    lib_dst.objects = list(lib_src.objects)
victim_objs = [o for o in lib_dst.objects if o is not None]
for o in victim_objs:
    scene.collection.objects.link(o)
victim = next(o for o in victim_objs if o.type == "ARMATURE")
victim.name = "Victim"
victim.location = PLAYER_POS
victim.rotation_euler = (0, 0, math.pi)
# in the cutscene copy, hang the stick arms off Root (not Body) so the melt squash doesn't skew them
bpy.ops.object.mode_set(mode="OBJECT")
bpy.context.view_layer.objects.active = victim
bpy.ops.object.mode_set(mode="EDIT")
for side in ("L", "R"):
    victim.data.edit_bones[f"Arm_{side}"].parent = victim.data.edit_bones["Root"]
bpy.ops.object.mode_set(mode="OBJECT")
bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode="POSE")
VPB = victim.pose.bones
for p in VPB: p.rotation_mode = "QUATERNION"

newborn = rig.copy(); newborn.data = rig.data.copy(); newborn.name = "Newborn"
newborn.animation_data_clear()
scene.collection.objects.link(newborn)
for c in list(newborn.pose.bones["SeveredArm"].constraints):
    newborn.pose.bones["SeveredArm"].constraints.remove(c)
newborn_mesh = mesh_obj.copy(); newborn_mesh.name = "Newborn_Mesh"
scene.collection.objects.link(newborn_mesh)
newborn_mesh.parent = newborn
newborn_mesh.modifiers["Armature"].object = newborn
NEWBORN_POS = Vector((0.05, -0.95, 0.0))
newborn.location = NEWBORN_POS
NPB = newborn.pose.bones
for p in NPB: p.rotation_mode = "QUATERNION"
bpy.context.view_layer.update()

def rot_on(rg, name, *rots):
    q = Quaternion()
    for ax, deg in rots:
        q = Quaternion(Vector(ax).normalized(), math.radians(deg)) @ q
    B = rg.data.bones[name].matrix_local.to_quaternion()
    rg.pose.bones[name].rotation_quaternion = B.inverted() @ q @ B
def loc_on(rg, name, v):
    rg.pose.bones[name].location = rg.data.bones[name].matrix_local.to_quaternion().inverted() @ Vector(v)
def scale_on(rg, name, s):
    rg.pose.bones[name].scale = Vector(s)
def reset_on(rg):
    for p in rg.pose.bones:
        p.rotation_quaternion = Quaternion(); p.location = Vector(); p.scale = Vector((1, 1, 1))
def arm_unit(side, rots, trans, keep_size=False, scale=1.0, lay_flat=0.0):
    """Move a stick arm + its mitten together as one piece (armature space), about the shoulder."""
    bpy.context.view_layer.update()
    a, h = VPB[f"Arm_{side}"], VPB[f"Hand_{side}"]
    Ma, Mh = a.matrix.copy(), h.matrix.copy()
    if keep_size:                       # undo the parents' melt squash so the stick keeps its shape
        Ma = Matrix.LocRotScale(Ma.translation, Ma.to_quaternion(), None)
        Mh = Matrix.LocRotScale(Mh.translation, Mh.to_quaternion(), None)
    sh = Ma.translation.copy()
    R = Quaternion()
    if lay_flat > 0:                    # turn the arm so it lies along the ground
        d = Ma.to_3x3() @ Vector((0, 1, 0)); flat = Vector((d.x, d.y, 0))
        if flat.length > 1e-4:
            R = Quaternion().slerp(d.rotation_difference(flat), lay_flat)
    for ax, deg in rots:
        R = Quaternion(Vector(ax).normalized(), math.radians(deg)) @ R
    D = Matrix.Translation(sh + Vector(trans)) @ R.to_matrix().to_4x4() @ Matrix.Scale(scale, 4) @ Matrix.Translation(-sh)
    a.matrix = D @ Ma
    bpy.context.view_layer.update()
    h.matrix = D @ Mh
    bpy.context.view_layer.update()

def author_fk(rg, name, n, fn):
    rg.animation_data_create()
    act = bpy.data.actions.new(name if rg is not newborn else name + "_newborn")
    if rg is victim: act.name = name + "_victim"
    rg.animation_data.action = act
    for f in range(0, n + 1):
        reset_on(rg)
        fn(f)
        bpy.context.view_layer.update()
        for p in rg.pose.bones:
            for path in ("rotation_quaternion", "location", "scale"):
                p.keyframe_insert(path, frame=f, group=p.name)
    rg.animation_data.action = None
    act.use_fake_user = True
    return act

def ease(t): t = min(1.0, max(0.0, t)); return t * t * (3 - 2 * t)
def bump(f, c, w): return math.exp(-((f - c) / w) ** 2)

KILL_N = 96
TURN_N = 181
HOOK = Vector((0.0, -0.86, 0.10))
DRAG = 0.28                                  # how far the victim's base is yanked toward the zombie
PIN_ROOT = Vector((0.0, -0.95, 0.22))        # zombie root while it lies on top of the victim
PIN_T = Vector((-0.30, -1.45, 0.03))         # long arm planted past the victim's head

# ---------------- victim (player snowman): armature space, it faces -Y there (world +Y, toward the zombie)
def victim_lying(f_kill):
    """Pose while falling/lying; f_kill in KillPlayer frames (clamped)."""
    fall = ease((f_kill - 18) / 16) ** 1.6 if f_kill > 18 else 0.0
    ang = -88 * fall
    drag = DRAG * ease((f_kill - 18) / 16)
    bounce = 0.03 * bump(f_kill, 36, 2.0)
    loc_on(victim, "Root", (0, -drag, VR_B * math.sin(math.radians(-ang)) + bounce))
    rot_on(victim, "Root", (X, ang))
    return fall

def victim_kill(f):
    startle = ease(f / 12) * (1 - ease((f - 18) / 4))
    fall = victim_lying(f)
    rot_on(victim, "Body", (X, 6 * startle))
    hj = sum(bump(f, c, 1.6) for c in (60, 70, 80))
    rot_on(victim, "Head", (X, 8 * startle - 14 * hj), (Z, 10 * math.sin(f * 0.9) * bump(f, 45, 10)))
    flail = bump(f, 50, 14)
    drop = ease((f - 84) / 12)
    for side, sg in (("R", 1), ("L", -1)):
        up = 30 * startle - 35 * drop
        arm_unit(side, [((0, 1, 0), sg * up), ((1, 0, 0), 25 * flail * math.sin(f * 0.8 + sg))], (0, 0, 0))

RIP = 0
def lerp_q(a, b, t): return a.slerp(b, min(1.0, max(0.0, t)))
def apply_unit(side, pivot, q, t):
    """Rigidly move a stick arm + mitten: p -> pivot + t + q @ (p - pivot) (armature space)."""
    bpy.context.view_layer.update()
    D = Matrix.Translation(pivot + t) @ q.to_matrix().to_4x4() @ Matrix.Translation(-pivot)
    a, h = VPB[f"Arm_{side}"], VPB[f"Hand_{side}"]
    Ma, Mh = a.matrix.copy(), h.matrix.copy()
    a.matrix = D @ Ma; bpy.context.view_layer.update()
    h.matrix = D @ Mh; bpy.context.view_layer.update()
def aim_arm(side, wrist_to):
    """Swing (and stretch) a stick arm about its shoulder so its wrist lands on wrist_to; the mitten follows."""
    bpy.context.view_layer.update()
    a, h = VPB[f"Arm_{side}"], VPB[f"Hand_{side}"]
    S, T = a.head.copy(), a.tail.copy()
    R = (T - S).rotation_difference(wrist_to - S)
    k = (wrist_to - S).length / max(1e-5, (T - S).length)
    Ma, Mh = a.matrix.copy(), h.matrix.copy()
    a.matrix = (Matrix.Translation(S) @ R.to_matrix().to_4x4() @ Matrix.Translation(-S)) @ Ma
    bpy.context.view_layer.update()
    a.scale = Vector((1, k, 1))
    bpy.context.view_layer.update()
    h.matrix = Matrix.Translation(wrist_to) @ R.to_matrix().to_4x4() @ Matrix.Translation(-T) @ Mh
    bpy.context.view_layer.update()
def grip_mitten(side, amt):
    for part in ("Fingers", "Thumb"):
        rest = victim.data.bones[f"{part}_{side}"].matrix_local
        closed = victim.data.bones[f"{part}_{side}_Closed"].matrix_local
        q = rest.to_quaternion().inverted() @ closed.to_quaternion()
        VPB[f"{part}_{side}"].rotation_quaternion = Quaternion().slerp(q, amt)

def victim_turn(f):
    victim_lying(KILL_N)
    tw = bump(f, 24, 1.5) - 0.7 * bump(f, 28, 1.5)
    rot_on(victim, "Body", (X, 6 * tw))
    m = ease((f - 32) / 45)                               # melt
    vanish = max(1 - ease((f - 78) / 24), 0.001)          # sinks into the puddle
    scale_on(victim, "Body", (1 + 0.45 * m, 1 + 0.2 * m, 1 - 0.7 * m))
    scale_on(victim, "Head", (1 + 0.35 * m, 1 + 0.15 * m, 1 - 0.6 * m))
    scale_on(victim, "Root", (vanish, vanish, vanish))
    loc_on(victim, "Root", (0, -DRAG, VR_B - 0.18 * m))
    sag = ease((f - 32) / 45)
    rot_on(victim, "Head", (X, -14 * tw - 20 * sag), (Z, 18 * tw + 25 * sag))
    # arms stay where KillPlayer left them and sag into the puddle as it melts
    arm_unit("R", [((0, 1, 0), -35)], (0, 0, -0.1 * m))
    arm_unit("L", [((0, 1, 0), 35)], (0, 0, -0.1 * m))

# ---------------- newborn (a second Slushcrawler rising from the puddle)
def newborn_hidden(f, rg=None):
    scale_on(rg or newborn, "Root", (0.001, 0.001, 0.001))
def mlerp(A, B, t):
    t = min(1.0, max(0.0, t))
    la, qa, sa = A.decompose(); lb, qb, sb = B.decompose()
    return Matrix.LocRotScale(la.lerp(lb, t), qa.slerp(qb, t), sa.lerp(sb, t))
def aim_rest(rg, name, head, tail):
    """Rest matrix of a bone moved/rotated so it runs head -> tail (roll follows the shortest turn)."""
    bn = rg.data.bones[name]
    h0, t0, Mr = bn.head_local, bn.tail_local, bn.matrix_local
    R = (t0 - h0).rotation_difference(tail - head).to_matrix().to_4x4()
    return Matrix.Translation(head) @ R @ Matrix.Translation(-h0) @ Mr
def two_bone(S, W, l1, l2, pole):
    d = W - S; dist = min(d.length, (l1 + l2) * 0.995); dn = d.normalized()
    a = (l1 * l1 + dist * dist - l2 * l2) / (2 * dist)
    h = math.sqrt(max(0.0, l1 * l1 - a * a))
    p = (pole - dn * pole.dot(dn)).normalized()
    return S + dn * a + p * h, S + dn * dist

def newborn_rip(f, rg):
    """f in Rise frames. The new zombie comes up with its left arm still on, grabs it at the shoulder,
    wrenches it, tears it out of the socket and swings it round into the usual held-by-the-broken-end pose."""
    P = rg.pose.bones; B_ = rg.data.bones
    bpy.context.view_layer.update()
    Bd = P["Body"].matrix @ B_["Body"].matrix_local.inverted()     # body pose (incl. the rise squash)
    rest = {n: B_[n].matrix_local.copy() for n in ("UpperArm_R", "ForeArm_R", "Hand_R", "SeveredArm")}
    Mrel = rest["Hand_R"].inverted() @ rest["SeveredArm"]
    sev_len = (B_["SeveredArm"].tail_local - B_["SeveredArm"].head_local)
    # the arm still attached: broken end in the socket, hanging out and down to the ground
    d_att = (sock_n * 0.8 + Vector((0, -0.45, -0.28))).normalized()
    h_att = SOCKET - sock_n * 0.025
    M_att = aim_rest(rg, "SeveredArm", h_att, h_att + d_att * sev_len.length)
    up = Vector((0, 0, 1))
    wob = math.radians(30 * math.sin((f - 56) * 1.0)) * bump(f, 62, 6)
    tug = 0.02 * sum(bump(f, c, 1.3) for c in (58, 62, 66))
    M_wob = (Matrix.Translation(h_att) @ Matrix.Rotation(wob, 4, d_att) @ Matrix.Translation(-h_att + sock_n * tug + up * 0.4 * tug)) @ M_att
    rip = ease((f - 68) / 4)
    out = (sock_n * 0.6 + Vector((0, -0.5, 0.6))).normalized()
    M_rip = Matrix.Translation(out * 0.16 * rip) @ (Matrix.Translation(h_att) @ Matrix.Rotation(math.radians(40 * rip), 4, d_att.cross(up).normalized()) @ Matrix.Translation(-h_att)) @ M_wob
    swing = ease((f - 73) / 16)
    M_S = mlerp(M_rip, rest["SeveredArm"], swing)
    M_S = Matrix.Translation(up * 0.12 * math.sin(math.pi * min(1.0, max(0.0, (f - 73) / 16)))) @ M_S
    if f < 56: M_S = M_att
    elif f < 68: M_S = M_wob
    # right hand: planted on the ground (0-44), reaches over and grips the arm at the shoulder (44-56), then holds it
    M_grip = M_S @ Mrel.inverted()
    M_plant = Matrix.Translation(Vector((-0.30, -0.33, 0.07)) - rest["Hand_R"].translation) @ rest["Hand_R"]
    reach = ease((f - 44) / 12)
    M_H = mlerp(M_plant, M_grip, reach) if reach < 1 else M_grip
    # stick arm solved to the wrist, elbow up and out to its right
    S0 = B_["UpperArm_R"].head_local
    l1 = (B_["UpperArm_R"].tail_local - S0).length; l2 = (B_["ForeArm_R"].tail_local - B_["ForeArm_R"].head_local).length
    W = M_H.translation
    E, W2 = two_bone(S0, W, l1, l2, Vector((-0.6, 0.1, 1.0)))
    for n, M in (("UpperArm_R", aim_rest(rg, "UpperArm_R", S0, E)), ("ForeArm_R", aim_rest(rg, "ForeArm_R", E, W2)),
                 ("Hand_R", M_H), ("SeveredArm", M_S)):
        P[n].matrix = Bd @ M
        bpy.context.view_layer.update()
    # the stump only shows once the arm is torn out
    st = 0.001 if f < 68 else 1.0
    P["Stump_L"].scale = Vector((st, st, st))
    P["Stump_L"].rotation_quaternion = Quaternion(Vector((0, 0, 1)), math.radians(25 * bump(f, 71, 2)))
    P["SeveredHand"].rotation_quaternion = Quaternion(Vector((1, 0, 0)), math.radians(-25 * bump(f, 72, 3) + 20 * bump(f, 86, 3)))

RIP_END = 92
def newborn_turn(f, rg=None):
    if rg is None: f = f - RIP
    rg = rg or newborn
    if f < 76:
        newborn_hidden(f, rg); return
    g = f - 76                                # frames since it started rising
    r = ease(g / 42)
    scale_on(rg, "Root", (1.5 - 0.5 * r, 1.5 - 0.5 * r, max(0.02, r)))
    snap = ease((g - 34) / 6)
    look = ease((g - 42) / 8) * (1 - ease((g - 74) / 10))     # looks down at its own arm
    roar = bump(g, 70, 3)
    jer = bump(g, 96, 1.4) - bump(g, 100, 1.4)
    rot_on(rg, "Head", (X, -45 * (1 - snap) + 10 * jer - 12 * look + 18 * roar), (Y, 14 * jer - 10 * look),
           (Z, 22 * look + 8 * math.sin(g * 0.9) * bump(g, 62, 6)))
    rot_on(rg, "Body", (X, -10 * (1 - snap) + 5 * roar), (Y, 7 * bump(g, 62, 6) * math.sin(g * 1.1)))
    if g < RIP_END:
        newborn_rip(g, rg)

RISE_OFF = 76
RISE_N = 181 - RISE_OFF

# ---------------- attacker (IK baked, like the other clips)
def kill_target(f):
    keys = [(0, REST_T), (8, REST_T), (14, Vector((-0.36, -0.32, 0.50))), (18, HOOK),
            (34, HOOK + Vector((-0.05, DRAG, -0.06))), (42, HOOK + Vector((-0.15, 0.05, 0.12))), (54, PIN_T), (KILL_N, PIN_T)]
    for (fa, a), (fb, b) in zip(keys, keys[1:]):
        if fa <= f <= fb:
            return lerpv(a, b, ease((f - fa) / max(1, fb - fa)))
    return PIN_T
def kill_body(f):
    rear = ease(f / 12) * (1 - ease((f - 15) / 4))
    climb = ease((f - 36) / 20)
    loc = Vector((0, 0.03 * rear, 0.06 * rear)) + PIN_ROOT * climb
    set_loc("Root", loc)
    set_rot("Root", (X, 15 * climb))
    heave = bump(f, 26, 4)
    set_loc("Body", (0, -0.04 * heave, 0.02 * heave))
    set_rot("Body", (X, 12 * rear), (Y, -8 * heave))
    bites = sum(bump(f, c, 2.2) for c in (59, 69, 79)) - 0.6 * sum(bump(f, c + 4, 2.0) for c in (59, 69, 79))
    set_rot("Head", (X, 22 * rear - 8 * climb + 26 * bites), (Y, 10 * math.sin(f * 0.6) * climb))
    set_rot("Stump_L", (Z, 25 * rear + 18 * bites))
    set_rot("Tail", (Z, 8 * math.sin(f * 0.5) * climb))
    set_rot("SeveredHand", (X, -30 * rear + 20 * bump(f, 18, 2)))
def turn_target(f):
    t = ease(f / 36)
    p = lerpv(PIN_T, REST_T, t)
    p.z += 0.15 * math.sin(math.pi * min(1, f / 36))
    return p
def turn_body(f):
    t = ease(f / 36)
    set_loc("Root", PIN_ROOT * (1 - t))
    set_rot("Root", (X, 15 * (1 - t)), (Z, 20 * math.sin(math.pi * t)))
    watch = ease((f - 40) / 15) * (1 - ease((f - 172) / 18))
    set_rot("Head", (Z, 28 * watch), (Y, 10 * watch * math.sin(f * 0.15)))
    s = math.sin(2 * math.pi * f / 72)
    set_loc("Body", (0, 0, 0.008 * s))

kill_act = author("KillPlayer", 0, KILL_N, kill_body, kill_target)
turn_act = author("PlayerTurns", 0, TURN_N, turn_body, turn_target)
victim_kill_act = author_fk(victim, "KillPlayer", KILL_N, victim_kill)
victim_turn_act = author_fk(victim, "PlayerTurns", TURN_N, victim_turn)
newborn_kill_act = author_fk(newborn, "KillPlayer", KILL_N, newborn_hidden)
newborn_turn_act = author_fk(newborn, "PlayerTurns", TURN_N, newborn_turn)
rise_act = author_fk(rig, "Rise", RISE_N, lambda f: newborn_turn(f + RISE_OFF, rig))

for a in list(bpy.data.actions):
    if a.name.endswith("_src") or a.name.endswith("_ik"):
        bpy.data.actions.remove(a)
PB["SeveredArm"].constraints.remove(ik)
bpy.data.objects.remove(ik_t); bpy.data.objects.remove(pole)
rig.animation_data.action = None
reset_pose()
bpy.ops.object.mode_set(mode="OBJECT")
MAIN_OBJS = [rig, mesh_obj]
INFECT_OBJS = [rig, mesh_obj, newborn, newborn_mesh] + victim_objs
def set_tracks(pairs):
    """pairs: list of (object, action, track name)."""
    for o in [rig, newborn, victim]:
        ad = o.animation_data or o.animation_data_create()
        ad.action = None
        for tr in list(ad.nla_tracks): ad.nla_tracks.remove(tr)
    for o, a, nm in pairs:
        tr = o.animation_data.nla_tracks.new(); tr.name = nm
        tr.strips.new(nm, 0, a); tr.mute = True
MAIN_TRACKS = [(rig, a, a.name) for a in actions + [rise_act]]
INFECT_TRACKS = [(rig, kill_act, "KillPlayer"), (victim, victim_kill_act, "KillPlayer"), (newborn, newborn_kill_act, "KillPlayer"),
                 (rig, turn_act, "PlayerTurns"), (victim, victim_turn_act, "PlayerTurns"), (newborn, newborn_turn_act, "PlayerTurns")]
set_tracks(MAIN_TRACKS)
print("CRAWL_SPEED", CRAWL_SPEED, "AVG_SPEED", AVG_SPEED)
with open(os.path.join(out, "stats.txt"), "w") as fh:
    fh.write(f"crawl_avg_speed {AVG_SPEED:.3f}\ncrawl_planted_speed {CRAWL_SPEED:.3f}\n")

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out, "Slushcrawler.blend"))

# ---------------------------------------------------------------- exports (PC VR full detail, Quest decimated)
def export(path, objs):
    for o in bpy.data.objects: o.select_set(o in objs)
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True,
                              export_animations=True, export_animation_mode="NLA_TRACKS",
                              export_vertex_color="MATERIAL", export_yup=True, export_apply=True,
                              export_skins=True, export_def_bones=False, export_optimize_animation_size=True)
def export_pair(tag):
    set_tracks(MAIN_TRACKS)
    export(os.path.join(out, f"Slushcrawler_{tag}.glb"), MAIN_OBJS)
    set_tracks(INFECT_TRACKS)
    export(os.path.join(out, f"Slushcrawler_Infection_{tag}.glb"), INFECT_OBJS)
# in game the player is scaled 1.8x (PlayerSize), so the turned player (and every Slushcrawler) is too
GAME_SCALE = 1.8
for o in (rig, newborn, victim):
    o.location = o.location * GAME_SCALE
    o.scale = (GAME_SCALE,) * 3
bpy.context.view_layer.update()
export_pair("PCVR")
newborn_mesh.data = mesh_obj.data.copy()
bpy.context.view_layer.objects.active = mesh_obj
dec = mesh_obj.modifiers.new("Decimate", "DECIMATE"); dec.ratio = 0.32
mesh_obj.modifiers.move(1, 0)
bpy.ops.object.modifier_apply(modifier="Decimate")
newborn_mesh.data = mesh_obj.data
print("QUEST TRIS", sum(len(p.vertices) - 2 for p in mesh_obj.data.polygons))
export_pair("Quest")
set_tracks(MAIN_TRACKS)
print("DONE")
