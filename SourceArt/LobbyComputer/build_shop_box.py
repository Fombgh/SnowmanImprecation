# Snowman Imprection - shop box + pickaxe generator
# Run:  python build_shop_box.py   (needs the `bpy` and `pillow` pip packages)
# Makes ShopBox.fbx/.blend and Pickaxe.fbx in the lobby-computer folder.
#
# Sizes are in-game metres. The 1.8x snowman is about 1.9 m tall with his hat, the box is 2.2 m.
# Blender: Z up, the door faces -Y (towards the player). Box origin: floor, centre.
#
# Industrial look: steel plates with rivets, hazard stripes, side vents, a warning beacon.
# The door is a two-panel shutter that slides UP inside the front wall: the lower panel rises,
# picks up the upper one, and both stop inside a housing above the opening, below the roof.
import math, os, sys
import bpy
from mathutils import Matrix, Vector

OUT = sys.argv[sys.argv.index("--out") + 1] if "--out" in sys.argv else "/mnt/project-files/lobby-computer"
TEX = os.path.join(OUT, "Textures")

W, D, H = 1.6, 1.5, 2.2     # outside size of the box
BASE = 0.22                 # hazard-striped plinth
OZ0, OZ1 = 0.27, 1.42       # door opening, bottom and top (1.15 m: the pickaxe is 1.04 m)
OW = 1.1                    # opening width
SKIN = 0.03                 # front plate in front of the door slot
SLOT0, SLOT1 = SKIN, 0.14   # the door slot inside the front wall (from the front face)
FW = 0.17                   # front wall thickness (skin + slot + inner plate)
PANEL_H = 0.61              # each door panel; they overlap 0.07 when closed
PANEL_W = OW + 0.16         # panels run in side channels behind the plate
LIFT_A = OZ1 - OZ0 + 0.03   # lower panel travel (1.18)
LIFT_B = LIFT_A - PANEL_H + 0.07  # upper panel travel (0.64)
HOUSING_TOP = OZ0 + PANEL_H + LIFT_A  # top of the lower panel when open
assert HOUSING_TOP < H - 0.08, HOUSING_TOP

bpy.ops.wm.read_factory_settings(use_empty=True)
scn = bpy.context.scene

def material(name, tex=None, color=(1, 1, 1), emit=0.0, metal=0.0, rough=0.75):
    m = bpy.data.materials.new(name)
    nt = m.node_tree; p = nt.nodes["Principled BSDF"]
    p.inputs["Roughness"].default_value = rough; p.inputs["Metallic"].default_value = metal
    if tex:
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(tex); t.interpolation = "Closest"
        nt.links.new(t.outputs["Color"], p.inputs["Base Color"])
    else:
        p.inputs["Base Color"].default_value = (*color, 1)
    if emit:
        p.inputs["Emission Color"].default_value = (*color, 1); p.inputs["Emission Strength"].default_value = emit
    return m

# sign texture: "SHOP" in chunky pixel letters
from PIL import Image, ImageDraw, ImageFont
img = Image.new("RGB", (128, 48), (30, 32, 36)); d = ImageDraw.Draw(img)
d.rectangle([0, 0, 127, 2], fill=(235, 185, 30)); d.rectangle([0, 45, 127, 47], fill=(235, 185, 30))
f = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", 30)
bb = d.textbbox((0, 0), "SHOP", font=f)
d.text(((128 - bb[2] + bb[0]) / 2 - bb[0], (48 - bb[3] + bb[1]) / 2 - bb[1]), "SHOP", font=f, fill=(235, 185, 30))
img.resize((512, 192), Image.NEAREST).save(os.path.join(TEX, "T_ShopSign.png"))
# steel plate: pixel style, seams and rivets round the edge (one plate per texture repeat)
st = Image.new("RGB", (64, 64), (92, 100, 108)); sd = ImageDraw.Draw(st)
import random; random.seed(3)
for i in range(400):
    x, y = random.randrange(64), random.randrange(64); v = random.randint(-10, 10)
    st.putpixel((x, y), tuple(max(0, min(255, c + v)) for c in (92, 100, 108)))
