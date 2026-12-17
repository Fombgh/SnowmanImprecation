# Builds the Snowman player model: snowman body + head from Snowman.blend, mitten hands,
# stick arms, and an armature for VR (head/hands driven by tracking, mitten fingers + thumbs curl).
# Usage: python build_player.py <in.blend> <out_dir>
import bpy, bmesh, sys, os, math
from mathutils import Vector, Matrix

src, out = sys.argv[1], sys.argv[2]
os.makedirs(out, exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=src)

S = 0.21                    # metres per original unit (head radius 1 -> 0.21 m)
Z0 = 2.471                  # original bottom of the body sphere

def to_new(p):              # original coords -> new (rotate -90 about Z so nose faces -Y, scale, sit on z=0)
    return Vector((p[1] * S, -p[0] * S, (p[2] - Z0) * S))

def char(x, y, z):          # character frame (Unity-like: x right, y up, z forward) -> Blender
    return Vector((-x, -z, y))

# ---------------------------------------------------------------- clean up + materials
for o in list(bpy.data.objects):
    if o.type in {"CAMERA", "LIGHT"}:
        bpy.data.objects.remove(o)

def mat(name, rgb, rough=0.8):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if b is None:
        nt.nodes.clear()
        b = nt.nodes.new("ShaderNodeBsdfPrincipled")
        o = nt.nodes.new("ShaderNodeOutputMaterial")
        nt.links.new(b.outputs[0], o.inputs[0])
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Roughness"].default_value = rough
    m.diffuse_color = (*rgb, 1)
    return m

M_SNOW = mat("M_Snow", (0.90, 0.93, 0.97), 0.6)
M_COAL = mat("M_Coal", (0.025, 0.025, 0.03), 0.5)
M_CARROT = mat("M_Carrot", (0.90, 0.32, 0.04), 0.6)
M_HAT = mat("M_Hat", (0.035, 0.035, 0.04), 0.7)
M_MITTEN = mat("M_Mitten", (0.55, 0.03, 0.05), 0.95)
M_CUFF = mat("M_MittenCuff", (0.93, 0.93, 0.95), 1.0)
M_STICK = mat("M_Stick", (0.24, 0.13, 0.06), 0.9)

remap = {"Material.001": M_SNOW, "Material.012": M_SNOW, "Material.006": M_COAL, "Material.007": M_COAL,
         "Material.008": M_COAL, "Material.009": M_COAL, "Material.010": M_CARROT,
         "Material.011": M_HAT, "Material.014": M_HAT, "Material.015": M_HAT}

body = bpy.data.objects["Sphere.001"]; body.name = "Snowman_Body"; body.data.name = "Snowman_Body"
head = bpy.data.objects["Cylinder"]; head.name = "Snowman_Head"; head.data.name = "Snowman_Head"

for o in (body, head):
    for s in o.material_slots:
        if s.material and s.material.name in remap:
            s.material = remap[s.material.name]
    bpy.context.view_layer.objects.active = o
    for m in list(o.modifiers):   # solidify only adds a hidden inner shell (and black faces): drop it
        o.modifiers.remove(m)
    # bake transform + our re-orientation into the vertices
    mw = o.matrix_world.copy()
    for v in o.data.vertices:
        v.co = to_new(mw @ v.co)
    o.matrix_world = Matrix.Identity(4)
    # merge identical material slots
    names = [s.material.name for s in o.material_slots]
    uniq = list(dict.fromkeys(names))
    idx = {n: i for i, n in enumerate(uniq)}
    new_idx = [idx[names[p.material_index]] for p in o.data.polygons]
    o.data.materials.clear()
    for n in uniq:
        o.data.materials.append(bpy.data.materials[n])
    for p, i in zip(o.data.polygons, new_idx):
        p.material_index = i
    o.data.update()

for m in list(bpy.data.materials):
    if m.users == 0 and m.name.startswith("Material"):
        bpy.data.materials.remove(m)

# key points (new space)
HEAD_C = to_new((0, 0, 5.076))
BODY_C = to_new((-0.025, 0, 3.471))

# ---------------------------------------------------------------- v2 look: bigger bottom ball, lumpy snow,
# scarf, hat band, coal smile (Anthony: "make it just look better")
from mathutils import noise
BODY_R0 = 1.0 * S; BODY_R = 1.28 * S
_top = BODY_C.z + BODY_R0
BODY_C_NEW = Vector((BODY_C.x, BODY_C.y, _top - BODY_R + 0.02))   # same top, so it still meets the head
M_SNOW_I = {o.name: [i for i, m in enumerate(o.data.materials) if m == M_SNOW] for o in (body, head)}

