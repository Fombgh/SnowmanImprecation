# Snowman Imprection - shop box + pickaxe generator
# Run:  python build_shop_box.py   (needs the `bpy` and `pillow` pip packages)
# Makes ShopBox.fbx/.blend and Pickaxe.fbx in the lobby-computer folder.
#
# Sizes are in-game metres. The 1.8x snowman is about 1.73 m tall, so the box is a little taller (2.1 m).
# Blender: Z up, the door faces -Y (towards the player). Box origin: floor, centre.
import math, os, sys
import bpy
from mathutils import Matrix, Vector

OUT = sys.argv[sys.argv.index("--out") + 1] if "--out" in sys.argv else "/mnt/project-files/lobby-computer"
TEX = os.path.join(OUT, "Textures")

W, D, H = 1.6, 1.5, 2.1     # outside size of the box
T = 0.1                     # wall thickness
FRAME = 0.12                # wood frame round the door opening
DOOR_W = W - 2 * T - 2 * FRAME + 0.02
DOOR_H = H - 2 * T - 2 * FRAME - 0.15
DOOR_Z0 = T + FRAME + 0.12  # bottom of the opening (sill)
DOOR_T = 0.07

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
img = Image.new("RGB", (128, 48), (196, 160, 80)); d = ImageDraw.Draw(img)
d.rectangle([0, 0, 127, 1], fill=(225, 195, 110)); d.rectangle([0, 46, 127, 47], fill=(140, 105, 45))
f = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", 30)
bb = d.textbbox((0, 0), "SHOP", font=f)
d.text(((128 - bb[2] + bb[0]) / 2 - bb[0], (48 - bb[3] + bb[1]) / 2 - bb[1]), "SHOP", font=f, fill=(60, 35, 15))
img.resize((512, 192), Image.NEAREST).save(os.path.join(TEX, "T_ShopSign.png"))
M_WOOD = material("M_Wood", os.path.join(TEX, "T_Wood.png"))
M_IRON = material("M_Iron", color=(0.22, 0.23, 0.26), metal=0.6, rough=0.5)
M_DARK = material("M_ShopInside", color=(0.05, 0.045, 0.05))
M_GOLD = material("M_Gold", color=(0.85, 0.62, 0.18), metal=0.8, rough=0.35)
M_LAMP = material("M_ShopLamp", color=(1.0, 0.72, 0.25), emit=4.0)
M_SIGN = material("M_ShopSign", os.path.join(TEX, "T_ShopSign.png"))
M_HANDLE = material("M_PickaxeHandle", os.path.join(TEX, "T_Wood.png"))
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
        uv = [(p[a] / WOOD_TILE, p[b] / WOOD_TILE) for p in pts]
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
ox0, ox1 = -DOOR_W / 2, DOOR_W / 2          # door opening
oz0, oz1 = DOOR_Z0, DOOR_Z0 + DOOR_H
b = Mesh()
# outer shell: sides, back, top, bottom (front built with a hole)
box(b, (-hw, y0, 0), (hw, y1, H), M_WOOD, skip=("-y",))
for mn, mx in [((-hw, oz0), (hw, oz0 - 0.0)), ]: pass
for (xa, za), (xb, zb) in [((-hw, 0), (hw, oz0)), ((-hw, oz1), (hw, H)), ((-hw, oz0), (ox0, oz1)), ((ox1, oz0), (hw, oz1))]:
    face(b, [(xa, y0, za), (xb, y0, za), (xb, y0, zb), (xa, y0, zb)], M_WOOD)
# inside: dark walls, back, floor and ceiling of the compartment
iy0, iy1 = y0, y1 - T
for p in [[(ox0, iy0, oz0), (ox0, iy1, oz0), (ox0, iy1, oz1), (ox0, iy0, oz1)],
          [(ox1, iy1, oz0), (ox1, iy0, oz0), (ox1, iy0, oz1), (ox1, iy1, oz1)],
          [(ox0, iy1, oz0), (ox1, iy1, oz0), (ox1, iy1, oz1), (ox0, iy1, oz1)],
          [(ox0, iy0, oz1), (ox1, iy0, oz1), (ox1, iy1, oz1), (ox0, iy1, oz1)]]:
    face(b, p, M_DARK)
face(b, [(ox0, iy0, oz0), (ox1, iy0, oz0), (ox1, iy1, oz0), (ox0, iy1, oz0)][::-1][::-1], M_WOOD)  # wooden floor of the compartment
# shelf in the middle of the compartment for the item
SHELF_Z = oz0  # no shelf: the item stands on the compartment floor
# iron corner bands and a base plinth
for sx in (-1, 1):
    for sy in (-1, 1):
        x = sx * (hw - 0.04); y = sy * (D / 2 - 0.04)
        box(b, (x - 0.06, y - 0.06, -0.0), (x + 0.06, y + 0.06, H + 0.02), M_IRON, skip=("bottom",))