sd.rectangle([0, 0, 63, 0], fill=(130, 138, 146)); sd.rectangle([0, 0, 0, 63], fill=(122, 130, 138))
sd.rectangle([0, 63, 63, 63], fill=(52, 57, 63)); sd.rectangle([63, 0, 63, 63], fill=(60, 65, 72))
for k in range(4, 64, 12):
    for (x, y) in [(k, 3), (k, 60), (3, k), (60, k)]:
        sd.rectangle([x - 1, y - 1, x + 1, y + 1], fill=(140, 148, 156)); st.putpixel((x + 1, y + 1), (45, 50, 55))
st.resize((256, 256), Image.NEAREST).save(os.path.join(TEX, "T_ShopMetal.png"))
hz = Image.new("RGB", (32, 32), (235, 185, 30)); hd = ImageDraw.Draw(hz)
for k in range(-32, 64, 16): hd.polygon([(k, 32), (k + 8, 32), (k + 40, 0), (k + 32, 0)], fill=(25, 25, 25))
hz.resize((128, 128), Image.NEAREST).save(os.path.join(TEX, "T_Hazard.png"))
M_STEEL = material("M_ShopSteel", os.path.join(TEX, "T_ShopMetal.png"), metal=0.5, rough=0.55)
M_HAZARD = material("M_Hazard", os.path.join(TEX, "T_Hazard.png"), rough=0.7)
M_DOOR = material("M_ShopDoor", color=(0.16, 0.18, 0.2), metal=0.6, rough=0.45)
M_IRON = material("M_Iron", color=(0.22, 0.23, 0.26), metal=0.6, rough=0.5)
M_DARK = material("M_ShopInside", color=(0.05, 0.045, 0.05))
M_GOLD = material("M_Gold", color=(0.85, 0.62, 0.18), metal=0.8, rough=0.35)
M_LAMP = material("M_ShopLamp", color=(1.0, 0.45, 0.05), emit=4.0)
M_GLOW = material("M_ShopGlow", color=(0.3, 1.0, 0.4), emit=3.0)
M_SIGN = material("M_ShopSign", os.path.join(TEX, "T_ShopSign.png"))
M_HANDLE = material("M_PickaxeHandle", os.path.join(TEX, "T_Wood.png"))
M_WOOD = M_STEEL  # default material of face()/box() helpers
M_HEAD = material("M_PickaxeHead", color=(0.55, 0.58, 0.62), metal=0.7, rough=0.4)
M_GRIP = material("M_PickaxeGrip", color=(0.45, 0.06, 0.06), rough=0.9)
WOOD_TILE = 1.6


class Mesh:
    def __init__(self): self.v, self.f, self.uv, self.m, self.mats = [], [], [], [], []
    def mat(self, m):
        if m not in self.mats: self.mats.append(m)
        return self.mats.index(m)
    def quad(self, pts, uvs, m):
        i = len(self.v); self.v += [Vector(p) for p in pts]
        self.f.append(tuple(range(i, i + len(pts)))); self.uv.append(uvs); self.m.append(self.mat(m))
    def build(self, name, parent=None, loc=(0, 0, 0)):
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(v - Vector(loc)) for v in self.v], [], self.f)
        for m in self.mats: me.materials.append(m)
        uvl = me.uv_layers.new(name="UVMap")
        for pi, poly in enumerate(me.polygons):
            poly.material_index = self.m[pi]
            for k in range(poly.loop_total): uvl.data[poly.loop_start + k].uv = self.uv[pi][k]
        me.validate(); me.update()
        ob = bpy.data.objects.new(name, me); scn.collection.objects.link(ob)
        ob.parent = parent; ob.location = loc
        return ob