for v in body.data.vertices:
    v.co = BODY_C_NEW + (v.co - BODY_C) * (BODY_R / BODY_R0)
BODY_C = BODY_C_NEW

def lumpy(o, center, r, amp):
    snow = set(M_SNOW_I[o.name])
    vs = set()
    for p in o.data.polygons:
        if p.material_index in snow: vs.update(p.vertices)
    for i in vs:
        v = o.data.vertices[i]
        d = (v.co - center)
        if d.length < r * 0.8: continue       # inner shell / hat parts
        n = d.normalized()
        k = noise.noise(n * 2.2 + Vector((3.1, 1.7, 0.4))) * 0.7 + noise.noise(n * 5.0) * 0.3
        v.co += n * (k * amp * r)
lumpy(body, BODY_C, BODY_R, 0.035)
lumpy(head, HEAD_C if 'HEAD_C' in dir() else to_new((0, 0, 5.076)), 1.0 * S, 0.025)
for o in (body, head):
    o.data.update()
    for p in o.data.polygons: p.use_smooth = True
EYE_C = to_new((0.45, 0, 5.56))       # between the coal eyes, halfway into the head: the headset sits here
NOSE_TIP = to_new((1.555, 0, 5.02))

# ---------------------------------------------------------------- mittens (built in grip space)
# Grip space = OpenXR/Unity controller grip pose for the RIGHT hand: +x right, +y up, +z forward along
# the fist tube. Palm faces -x (inward). Left hand = mirror in x.
X = Vector((1, 0, 0))
L = Vector((0, 1, -0.6)).normalized()       # knuckles -> wrist (up and back)
W = Vector((0, 0.6, 1)).normalized()        # pinky -> index (forward-ish)
P = Vector((0.036, 0.0, 0.0))               # palm centre
HINGE_F = P - L * 0.040 + X * 0.004         # knuckle hinge
HINGE_T = P + W * 0.034 + L * 0.018 - X * 0.004
D_T = (W * 1.0 + L * 0.35 - X * 0.35).normalized()   # open thumb direction
WRIST = P + L * 0.062

FINGER_CURL = Matrix.Rotation(math.radians(115), 4, W)    # sign checked below
THUMB_CURL = Matrix.Rotation(math.radians(70), 4, L)
# make sure the curls fold toward the palm side (-x)
if (FINGER_CURL.to_3x3() @ (-L)).x > 0: FINGER_CURL = Matrix.Rotation(math.radians(-115), 4, W)
if (THUMB_CURL.to_3x3() @ D_T).x > (D_T).x: THUMB_CURL = Matrix.Rotation(math.radians(-70), 4, L)

def frame(a, b, c):   # 3 column vectors -> 3x3
    m = Matrix((a, b, c)).transposed()
    return m

def ellipsoid(bm, center, axes, radii, segs=(14, 9)):
    ret = bmesh.ops.create_uvsphere(bm, u_segments=segs[0], v_segments=segs[1], radius=1.0)
    R = frame(*[a.normalized() for a in axes])
    for v in ret["verts"]:
        local = Vector((v.co.x * radii[0], v.co.y * radii[1], v.co.z * radii[2]))
        v.co = R @ local + center
    return ret["verts"]

def tube(bm, a, b, r0, r1, segs=8):
    d = (b - a); n = d.normalized()
    ret = bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=r0, radius2=r1, depth=d.length)
    rot = n.to_track_quat("Z", "Y").to_matrix()
    mid = (a + b) / 2
    for v in ret["verts"]:
        v.co = rot @ v.co + mid
    return ret["verts"]

