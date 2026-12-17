# Snowman Imprection - lobby computer model generator
# Run:  python build_lobby_computer.py   (needs the `bpy` and `pillow` pip packages)
# Makes T_LobbyComputerAtlas.png, LobbyComputer.blend and LobbyComputer.fbx.
#
# Sizes are in-game metres (the world the 1.8x snowman lives in). Blender: Z up, the player
# stands on -Y and looks towards +Y. The origin sits on the desk top, centred, at the front
# edge of the keyboard. The map's desk top is 1.25 m above the lobby floor.
import math, os, sys
import bpy, bmesh
from mathutils import Matrix, Vector
from PIL import Image, ImageDraw, ImageFont

OUT = sys.argv[sys.argv.index("--out") + 1] if "--out" in sys.argv else "/mnt/project-files/lobby-computer"
TEX = os.path.join(OUT, "Textures")
os.makedirs(TEX, exist_ok=True)

# ---------------------------------------------------------------- key layout
PITCH = 0.23          # key centre to key centre (the mitten tip is ~0.16 m wide at 1.8x)
CAP = 0.195           # keycap footprint
CAP_TOP = 0.165       # keycap top face
CAP_H = 0.075         # keycap height above the plate
SIDE_GAP = 0.10       # space between the letters, the arrow keys and the option keys
SLOPE = 12.0          # keyboard tilt towards the player, degrees
FRONT_H = 0.15        # keyboard front edge height above the desk
RIM = 0.10            # wood rim round the key plate
MARGIN = 0.07         # plate border round the keys