def face(mesh, pts, m, uv=None):
    pts = [Vector(p) for p in pts]
    if uv is None:
        n = (pts[1] - pts[0]).cross(pts[2] - pts[0]); ax = max(range(3), key=lambda i: abs(n[i]))
        a, b = [(1, 2), (0, 2), (0, 1)][ax]
        tile = WOOD_TILE if m is M_HANDLE else (0.4 if m is M_HAZARD else 0.55)
        uv = [(p[a] / tile, p[b] / tile) for p in pts]
    mesh.quad(pts, uv, m)

def box(mesh, mn, mx, m, skip=(), uvs=None):
    x0, y0, z0 = mn; x1, y1, z1 = mx
    F = {"bottom": [(x0, y0, z0), (x0, y1, z0), (x1, y1, z0), (x1, y0, z0)],
         "top": [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)],
         "-y": [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)],
         "+y": [(x1, y1, z0), (x0, y1, z0), (x0, y1, z1), (x1, y1, z1)],
         "-x": [(x0, y1, z0), (x0, y0, z0), (x0, y0, z1), (x0, y1, z1)],
         "+x": [(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)]}
    for k, pts in F.items():
        if k in skip: continue
        face(mesh, pts, m, (uvs or {}).get(k))

def cyl(mesh, c, r, h, m, n=8, axis="z"):
    """Low-poly prism along an axis, centred on c."""
    cx, cy, cz = c
    def P(a, t):
        u, v = r * math.cos(a), r * math.sin(a)
        return {"z": (cx + u, cy + v, cz + t), "y": (cx + u, cy + t, cz + v), "x": (cx + t, cy + u, cz + v)}[axis]
    for i in range(n):
        a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
        face(mesh, [P(a0, -h / 2), P(a1, -h / 2), P(a1, h / 2), P(a0, h / 2)], m, [(i / n, 0), ((i + 1) / n, 0), ((i + 1) / n, h), (i / n, h)])
    face(mesh, [P(2 * math.pi * i / n, h / 2) for i in range(n)][::1], m, [(0.5 + 0.5 * math.cos(2 * math.pi * i / n), 0.5 + 0.5 * math.sin(2 * math.pi * i / n)) for i in range(n)])
    face(mesh, [P(2 * math.pi * i / n, -h / 2) for i in range(n)][::-1], m, [(0.5, 0.5)] * n)

# ================================================================ shop box
root = bpy.data.objects.new("ShopBox", None); scn.collection.objects.link(root)
hw, y0, y1 = W / 2, -D / 2, D / 2
ox0, ox1 = -OW / 2, OW / 2
b = Mesh()
# main shell: sides, back, roof; the front is built from plates round the opening
box(b, (-hw, y0, BASE), (hw, y1, H), M_STEEL, skip=("-y", "bottom"))
for (xa, za), (xb, zb) in [((-hw, BASE), (hw, OZ0)), ((-hw, OZ1), (hw, H)), ((-hw, OZ0), (ox0, OZ1)), ((ox1, OZ0), (hw, OZ1))]:
    face(b, [(xa, y0, za), (xb, y0, za), (xb, y0, zb), (xa, y0, zb)], M_STEEL)
# hazard-striped plinth
box(b, (-hw - 0.03, y0 - 0.03, 0), (hw + 0.03, y1 + 0.03, BASE), M_HAZARD, skip=("bottom",))
# the opening's tunnel through the front wall (dark), and the compartment
cy0, cy1 = y0 + FW, y1 - 0.08
for p in [[(ox0, y0, OZ0), (ox0, cy1, OZ0), (ox0, cy1, OZ1), (ox0, y0, OZ1)],
          [(ox1, cy1, OZ0), (ox1, y0, OZ0), (ox1, y0, OZ1), (ox1, cy1, OZ1)],
          [(ox0, cy1, OZ0), (ox1, cy1, OZ0), (ox1, cy1, OZ1), (ox0, cy1, OZ1)],
          [(ox0, y0, OZ1), (ox1, y0, OZ1), (ox1, cy1, OZ1), (ox0, cy1, OZ1)]]:
    face(b, p, M_DARK)