def build_mitten(side):        # side +1 right, -1 left
    mir = Vector((side, 1, 1))
    def g(p): return Vector((p.x * mir.x, p.y, p.z))
    bm = bmesh.new()
    groups = {}
    # palm + fingers: one soft mitten shape; verts past the knuckle bend with the Fingers bone
    vm = ellipsoid(bm, P - L * 0.022, (X, L, W), (0.031, 0.084, 0.056), (18, 14))
    # cuff
    vc = tube(bm, P + L * 0.046, WRIST + L * 0.012, 0.043, 0.047, 18)
    # thumb
    side2 = W.cross(D_T).normalized()
    vt = ellipsoid(bm, HINGE_T + D_T * 0.020, (D_T, side2, D_T.cross(side2)), (0.035, 0.019, 0.021), (12, 8))
    for v in bm.verts:
        v.co = g(v.co)
    if side < 0:   # mirroring flips winding
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    for f in bm.faces:
        f.smooth = True
    mats = {}
    cuffset = set(vc)
    for f in bm.faces:
        f.material_index = 1 if all(v in cuffset for v in f.verts) else 0
    me = bpy.data.meshes.new(f"Mitten_{'R' if side > 0 else 'L'}")
    bm.to_mesh(me)
    order = {v: i for i, v in enumerate(bm.verts)}
    w_f = {}
    for v in vm:
        t = (g(v.co) - g(HINGE_F)).dot(-L)          # distance past the knuckle line (mirror keeps y,z)
        w_f[order[v]] = min(1.0, max(0.0, (t + 0.012) / 0.03))
    ids = {"palm": {i: 1 - w for i, w in w_f.items() if w < 1} | {order[v]: 1.0 for v in vc},
           "fingers": {i: w for i, w in w_f.items() if w > 0}, "thumb": {order[v]: 1.0 for v in vt}}
    bm.free()
    me.materials.append(M_MITTEN); me.materials.append(M_CUFF)
    return me, ids, g

# rest hand placement (character frame): hands in front at chest height, controllers pointing forward
HAND_POS = {+1: (0.36, 0.28, 0.22), -1: (-0.36, 0.28, 0.22)}
SHOULDER = {+1: (0.20, 0.30, 0.0), -1: (-0.20, 0.30, 0.0)}

def grip_to_world(side, p):            # grip-space point (already mirrored) -> Blender world
    hp = HAND_POS[side]
    return char(hp[0] + p.x, hp[1] + p.y, hp[2] + p.z)

def grip_dir(v):
    return char(v.x, v.y, v.z)

# ---------------------------------------------------------------- armature
arm_data = bpy.data.armatures.new("SnowmanRig")
rig = bpy.data.objects.new("SnowmanPlayer", arm_data)
bpy.context.scene.collection.objects.link(rig)
bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode="EDIT")
eb = arm_data.edit_bones

def bone(name, head_, tail_, parent=None, roll_to=None, deform=True):
    b = eb.new(name)
    b.head = head_; b.tail = tail_
    if roll_to is not None: b.align_roll(roll_to)
    if parent: b.parent = eb[parent]
    b.use_deform = deform
    return b

UP = Vector((0, 0, 1)); FWD = Vector((0, -1, 0))
bone("Root", Vector((0, 0, 0)), Vector((0, 0, 0.1)), roll_to=FWD)
bone("Body", BODY_C, BODY_C + UP * 0.15, "Root", FWD)
bone("Head", HEAD_C, HEAD_C + UP * 0.15, "Root", FWD)
bone("EyeCenter", EYE_C, EYE_C + FWD * 0.05, "Head", UP, deform=False)
bone("NoseTip", NOSE_TIP, NOSE_TIP + FWD * 0.03, "Head", UP, deform=False)

mittens = {}
for side, sfx in ((+1, "R"), (-1, "L")):
    me, ids, g = build_mitten(side)
    mittens[side] = (me, ids)
    hp = grip_to_world(side, Vector((0, 0, 0)))
    # Hand bone: origin at the controller grip point, pointing forward, roll up
    bone(f"Hand_{sfx}", hp, hp + grip_dir(Vector((0, 0, 0.08))), "Root", grip_dir(Vector((0, 1, 0))))
    mx = lambda v: g(v)
    # fingers
    fh = grip_to_world(side, mx(HINGE_F)); ft = grip_to_world(side, mx(HINGE_F - L * 0.085))
    roll = grip_dir(mx(X) * 1.0)
    bone(f"Fingers_{sfx}", fh, ft, f"Hand_{sfx}", roll)
    Rf = FINGER_CURL.to_3x3()
    if side < 0:
        Smir = Matrix.Diagonal((-1, 1, 1)); Rf = Smir @ Rf @ Smir
    ct = grip_to_world(side, mx(HINGE_F) + Rf @ (mx(HINGE_F - L * 0.085) - mx(HINGE_F)))
    bone(f"Fingers_{sfx}_Closed", fh, ct, f"Hand_{sfx}", grip_dir(Rf @ mx(X)), deform=False)
    # thumb
    th = grip_to_world(side, mx(HINGE_T)); tt = grip_to_world(side, mx(HINGE_T + D_T * 0.06))
    troll = grip_dir(mx(W.cross(D_T)))
    bone(f"Thumb_{sfx}", th, tt, f"Hand_{sfx}", troll)
    Rt = THUMB_CURL.to_3x3()
    if side < 0:
        Smir = Matrix.Diagonal((-1, 1, 1)); Rt = Smir @ Rt @ Smir
    ctt = grip_to_world(side, mx(HINGE_T) + Rt @ (mx(D_T) * 0.06))
    bone(f"Thumb_{sfx}_Closed", th, ctt, f"Hand_{sfx}", grip_dir(Rt @ mx(W.cross(D_T))), deform=False)
    # wrist helper (where the stick arm attaches)
    wr = grip_to_world(side, mx(WRIST))
    bone(f"Wrist_{sfx}", wr, wr + grip_dir(mx(L) * 0.03), f"Hand_{sfx}", grip_dir(mx(X)), deform=False)
    # stick arm: from shoulder to wrist, child of Body; the script aims + stretches it
    sh = char(*SHOULDER[side])
    bone(f"Arm_{sfx}", sh, wr, "Body", UP)