CREAM = (236, 223, 196); CREAM_TXT = (70, 45, 30)
SLATE = ((90, 105, 125), (225, 240, 255))
ACTION = {  # label: (key colour, text colour)
    "UP": SLATE, "DOWN": SLATE, "BACK": ((214, 120, 50), (255, 245, 230)),
    "OPTION 1": ((60, 120, 200), (235, 245, 255)), "OPTION 2": ((60, 120, 200), (235, 245, 255)),
    "OPTION 3": ((60, 120, 200), (235, 245, 255)), "ENTER": ((70, 160, 80), (240, 255, 240)),
}
LETTER_ROWS = ["1234567890", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM"]
N_ROWS = len(LETTER_ROWS)
COLS = 10 + 1 + 2     # letters, arrow column, two-wide option column
KEYS_W = COLS * PITCH + 2 * SIDE_GAP

# keys: (label, width in keys, row index from the back, x centre, object name)
KEYS = []
lx0 = -KEYS_W / 2 + PITCH / 2                     # centre of the letter block's first column
for r, row in enumerate(LETTER_ROWS):
    x0 = lx0 + (10 - len(row)) * PITCH / 2
    for i, ch in enumerate(row): KEYS.append((ch, 1, r, x0 + i * PITCH, "Key_" + ch))
ax = lx0 + 10 * PITCH + SIDE_GAP                  # arrow column: up above down, in the middle two rows
KEYS.append(("BACK", 1, 0, ax, "Key_Backspace"))   # top right, next to 0, like a real keyboard
KEYS.append(("UP", 1, 1, ax, "Key_Up")); KEYS.append(("DOWN", 1, 2, ax, "Key_Down"))
ox = ax + PITCH / 2 + SIDE_GAP + PITCH            # option column (two wide)
for r, (lab, nm) in enumerate([("OPTION 1", "Key_Option1"), ("OPTION 2", "Key_Option2"), ("OPTION 3", "Key_Option3"), ("ENTER", "Key_Enter")]):
    KEYS.append((lab, 2, r, ox, nm))

# ---------------------------------------------------------------- texture atlas
A = 1024; C = 128  # atlas size, cell size (8 x 8 cells)
cells = {}         # label -> (u0, v0, u1, v1) in 0..1, v up
SOLID = {}         # name -> uv rect for plain colours
img = Image.new("RGB", (A, A), (20, 20, 24))
dr = ImageDraw.Draw(img)

def font(px, bold=True):
    return ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans%s.ttf" % ("-Bold" if bold else ""), px)

def shade(c, k): return tuple(max(0, min(255, int(v * k))) for v in c)

def pixel_label(w, h, text, col, txt, size=None):
    """Draws a keycap face at 1/4 resolution then blows it up with nearest filtering (chunky pixels)."""
    sw, sh = w // 4, h // 4
    s = Image.new("RGB", (sw, sh), col)
    d = ImageDraw.Draw(s)
    d.rectangle([0, 0, sw - 1, 1], fill=shade(col, 1.18)); d.rectangle([0, 0, 1, sh - 1], fill=shade(col, 1.12))
    d.rectangle([0, sh - 2, sw - 1, sh - 1], fill=shade(col, 0.72)); d.rectangle([sw - 2, 0, sw - 1, sh - 1], fill=shade(col, 0.8))
    if text in ("UP", "DOWN"):
        cx, cy, hw, hh = sw / 2, sh / 2, sw * 0.28, sh * 0.24
        pts = [(cx, cy - hh), (cx + hw, cy + hh), (cx - hw, cy + hh)] if text == "UP" else [(cx, cy + hh), (cx + hw, cy - hh), (cx - hw, cy - hh)]
        d.polygon(pts, fill=txt)
        return s.resize((w, h), Image.NEAREST)
    if text == "BACK":  # backspace: arrow-shaped tag with an x in it
        x0, x1, y0, y1 = sw * 0.18, sw * 0.84, sh * 0.3, sh * 0.7
        tip = x0 + (y1 - y0) / 2
        d.polygon([(x0, sh / 2), (tip, y0), (x1, y0), (x1, y1), (tip, y1)], fill=txt)
        big = s.resize((w, h), Image.NEAREST); bd = ImageDraw.Draw(big)
        cx, cy, k = (tip + x1) / 2 * 4, sh / 2 * 4, (y1 - y0) * 4 * 0.2
        bd.line([(cx - k, cy - k), (cx + k, cy + k)], fill=col, width=8); bd.line([(cx - k, cy + k), (cx + k, cy - k)], fill=col, width=8)
        return big
    size = size or (20 if len(text) == 1 else (13 if len(text) <= 5 else 10))
    f = font(size)
    bb = d.textbbox((0, 0), text, font=f)
    tw, th = bb[2] - bb[0], bb[3] - bb[1]
    d.text(((sw - tw) / 2 - bb[0], (sh - th) / 2 - bb[1]), text, font=f, fill=txt)
    return s.resize((w, h), Image.NEAREST)

slot = 0
def take(n):
    global slot
    if slot % 8 + n > 8: slot += 8 - slot % 8
    cx, cy = slot % 8, slot // 8
    slot += n
    return cx * C, cy * C

def uvrect(px, py, w, h):
    return (px / A, 1 - (py + h) / A, (px + w) / A, 1 - py / A)

for lab, wk, _, _, _ in KEYS:
    col, txt = ACTION.get(lab, (CREAM, CREAM_TXT))
    px, py = take(wk)
    img.paste(pixel_label(C * wk, C, lab, col, txt), (px, py))
    cells[lab] = uvrect(px, py, C * wk, C)
    # side strip: a band of the darker bottom edge
    SOLID["side_" + lab] = uvrect(px + 12, py + C - 6, C * wk - 24, 4)

# bottom row of the atlas: plain colours and small pictures
row_y = A - C
def solid(name, i, colr):
    x = i * C
    dr.rectangle([x, row_y, x + C - 1, row_y + C - 1], fill=colr)
    SOLID[name] = uvrect(x + 16, row_y + 16, C - 32, C - 32)
solid("plate", 0, (34, 30, 30)); solid("bezel", 1, (22, 22, 26)); solid("metal", 2, (120, 124, 130))
solid("led", 3, (90, 255, 140)); solid("led_mic", 4, (255, 80, 80))
# speaker grille (pixel dots) in cell 5
x = 5 * C
dr.rectangle([x, row_y, x + C - 1, row_y + C - 1], fill=(30, 26, 24))
for gx in range(4, C, 12):
    for gy in range(4, C, 12): dr.rectangle([x + gx, row_y + gy, x + gx + 5, row_y + gy + 5], fill=(8, 8, 8))
SOLID["grille"] = uvrect(x, row_y, C, C)
# name plate "SNOWMAN" in cells 6-7
plate = pixel_label(2 * C, C, "SNOWMAN", (196, 160, 80), (60, 35, 15), size=9)
img.paste(plate, (6 * C, row_y)); SOLID["nameplate"] = uvrect(6 * C, row_y, 2 * C, C)
ATLAS = os.path.join(TEX, "T_LobbyComputerAtlas.png")
img.save(ATLAS)

# ---------------------------------------------------------------- blender helpers
bpy.ops.wm.read_factory_settings(use_empty=True)
scn = bpy.context.scene

def material(name, tex=None, color=(1, 1, 1), emit=0.0):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; p = nt.nodes["Principled BSDF"]
    p.inputs["Roughness"].default_value = 0.75
    if tex:
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(tex); t.interpolation = "Closest"
        nt.links.new(t.outputs["Color"], p.inputs["Base Color"])
        if emit:
            nt.links.new(t.outputs["Color"], p.inputs["Emission Color"]); p.inputs["Emission Strength"].default_value = emit
    else:
        p.inputs["Base Color"].default_value = (*color, 1)
    return m

M_WOOD = material("M_Wood", os.path.join(TEX, "T_Wood.png"))
M_ATLAS = material("M_LobbyComputerAtlas", ATLAS)
M_SCREEN = material("M_LobbyComputerScreen", os.path.join(TEX, "T_FrameIcon.png"), emit=1.5)
MATS = [M_WOOD, M_ATLAS, M_SCREEN]
WOOD, ATL, SCR = 0, 1, 2
WOOD_TILE = 1.6  # metres per wood texture repeat

class Mesh:
    def __init__(self): self.v, self.f, self.uv, self.m = [], [], [], []
    def quad(self, pts, uvs, mat):
        i = len(self.v); self.v += [Vector(p) for p in pts]
        self.f.append(tuple(range(i, i + len(pts)))); self.uv.append(uvs); self.m.append(mat)
    def build(self, name, parent=None, matrix=Matrix()):
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(v) for v in self.v], [], self.f)
        for mt in MATS: me.materials.append(mt)
        uvl = me.uv_layers.new(name="UVMap")
        li = 0
        for pi, poly in enumerate(me.polygons):
            poly.material_index = self.m[pi]
            for k in range(poly.loop_total): uvl.data[poly.loop_start + k].uv = self.uv[pi][k]
        me.validate(); me.update()
        # keep only the materials this mesh uses so Unity gets no empty submeshes
        used = sorted(set(self.m))
        for p in me.polygons: p.material_index = used.index(p.material_index)
        for i in reversed(range(len(MATS))):
            if i not in used: me.materials.pop(index=i)
        ob = bpy.data.objects.new(name, me); scn.collection.objects.link(ob)
        ob.parent = parent; ob.matrix_basis = matrix
        return ob