face(b, [(ox0, y0, OZ0), (ox1, y0, OZ0), (ox1, cy1, OZ0), (ox0, cy1, OZ0)], M_IRON)       # floor
for k in range(6):                                                                            # floor grate bars
    yy = cy0 + 0.1 + k * (cy1 - cy0 - 0.2) / 5
    box(b, (ox0 + 0.04, yy - 0.015, OZ0), (ox1 - 0.04, yy + 0.015, OZ0 + 0.02), M_STEEL, skip=("bottom",))
# green strip light along the compartment ceiling (shows where the item is)
box(b, (ox0 + 0.15, (cy0 + cy1) / 2 - 0.04, OZ1 - 0.03), (ox1 - 0.15, (cy0 + cy1) / 2 + 0.04, OZ1), M_GLOW, skip=("top",))
# heavy frame round the opening with hazard stripes on the sill and lintel
F = 0.09
box(b, (ox0 - F, y0 - 0.05, OZ0 - F), (ox1 + F, y0, OZ0), M_HAZARD, skip=("+y",))
box(b, (ox0 - F, y0 - 0.05, OZ1), (ox1 + F, y0, OZ1 + F), M_HAZARD, skip=("+y",))
box(b, (ox0 - F, y0 - 0.05, OZ0), (ox0, y0, OZ1), M_IRON, skip=("+y",))
box(b, (ox1, y0 - 0.05, OZ0), (ox1 + F, y0, OZ1), M_IRON, skip=("+y",))
# corner posts (angle iron) and a roof rim
for sx in (-1, 1):
    for sy in (-1, 1):
        x = sx * (hw - 0.03); y = sy * (D / 2 - 0.03)
        box(b, (x - 0.06, y - 0.06, BASE), (x + 0.06, y + 0.06, H + 0.02), M_IRON, skip=("bottom",))
box(b, (-hw - 0.04, y0 - 0.04, H - 0.06), (hw + 0.04, y1 + 0.04, H + 0.03), M_IRON)
# housing panel on the front above the opening (the door hides behind it) with bolts
box(b, (ox0 - 0.12, y0 - 0.025, OZ1 + F + 0.04), (ox1 + 0.12, y0, HOUSING_TOP + 0.05), M_STEEL, skip=("+y",))
for xx in (ox0 - 0.06, ox1 + 0.06):
    for zz in (OZ1 + F + 0.1, HOUSING_TOP - 0.01):
        box(b, (xx - 0.025, y0 - 0.045, zz - 0.025), (xx + 0.025, y0 - 0.025, zz + 0.025), M_IRON, skip=("+y",))
# vents on both sides (dark slots with steel louvres)
for sx in (-1, 1):
    x = sx * hw
    for k in range(5):
        zz = 0.95 + k * 0.17
        face(b, [(x + sx * 0.002, -0.35, zz), (x + sx * 0.002, 0.35, zz), (x + sx * 0.002, 0.35, zz + 0.1), (x + sx * 0.002, -0.35, zz + 0.1)][::sx], M_DARK)
        box(b, (x - 0.0 if sx > 0 else x - 0.05, -0.37, zz + 0.07), (x + 0.05 if sx > 0 else x, 0.37, zz + 0.12), M_IRON)