bpy.ops.object.mode_set(mode="OBJECT")

# fix the mitten meshes to world space
for side, sfx in ((+1, "R"), (-1, "L")):
    me, ids = mittens[side]
    for v in me.vertices:
        v.co = grip_to_world(side, v.co)
    o = bpy.data.objects.new(f"Mitten_{sfx}", me)
    bpy.context.scene.collection.objects.link(o)
    for gname, key in ((f"Hand_{sfx}", "palm"), (f"Fingers_{sfx}", "fingers"), (f"Thumb_{sfx}", "thumb")):
        vg = o.vertex_groups.new(name=gname)
        for i, w in ids[key].items():
            vg.add([i], w, "REPLACE")

# stick arms
for side, sfx in ((+1, "R"), (-1, "L")):
    a = char(*SHOULDER[side]); b = rig.data.bones[f"Arm_{sfx}"].tail_local.copy()
    bm = bmesh.new()
    tube(bm, a, b, 0.014, 0.010, 7)
    d = b - a
    # two little twigs
    for t, ang, ln in ((0.55, 40, 0.06), (0.75, -35, 0.045)):
        p0 = a + d * t
        perp = d.cross(Vector((0, 0, 1))).normalized()
        dirv = (Matrix.Rotation(math.radians(ang), 3, perp) @ d.normalized())
        tube(bm, p0, p0 + dirv * ln, 0.007, 0.003, 5)
    for f in bm.faces: f.smooth = False
    me = bpy.data.meshes.new(f"Arm_{sfx}"); bm.to_mesh(me); bm.free()
    me.materials.append(M_STICK)
    o = bpy.data.objects.new(f"Arm_{sfx}", me)
    bpy.context.scene.collection.objects.link(o)
    vg = o.vertex_groups.new(name=f"Arm_{sfx}"); vg.add(list(range(len(me.vertices))), 1.0, "REPLACE")

# ---------------------------------------------------------------- extras (v2)
M_SCARF = mat("M_Scarf", (0.62, 0.05, 0.06), 0.95)
M_SCARF2 = mat("M_ScarfStripe", (0.93, 0.93, 0.95), 1.0)

def add_obj(name, bm, mats, group):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for m in mats: me.materials.append(m)
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    vg = o.vertex_groups.new(name=group); vg.add(list(range(len(me.vertices))), 1.0, "REPLACE")
    for p in me.polygons: p.use_smooth = True
    return o

# scarf: a thick ring in the neck crease + a tail hanging down the front-left
# neck crease: where the head sphere meets the body sphere
_rh = 1.0 * S; _rb = BODY_R; _d = HEAD_C.z - BODY_C.z
_zc = (_d * _d + _rb * _rb - _rh * _rh) / (2 * _d)          # from body centre
NECK_R = math.sqrt(max(1e-6, _rb * _rb - _zc * _zc))
NECK = Vector((HEAD_C.x, HEAD_C.y, BODY_C.z + _zc))
print("NECK radius", NECK_R)
bm = bmesh.new()
SEG, RING = 32, 10
R, tw, th = NECK_R + 0.012, 0.034, 0.03
grid = []
for i in range(SEG):
    a = 2 * math.pi * i / SEG
    wob = 1 + 0.08 * math.sin(a * 3 + 0.7)
    row = []
    for j in range(RING):
        b = 2 * math.pi * j / RING
        rad = R + math.cos(b) * tw * wob
        row.append(bm.verts.new(NECK + Vector((math.cos(a) * rad, math.sin(a) * rad, math.sin(b) * th * wob))))
    grid.append(row)