def rect_uv(r, n=4):
    u0, v0, u1, v1 = r
    return [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]

def planar_uv(pts, normal):
    """World-size UVs for wood (box projection)."""
    n = Vector(normal); ax = max(range(3), key=lambda i: abs(n[i]))
    a, b = [(1, 2), (0, 2), (0, 1)][ax]
    return [(p[a] / WOOD_TILE, p[b] / WOOD_TILE) for p in pts]

def face(mesh, pts, mat, uvr=None):
    pts = [Vector(p) for p in pts]
    n = (pts[1] - pts[0]).cross(pts[2] - pts[0])
    uvs = rect_uv(uvr) if uvr else planar_uv(pts, n)
    mesh.quad(pts, uvs, mat)

def box(mesh, mn, mx, mat=WOOD, uvr=None, top_uv=None, front_uv=None, skip=(), M=Matrix()):
    x0, y0, z0 = mn; x1, y1, z1 = mx
    F = {"bottom": [(x0, y0, z0), (x0, y1, z0), (x1, y1, z0), (x1, y0, z0)],
         "top": [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)],
         "-y": [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)],
         "+y": [(x1, y1, z0), (x0, y1, z0), (x0, y1, z1), (x1, y1, z1)],
         "-x": [(x0, y1, z0), (x0, y0, z0), (x0, y0, z1), (x0, y1, z1)],
         "+x": [(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)]}
    for k, pts in F.items():
        if k in skip: continue
        r = uvr
        if k == "top" and top_uv: r = top_uv
        if k == "-y" and front_uv: r = front_uv
        pts = [M @ Vector(p) for p in pts]
        face(mesh, pts, mat if r is None or mat != WOOD else ATL, r)

# ---------------------------------------------------------------- root
root = bpy.data.objects.new("LobbyComputer", None); scn.collection.objects.link(root)
root.empty_display_type = "ARROWS"

# ---------------------------------------------------------------- keyboard
W = KEYS_W + 2 * MARGIN + 2 * RIM
D = N_ROWS * PITCH + 2 * MARGIN + 2 * RIM
a = math.radians(SLOPE)
KB = Matrix.Translation((0, 0, FRONT_H)) @ Matrix.Rotation(a, 4, "X")  # tilted frame: x right, y up the slope, z out of the plate
back_y, back_z = D * math.cos(a), FRONT_H + D * math.sin(a)