# pipe up the right side
cyl(b, (hw + 0.07, y1 - 0.25, (BASE + H) / 2), 0.05, H - BASE - 0.1, M_IRON, n=8)
for zz in (0.6, 1.9): box(b, (hw, y1 - 0.31, zz - 0.03), (hw + 0.13, y1 - 0.19, zz + 0.03), M_IRON)
# a little panel with a green "ready" light next to the opening
box(b, (ox1 + 0.12, y0 - 0.04, 0.85), (hw - 0.08, y0, 1.15), M_IRON, skip=("+y",))
# sign on top
SW, SH = 1.3, 0.42
for xx in (-0.45, 0.45): box(b, (xx - 0.04, -0.04, H + 0.03), (xx + 0.04, 0.04, H + 0.18), M_IRON)
box(b, (-SW / 2, -0.04, H + 0.18), (SW / 2, 0.04, H + 0.18 + SH), M_IRON,
    uvs={"-y": [(0, 0), (1, 0), (1, 1), (0, 1)], "+y": [(1, 0), (0, 0), (0, 1), (1, 1)]})
b.m[-4] = b.mat(M_SIGN); b.m[-3] = b.mat(M_SIGN)
box_ob = b.build("ShopBox_Body", root)

# warning beacon (flashes while delivering) and the green ready light: separate objects
lamp = Mesh()
cyl(lamp, (SW / 2 + 0.12, 0.3, H + 0.15), 0.11, 0.24, M_LAMP, n=8)
lamp.build("ShopBox_Lamp", root)
cyl(lamp := Mesh(), (SW / 2 + 0.12, 0.3, H + 0.05), 0.14, 0.06, M_IRON, n=8); lamp.build("ShopBox_LampBase", root)
rl = Mesh(); cyl(rl, ((ox1 + hw + 0.04) / 2, y0 - 0.05, 1.0), 0.05, 0.03, M_GLOW, n=8, axis="y"); rl.build("ShopBox_ReadyLight", root)

# door: two panels in the slot. Origins at each panel's bottom centre. Panel A (lower) is in front.
def panel(name, ya, yb, z0):
    m = Mesh()
    box(m, (-PANEL_W / 2, ya, 0), (PANEL_W / 2, yb, PANEL_H), M_DOOR)
    if name == "ShopBox_Door":   # hazard stripe along the bottom edge
        box(m, (-OW / 2, ya - 0.014, 0.0), (OW / 2, ya, 0.07), M_HAZARD, skip=("+y",))
    for zz in (0.17, 0.33, 0.49):   # pressed ribs
        box(m, (-PANEL_W / 2 + 0.08, ya - 0.012, zz - 0.035), (PANEL_W / 2 - 0.08, ya, zz + 0.035), M_DOOR, skip=("+y",))
    ob = m.build(name, root)
    ob.location = (0, 0, z0)
    return ob
pa = panel("ShopBox_Door", y0 + SLOT0 + 0.005, y0 + SLOT0 + 0.05, OZ0)                  # lower, front
pb = panel("ShopBox_Door2", y0 + SLOT0 + 0.06, y0 + SLOT0 + 0.105, OZ0 + PANEL_H - 0.07)  # upper, behind
# where the item appears (standing on the compartment floor, centred)
spawn = bpy.data.objects.new("ShopBox_ItemSpawn", None); scn.collection.objects.link(spawn)
spawn.parent = root; spawn.location = (0, (cy0 + cy1) / 2, OZ0 + 0.27); spawn.empty_display_size = 0.2
print("HOUSING: panels open to %.2f, roof at %.2f, lifts %.2f / %.2f" % (HOUSING_TOP, H, LIFT_A, LIFT_B))

for im in bpy.data.images: im.pack()

def export(path, objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH", "EMPTY"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
                             bake_space_transform=True, mesh_smooth_type="FACE", path_mode="STRIP", embed_textures=False)

shop_objs = [o for o in scn.objects]
export(os.path.join(OUT, "ShopBox.fbx"), shop_objs)