for i in range(SEG):
    for j in range(RING):
        bm.faces.new((grid[i][j], grid[(i + 1) % SEG][j], grid[(i + 1) % SEG][(j + 1) % RING], grid[i][(j + 1) % RING]))
# stripes: faces by angle band
tail_top = NECK + Vector((0.055, -(NECK_R + 0.02), -0.01))
# tail: a strip that lies on the belly, wrapped onto the body sphere (never inside it)
TW, TL, TT = 0.065, 0.17, 0.014
top_dir = (tail_top - BODY_C).normalized()
side_dir = Vector((1, 0, 0))
down_dir = side_dir.cross(top_dir).normalized()            # along the surface, downward
if down_dir.z > 0: down_dir = -down_dir
base_r = BODY_R + BODY_R * 0.035 + 0.008
NU, NV = 3, 8
grid = {}
for j in range(NV + 1):
    ang = (TL * j / NV) / base_r                            # walk down the sphere
    d = (top_dir * math.cos(ang) + down_dir * math.sin(ang)).normalized()
    sd = side_dir - d * side_dir.dot(d); sd.normalize()
    for i in range(NU + 1):
        for k, rr in enumerate((base_r, base_r + TT)):
            u = (i / NU - 0.5) * TW
            grid[i, j, k] = bm.verts.new(BODY_C + d * rr + sd * u)
def quad(a, b, c, d_): bm.faces.new((a, b, c, d_))
for j in range(NV):
    for i in range(NU):
        quad(grid[i, j, 1], grid[i, j + 1, 1], grid[i + 1, j + 1, 1], grid[i + 1, j, 1])   # front
        quad(grid[i, j, 0], grid[i + 1, j, 0], grid[i + 1, j + 1, 0], grid[i, j + 1, 0])   # back
    quad(grid[0, j, 0], grid[0, j + 1, 0], grid[0, j + 1, 1], grid[0, j, 1])
    quad(grid[NU, j, 1], grid[NU, j + 1, 1], grid[NU, j + 1, 0], grid[NU, j, 0])
for i in range(NU):
    quad(grid[i, NV, 0], grid[i + 1, NV, 0], grid[i + 1, NV, 1], grid[i, NV, 1])
for f in bm.faces:
    c = f.calc_center_median()
    band = int(((c - NECK).z + 1.0) / 0.045) % 2 if c.z < NECK.z - 0.03 else int((math.atan2((c - NECK).y, (c - NECK).x) + math.pi) / (2 * math.pi) * 12) % 2
    f.material_index = band
# keep every scarf vertex outside the (lumpy) head and body snow, so nothing clips through
def push_out(verts, center, r, margin):
    for v in verts:
        d = v.co - center
        if d.length < r + margin:
            v.co = center + d.normalized() * (r + margin)
for _ in range(2):
    push_out(bm.verts, BODY_C, BODY_R, BODY_R * 0.035 + 0.008)
    push_out(bm.verts, HEAD_C, 1.0 * S, 1.0 * S * 0.025 + 0.008)
add_obj("Scarf", bm, [M_SCARF, M_SCARF2], "Body")

# hat band
hat_r = 0.479 * S; hb_z0 = to_new((0, 0, 6.10)).z; hb_z1 = to_new((0, 0, 6.33)).z
bm = bmesh.new()
ret = bmesh.ops.create_cone(bm, cap_ends=False, segments=32, radius1=hat_r * 1.04, radius2=hat_r * 1.04, depth=hb_z1 - hb_z0)
for v in ret["verts"]: v.co += Vector((HEAD_C.x, HEAD_C.y, (hb_z0 + hb_z1) / 2))
add_obj("HatBand", bm, [M_SCARF], "Head")


def join(target, names):
    bpy.ops.object.select_all(action="DESELECT")
    for n in names: bpy.data.objects[n].select_set(True)
    target.select_set(True)
    bpy.context.view_layer.objects.active = target
    bpy.ops.object.join()

# body/head skinning
for o, bname in ((body, "Body"), (head, "Head")):
    vg = o.vertex_groups.new(name=bname)
    vg.add(list(range(len(o.data.vertices))), 1.0, "REPLACE")