box(b, (-hw - 0.05, y0 - 0.05, 0), (hw + 0.05, y1 + 0.05, 0.1), M_IRON, skip=("bottom",))
box(b, (-hw - 0.05, y0 - 0.05, H - 0.06), (hw + 0.05, y1 + 0.05, H + 0.04), M_IRON, skip=("bottom",))
# raised wooden frame round the opening
for mn, mx in [((ox0 - FRAME, y0 - 0.05, oz0 - FRAME), (ox1 + FRAME, y0, oz0)), ((ox0 - FRAME, y0 - 0.05, oz1), (ox1 + FRAME, y0, oz1 + FRAME)),
               ((ox0 - FRAME, y0 - 0.05, oz0), (ox0, y0, oz1)), ((ox1, y0 - 0.05, oz0), (ox1 + FRAME, y0, oz1))]:
    box(b, mn, mx, M_WOOD, skip=("+y",))
# sign on top
SW, SH = 1.3, 0.45
box(b, (-0.05, -0.05, H + 0.04), (0.05, 0.05, H + 0.2), M_IRON)
box(b, (-SW / 2, -0.04, H + 0.2), (SW / 2, 0.04, H + 0.2 + SH), M_GOLD,
    uvs={"-y": [(0, 0), (1, 0), (1, 1), (0, 1)], "+y": [(1, 0), (0, 0), (0, 1), (1, 1)]})
# the sign faces use the sign texture: rebuild those two faces with M_SIGN
b.m[-4] = b.mat(M_SIGN); b.m[-3] = b.mat(M_SIGN)
box_ob = b.build("ShopBox_Body", root)

# lamp on top (glows while delivering): own object so the script can switch it on
lamp = Mesh()
cyl(lamp, (SW / 2 + 0.05, 0, H + 0.18), 0.12, 0.2, M_LAMP, n=8)
box(lamp, (SW / 2 - 0.05, -0.08, H + 0.04), (SW / 2 + 0.15, 0.08, H + 0.08), M_IRON, skip=("bottom",))
lamp.build("ShopBox_Lamp", root)

# door: origin on the hinge (left edge seen from the front), swings out towards the player
door = Mesh()
dx0, dx1 = 0.0, DOOR_W - 0.02
dz0, dz1 = 0.0, DOOR_H - 0.02
box(door, (dx0, -DOOR_T, dz0), (dx1, 0, dz1), M_WOOD)
# two iron straps, a round window-like emblem and a gold handle
for zz in (0.25, DOOR_H - 0.3):
    box(door, (dx0, -DOOR_T - 0.015, zz - 0.06), (dx1 - 0.12, -DOOR_T, zz + 0.06), M_IRON, skip=("+y",))
cyl(door, (dx1 / 2, -DOOR_T - 0.01, DOOR_H / 2 + 0.1), 0.26, 0.02, M_GOLD, n=12, axis="y")
cyl(door, (dx1 / 2, -DOOR_T - 0.025, DOOR_H / 2 + 0.1), 0.18, 0.02, M_DARK, n=12, axis="y")
box(door, (dx1 - 0.16, -DOOR_T - 0.12, DOOR_H / 2 - 0.2), (dx1 - 0.1, -DOOR_T - 0.06, DOOR_H / 2 + 0.05), M_GOLD)
box(door, (dx1 - 0.16, -DOOR_T - 0.08, DOOR_H / 2 - 0.2), (dx1 - 0.1, -DOOR_T, DOOR_H / 2 - 0.14), M_GOLD)
box(door, (dx1 - 0.16, -DOOR_T - 0.08, DOOR_H / 2 - 0.01), (dx1 - 0.1, -DOOR_T, DOOR_H / 2 + 0.05), M_GOLD)
# hinges
for zz in (0.2, DOOR_H - 0.25):
    cyl(door, (0.0, -DOOR_T - 0.02, zz), 0.045, 0.22, M_IRON, n=6)
hinge = (ox0 + 0.01, y0 - 0.005, oz0 + 0.01)
door_ob = door.build("ShopBox_Door", root, loc=(0, 0, 0))
# move the mesh so the object origin sits on the hinge
door_ob.data.transform(Matrix.Translation((0, 0, 0)))
door_ob.location = hinge

# where the item appears (on the shelf, centred)
spawn = bpy.data.objects.new("ShopBox_ItemSpawn", None); scn.collection.objects.link(spawn)
spawn.parent = root; spawn.location = (0, (iy0 + iy1) / 2 + 0.1, SHELF_Z + 0.27)  # pickaxe origin (grip) is 0.25 above its end; spawn.empty_display_size = 0.2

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
grip = bpy.data.objects.new("Pickaxe_Grip", None); scn.collection.objects.link(grip)
grip.parent = pk_ob; grip.location = (0, 0, 0); grip.empty_display_size = 0.1
export(os.path.join(OUT, "Pickaxe.fbx"), [pk_ob, grip])

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "ShopBox.blend"))
tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in scn.objects if o.type == "MESH" and o.name != "Pickaxe")
ptris = sum(len(p.vertices) - 2 for p in pk_ob.data.polygons)
print("SHOPBOX %.2f x %.2f x %.2f m, door %.2f x %.2f, shelf %.2f, tris %d; PICKAXE tris %d" % (W, D, H, DOOR_W, DOOR_H, SHELF_Z, tris, ptris))
print("DONE")