case = Mesh()
hw = W / 2
# sides (trapezoids), front, back, bottom of the wedge
face(case, [(-hw, 0, 0), (-hw, 0, FRONT_H), (-hw, back_y, back_z), (-hw, back_y, 0)][::-1], WOOD)
face(case, [(hw, 0, 0), (hw, back_y, 0), (hw, back_y, back_z), (hw, 0, FRONT_H)][::-1], WOOD)
face(case, [(-hw, 0, 0), (hw, 0, 0), (hw, 0, FRONT_H), (-hw, 0, FRONT_H)], WOOD)
face(case, [(hw, back_y, 0), (-hw, back_y, 0), (-hw, back_y, back_z), (hw, back_y, back_z)], WOOD)
# rim on the tilted top (4 bars, 0.05 above the plate)
RH = 0.06
for mn, mx in [((-hw, 0, 0), (hw, RIM, RH)), ((-hw, D - RIM, 0), (hw, D, RH)),
               ((-hw, RIM, 0), (-hw + RIM, D - RIM, RH)), ((hw - RIM, RIM, 0), (hw, D - RIM, RH))]:
    box(case, mn, mx, WOOD, skip=("bottom",), M=KB)
# key plate (dark, sunk 0.03 below the rim top)
PZ = 0.03
box(case, (-hw + RIM, RIM, 0), (hw - RIM, D - RIM, PZ), ATL, uvr=SOLID["plate"], skip=("bottom", "-x", "+x", "-y", "+y"), M=KB)
# status lights on the back rim: power (green) and mic (red)
for i, (nm, x) in enumerate([("led", hw - 0.32), ("led_mic", hw - 0.2)]):
    box(case, (x - 0.04, D - RIM / 2 - 0.03, RH), (x + 0.04, D - RIM / 2 + 0.03, RH + 0.015), ATL, uvr=SOLID[nm], skip=("bottom",), M=KB)
kb_case = case.build("Keyboard_Case", root)

kb = bpy.data.objects.new("Keyboard", None); scn.collection.objects.link(kb)
kb.parent = root; kb.matrix_basis = KB; kb.empty_display_size = 0.2
# Keys: each its own object, origin at the bottom centre of the cap, local Z = press direction (out of the plate).
# A key moves 0.04 down along -Z when pressed.
row_y = lambda r: D - RIM - MARGIN - PITCH / 2 - r * PITCH
for lab, wk, r, xc, name in KEYS:
    bw = CAP + (wk - 1) * PITCH; tw = CAP_TOP + (wk - 1) * PITCH
    b2, t2, d2, td = bw / 2, tw / 2, CAP / 2, CAP_TOP / 2
    m = Mesh(); side = SOLID["side_" + lab]
    bot = [(-b2, -d2, 0), (b2, -d2, 0), (b2, d2, 0), (-b2, d2, 0)]
    top = [(-t2, -td, CAP_H), (t2, -td, CAP_H), (t2, td, CAP_H), (-t2, td, CAP_H)]
    m.quad([Vector(p) for p in top], rect_uv(cells[lab]), ATL)
    for i in range(4):
        j = (i + 1) % 4
        m.quad([Vector(bot[i]), Vector(bot[j]), Vector(top[j]), Vector(top[i])], rect_uv(side), ATL)
    m.build(name, kb, Matrix.Translation((xc, row_y(r), PZ)))

# ---------------------------------------------------------------- monitor
SW, SH = 3.2, 1.8         # screen (16:9, the UI is laid out on a 1600 x 900 grid)
BZ = 0.2                  # wood frame round the screen
MW, MH = SW + 2 * BZ + 0.06, SH + 2 * BZ + 0.22   # extra at the bottom for the name plate
STAND_H = 0.3
MY0 = back_y + 0.25       # monitor front face
MDEP = 0.5
mon = Mesh()
mz0 = STAND_H
# main wooden housing (front face built separately, with the screen hole)
x0, x1 = -MW / 2, MW / 2; z0, z1 = mz0, mz0 + MH
box(mon, (x0, MY0, z0), (x1, MY0 + MDEP, z1), WOOD, skip=("-y",))
# tapered back (old CRT style)
box(mon, (x0 + 0.35, MY0 + MDEP, z0 + 0.25), (x1 - 0.35, MY0 + MDEP + 0.45, z1 - 0.25), WOOD, skip=("-y",))
# front frame with a hole for the screen
sx0, sx1 = -SW / 2, SW / 2; sz0 = z0 + BZ + 0.22; sz1 = sz0 + SH
for mn, mx in [((x0, z0), (x1, sz0)), ((x0, sz1), (x1, z1)), ((x0, sz0), (sx0, sz1)), ((sx1, sz0), (x1, sz1))]:
    face(mon, [(mn[0], MY0, mn[1]), (mx[0], MY0, mn[1]), (mx[0], MY0, mx[1]), (mn[0], MY0, mx[1])], WOOD)