join(body, ["Scarf"]); join(head, ["HatBand"])

for o in bpy.data.objects:
    if o.type == "MESH":
        o.parent = rig
        m = o.modifiers.new("Armature", "ARMATURE"); m.object = rig

# ---------------------------------------------------------------- textures (v3: "give it some texture")
TEX = os.environ.get("SNOWMAN_TEX", os.path.join(os.path.dirname(src), "tex"))
def img(name, noncolor=False):
    im = bpy.data.images.load(os.path.join(TEX, name), check_existing=True)
    if noncolor: im.colorspace_settings.name = "Non-Color"
    return im

def textured(m, color_tex, normal_tex=None, strength=0.6, tint=(1, 1, 1)):
    nt = m.node_tree
    b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = img(color_tex)
    nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    if normal_tex:
        tn = nt.nodes.new("ShaderNodeTexImage"); tn.image = img(normal_tex, True)
        nm = nt.nodes.new("ShaderNodeNormalMap"); nm.inputs["Strength"].default_value = strength
        nt.links.new(tn.outputs["Color"], nm.inputs["Color"]); nt.links.new(nm.outputs["Normal"], b.inputs["Normal"])

# metres covered by one repeat of each material's texture
TILE = {"M_Snow": 0.30, "M_Mitten": 0.09, "M_MittenCuff": 0.09, "M_Scarf": 0.10, "M_ScarfStripe": 0.10,
        "M_Stick": 0.12, "M_Hat": 0.25, "M_Coal": 0.05, "M_Carrot": 0.12}
textured(M_SNOW, "T_Snow.png", "T_Snow_Normal.png", 0.5)
textured(M_MITTEN, "T_Knit_Red.png", "T_Knit_Normal.png", 0.8)
textured(M_CUFF, "T_Knit_White.png", "T_Knit_Normal.png", 0.8)
textured(M_SCARF, "T_Knit_Red.png", "T_Knit_Normal.png", 0.8)
textured(M_SCARF2, "T_Knit_White.png", "T_Knit_Normal.png", 0.8)
textured(M_STICK, "T_Bark.png")
textured(M_HAT, "T_Felt.png")
textured(M_COAL, "T_Coal.png")
textured(M_CARROT, "T_Carrot.png")

for o in [o for o in bpy.data.objects if o.type == "MESH"]:
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.01, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    me = o.data; uv = me.uv_layers.active.data
    # world metres per UV unit, measured over the whole mesh
    wa = sum(p.area for p in me.polygons)
    ua = 0.0
    for p in me.polygons:
        pts = [uv[i].uv for i in p.loop_indices]
        for k in range(1, len(pts) - 1):
            ua += abs((pts[k] - pts[0]).cross(pts[k + 1] - pts[0])) / 2
    m_per_uv = math.sqrt(wa / max(ua, 1e-9))
    for p in me.polygons:
        mname = me.materials[p.material_index].name
        k = m_per_uv / TILE.get(mname, 0.2)
        for i in p.loop_indices:
            uv[i].uv = uv[i].uv * k

# ---------------------------------------------------------------- normals: every face points outward
# (the mitten ellipsoids were built in a left-handed frame, so they came out inside-out)
for o in [o for o in bpy.data.objects if o.type == "MESH"]:
    bm = bmesh.new(); bm.from_mesh(o.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(o.data); bm.free(); o.data.update()

# mesh objects must not share names with bones: Unity puts both in one hierarchy
for o in [o for o in bpy.data.objects if o.type == "MESH"]:
    if not o.name.startswith("Mesh_"):
        o.name = "Mesh_" + o.name

tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.objects if o.type == "MESH")
print("TRIS", tris)
for o in bpy.data.objects:
    if o.type == "MESH": print("MESH", o.name, len(o.data.vertices))

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out, "SnowmanPlayer.blend"))

# ---------------------------------------------------------------- FBX for Unity
bpy.ops.export_scene.fbx(
    filepath=os.path.join(out, "SnowmanPlayer.fbx"),
    use_selection=False, object_types={"ARMATURE", "MESH"},
    apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
    bake_space_transform=True, use_mesh_modifiers=True, mesh_smooth_type="FACE",
    add_leaf_bones=False, primary_bone_axis="Y", secondary_bone_axis="X",
    use_armature_deform_only=False, bake_anim=False, path_mode="STRIP", embed_textures=False)
print("DONE")