# ================================================================ pickaxe
# Origin = where the mitten holds it (lower part of the handle). Handle along +Z, head at the top,
# the pick points along +Y / -Y. In the box it stands upright, prongs left-right. Sized for the 1.8x snowman: handle 1.0 m, head 0.75 m wide.
pk = Mesh()
HL, HR = 1.0, 0.035
G0 = -0.25                       # handle bottom (below the hand)
cyl(pk, (0, 0, G0 + HL / 2), HR, HL, M_HANDLE, n=6)
cyl(pk, (0, 0, -0.05), HR + 0.012, 0.3, M_GRIP, n=6)       # leather grip where you hold it
cyl(pk, (0, 0, G0 + 0.02), HR + 0.02, 0.05, M_HEAD, n=6)    # end cap
TOP = G0 + HL
box(pk, (-0.06, -0.09, TOP - 0.12), (0.06, 0.09, TOP + 0.04), M_HEAD)  # collar
# head: two tapering prongs, slightly curved down, built from 3 segments each
def prong(sign):
    segs = [(0.09, 0.0, 0.065, 0.06), (0.25, -0.03, 0.05, 0.045), (0.38, -0.08, 0.032, 0.03), (0.47, -0.15, 0.006, 0.006)]
    zc = TOP - 0.04
    for (ya, za, wa, ha), (yb, zb, wb, hb) in zip(segs, segs[1:]):
        A = [(-wa, sign * ya, zc + za - ha), (wa, sign * ya, zc + za - ha), (wa, sign * ya, zc + za + ha), (-wa, sign * ya, zc + za + ha)]
        B = [(-wb, sign * yb, zc + zb - hb), (wb, sign * yb, zc + zb - hb), (wb, sign * yb, zc + zb + hb), (-wb, sign * yb, zc + zb + hb)]
        for i in range(4):
            j = (i + 1) % 4
            q = [A[i], A[j], B[j], B[i]]
            face(pk, q if sign > 0 else q[::-1], M_HEAD, [(0, 0), (1, 0), (1, 1), (0, 1)])
    end = [(-segs[-1][2], sign * segs[-1][0], zc + segs[-1][1])] * 0
prong(1); prong(-1)
bpy.ops.object.select_all(action="DESELECT")
pk_ob = pk.build("Pickaxe", None)
# the parts were wound by hand and some faces pointed inwards (Anthony saw it inside out):
# weld each part into one piece and let Blender turn every face outwards
import bmesh
bm = bmesh.new(); bm.from_mesh(pk_ob.data)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
bm.to_mesh(pk_ob.data); bm.free(); pk_ob.data.update()
grip = bpy.data.objects.new("Pickaxe_Grip", None); scn.collection.objects.link(grip)
grip.parent = pk_ob; grip.location = (0, 0, 0); grip.empty_display_size = 0.1
export(os.path.join(OUT, "Pickaxe.fbx"), [pk_ob, grip])

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "ShopBox.blend"))
tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in scn.objects if o.type == "MESH" and o.name != "Pickaxe")
ptris = sum(len(p.vertices) - 2 for p in pk_ob.data.polygons)
print("SHOPBOX %.2f x %.2f x %.2f m, opening %.2f x %.2f, tris %d; PICKAXE tris %d" % (W, D, H, OW, OZ1 - OZ0, tris, ptris))
# check: every pickaxe face should point away from the middle of its own part
import collections
me = pk_ob.data; adj = collections.defaultdict(set)
for e in me.edges: a, b = e.vertices; adj[a].add(b); adj[b].add(a)
comp = {}; 
for v in range(len(me.vertices)):
    if v in comp: continue
    st = [v]; comp[v] = v
    while st:
        x = st.pop()
        for y in adj[x]:
            if y not in comp: comp[y] = v; st.append(y)
cent = collections.defaultdict(lambda: [Vector(), 0])
for v in me.vertices: c = cent[comp[v.index]]; c[0] += v.co; c[1] += 1
bad = 0
for poly in me.polygons:
    c = cent[comp[poly.vertices[0]]]; mid = c[0] / c[1]
    if poly.normal.dot(poly.center - mid) < 0: bad += 1
print("PICKAXE parts %d, faces %d, inward %d" % (len(cent), len(me.polygons), bad))
print("DONE")