# dark bezel tunnel from the frame to the recessed screen
REC = 0.07
bz = SOLID["bezel"]
for p in [[(sx0, MY0, sz0), (sx0, MY0 + REC, sz0), (sx0, MY0 + REC, sz1), (sx0, MY0, sz1)],
          [(sx1, MY0, sz1), (sx1, MY0 + REC, sz1), (sx1, MY0 + REC, sz0), (sx1, MY0, sz0)],
          [(sx1, MY0, sz0), (sx1, MY0 + REC, sz0), (sx0, MY0 + REC, sz0), (sx0, MY0, sz0)],
          [(sx0, MY0, sz1), (sx0, MY0 + REC, sz1), (sx1, MY0 + REC, sz1), (sx1, MY0, sz1)]]:
    face(mon, p, ATL, bz)
# name plate under the screen
npw, nph = 0.8, 0.2
face(mon, [(-npw / 2, MY0 - 0.01, z0 + 0.1), (npw / 2, MY0 - 0.01, z0 + 0.1), (npw / 2, MY0 - 0.01, z0 + 0.1 + nph), (-npw / 2, MY0 - 0.01, z0 + 0.1 + nph)], ATL, SOLID["nameplate"])
# power light
face(mon, [(x1 - 0.22, MY0 - 0.01, z0 + 0.16), (x1 - 0.14, MY0 - 0.01, z0 + 0.16), (x1 - 0.14, MY0 - 0.01, z0 + 0.24), (x1 - 0.22, MY0 - 0.01, z0 + 0.24)], ATL, SOLID["led"])
# stand: neck + foot
box(mon, (-0.25, MY0 + 0.1, 0.06), (0.25, MY0 + 0.4, STAND_H), WOOD, skip=("top",))
box(mon, (-0.75, MY0 - 0.05, 0), (0.75, MY0 + 0.6, 0.06), WOOD)
mon_ob = mon.build("Monitor", root)

# the screen: its own object, UV 0..1 so Unity can show a RenderTexture or text on it
scr = Mesh()
scr.quad([Vector((sx0, MY0 + REC, sz0)), Vector((sx1, MY0 + REC, sz0)), Vector((sx1, MY0 + REC, sz1)), Vector((sx0, MY0 + REC, sz1))],
         [(0, 0), (1, 0), (1, 1), (0, 1)], SCR)
scr.build("Screen", root)
sc = bpy.data.objects.new("ScreenCenter", None); scn.collection.objects.link(sc)
sc.parent = root; sc.location = (0, MY0 + REC - 0.01, (sz0 + sz1) / 2); sc.rotation_euler = (math.radians(90), 0, math.radians(180))
sc.empty_display_type = "SINGLE_ARROW"; sc.empty_display_size = 0.4

# ---------------------------------------------------------------- speakers (voice chat)
spk = Mesh()
for sgn in (-1, 1):
    cx = sgn * (MW / 2 + 0.45)
    box(spk, (cx - 0.3, MY0 + 0.05, 0), (cx + 0.3, MY0 + 0.55, 1.1), WOOD, skip=("-y",))
    face(spk, [(cx - 0.3, MY0 + 0.05, 0), (cx + 0.3, MY0 + 0.05, 0), (cx + 0.3, MY0 + 0.05, 1.1), (cx - 0.3, MY0 + 0.05, 1.1)], WOOD)
    face(spk, [(cx - 0.22, MY0 + 0.04, 0.12), (cx + 0.22, MY0 + 0.04, 0.12), (cx + 0.22, MY0 + 0.04, 0.98), (cx - 0.22, MY0 + 0.04, 0.98)], ATL, SOLID["grille"])
spk.build("Speakers", root)

# ---------------------------------------------------------------- report + save
DEPS = bpy.context.evaluated_depsgraph_get()
tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in scn.objects if o.type == "MESH")
print("KEYBOARD %.2f x %.2f m, back height %.2f, keys %d, monitor %.2f x %.2f, screen centre %.2f above desk, tris %d" %
      (W, D, back_z, len(KEYS), MW, MH, (sz0 + sz1) / 2, tris))
print("FOOTPRINT depth %.2f m (keyboard front to monitor back)" % (MY0 + MDEP + 0.45))
for im in bpy.data.images: im.pack()
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "LobbyComputer.blend"))
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "LobbyComputer.fbx"), use_selection=False, object_types={"MESH", "EMPTY"},
                         apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
                         bake_space_transform=False, mesh_smooth_type="FACE", path_mode="STRIP", embed_textures=False)
print("DONE")
