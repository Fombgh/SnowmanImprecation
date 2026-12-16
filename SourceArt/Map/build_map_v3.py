import bpy, bmesh, sys, math, random, os
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

args = sys.argv[sys.argv.index("--") + 1:]
SRC, TEXDIR, OUT_BLEND, OUT_FBX = args
random.seed(1337)
bpy.ops.wm.open_mainfile(filepath=SRC)
scene = bpy.context.scene

# ============================================================== materials
PIXEL = {"T_StoneWall", "T_MineRock", "T_Granite", "T_Dirt", "T_Wood", "T_CrystalBlue", "T_CrystalRed",
         "T_CrystalGreen", "T_CrystalPurple"}
TILE = {"T_StoneWall": 4, "T_MineRock": 5, "T_Granite": 4, "T_Dirt": 4, "T_Wood": 3, "T_CrystalBlue": 1.5,
        "T_CrystalRed": 1.5, "T_CrystalGreen": 1.5, "T_CrystalPurple": 1.5, "T_FrostGrass": 10,
        "T_SnowGrass": 6, "T_CliffRock": 10}
MATS = {}

def make_mat(name, tex=None, emit=0.0, color=None, alpha=1.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree; bsdf = nt.nodes["Principled BSDF"]
    bsdf.inputs["Roughness"].default_value = 0.9
    if tex:
        img = bpy.data.images.load(os.path.join(TEXDIR, tex + ".png"), check_existing=True)
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = img
        t.interpolation = "Closest" if tex in PIXEL else "Linear"
        nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
        if emit: nt.links.new(t.outputs["Color"], bsdf.inputs["Emission Color"])
        m["tile"] = TILE.get(tex, 4)
    if color:
        bsdf.inputs["Base Color"].default_value = (*color, 1)
        m.diffuse_color = (*color, alpha)
        if emit: bsdf.inputs["Emission Color"].default_value = (*color, 1)
    if emit:
        bsdf.inputs["Emission Strength"].default_value = emit
        bsdf.inputs["Roughness"].default_value = 0.2
    if alpha < 1:
        bsdf.inputs["Alpha"].default_value = alpha
        bsdf.inputs["Roughness"].default_value = 0.05
    MATS[name] = m

for a in [("M_StoneWall", "T_StoneWall"), ("M_MineCeiling", "T_MineRock"), ("M_Granite", "T_Granite"),
          ("M_Dirt", "T_Dirt"), ("M_Wood", "T_Wood"), ("M_FrostGrass", "T_FrostGrass"),
          ("M_SnowGrass", "T_SnowGrass"), ("M_CliffRock", "T_CliffRock"), ("M_LordImprecator", "T_LordImprecator", 0.3),
          ("M_ComputerScreen", "T_FrameIcon", 1.5),
          ("M_CrystalBlue", "T_CrystalBlue", 3.0), ("M_CrystalRed", "T_CrystalRed", 3.0),
          ("M_CrystalGreen", "T_CrystalGreen", 3.0), ("M_CrystalPurple", "T_CrystalPurple", 3.0),
          ("M_Icon_CrystalBlue", "T_Icon_CrystalBlue", 0.6), ("M_Icon_CrystalRed", "T_Icon_CrystalRed", 0.6),
          ("M_Icon_CrystalGreen", "T_Icon_CrystalGreen", 0.6), ("M_Icon_CrystalPurple", "T_Icon_CrystalPurple", 0.6)]:
    make_mat(a[0], a[1], a[2] if len(a) > 2 else 0)
make_mat("M_Glass", color=(0.6, 0.75, 0.85), alpha=0.25)
make_mat("M_Rug", color=(0.35, 0.05, 0.05))
make_mat("M_Fabric", color=(0.12, 0.22, 0.14))
make_mat("M_Plastic", color=(0.05, 0.05, 0.06))
make_mat("M_Iron", color=(0.08, 0.08, 0.09))
make_mat("M_LampGlow", color=(1.0, 0.7, 0.35), emit=4.0)
make_mat("M_Fire", color=(1.0, 0.35, 0.05), emit=8.0)
make_mat("M_BossOnlyBlocker", color=(1.0, 0.0, 1.0), alpha=0.3)

def world_uvs(obj, tile=None):
    me = obj.data
    if not me.uv_layers: me.uv_layers.new(name="UVMap")
    uv = me.uv_layers.active.data; mw = obj.matrix_world
    for p in me.polygons:
        mat = me.materials[p.material_index] if me.materials else None
        ts = tile or (mat.get("tile", 4) if mat else 4)
        n = p.normal; ax = max(range(3), key=lambda k: abs(n[k]))
        for li in p.loop_indices:
            co = mw @ me.vertices[me.loops[li].vertex_index].co
            if ax == 0: u, v = co.y * (1 if n.x > 0 else -1), co.z
            elif ax == 1: u, v = co.x * (-1 if n.y > 0 else 1), co.z
            else: u, v = co.x, co.y
            uv[li].uv = (u / ts, v / ts)

# ============================================================== original objects
RENAME = {"Cube.004": "Terrain", "Cube.001": "Shaft_Wall_N", "Cube.002": "Shaft_Wall_W", "Cube.003": "Shaft_Wall_E",
          "Cube.005": "Shaft_Wall_S", "Cube.012": "OLD_BoxWalls", "Cube.015": "Lobby_WoodFloorBase",
          "Cube.017": "Lobby_FloorUnder", "Cube.007": "Lobby_Roof", "Cube.020": "Lobby_EastLip", "Cube": "EasterEgg_Cube"}
NEWMAT = {"Terrain": "M_FrostGrass", "Shaft_Wall_N": "M_CliffRock", "Shaft_Wall_W": "M_CliffRock",
          "Shaft_Wall_E": "M_CliffRock", "Shaft_Wall_S": "M_CliffRock", "Lobby_WoodFloorBase": "M_Wood",
          "Lobby_FloorUnder": "M_Wood", "Lobby_Roof": "M_SnowGrass", "Lobby_EastLip": "M_Wood"}
for old, new in RENAME.items():
    o = bpy.data.objects.get(old)
    if not o: continue
    o.name = new
    o.data.transform(o.matrix_world); o.matrix_world = Matrix.Identity(4)
    bm = bmesh.new(); bm.from_mesh(o.data); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(o.data); bm.free()
    if new in NEWMAT:
        o.data.materials.clear(); o.data.materials.append(MATS[NEWMAT[new]]); world_uvs(o)
# the box walls are rebuilt below with windows, a door and the hole to the mines
bpy.data.objects.remove(bpy.data.objects["OLD_BoxWalls"], do_unlink=True)

terrain = bpy.data.objects["Terrain"]
bvh = BVHTree.FromObject(terrain, bpy.context.evaluated_depsgraph_get())
def ground(x, y):
    hit = bvh.ray_cast(Vector((x, y, 300)), Vector((0, 0, -1)))
    return hit[0].z if hit[0] else 0.0

# ============================================================== geometry helpers
class G:
    def __init__(s): s.v = []; s.f = []
GEO = {}
def g(obj, mat): return GEO.setdefault((obj, mat), G())
def poly(gg, pts):
    i = len(gg.v); gg.v += [tuple(p) for p in pts]; gg.f.append(tuple(range(i, i + len(pts))))

def box(mn, mx, side, top=None, bottom=None, M=None, skip=()):
    x0, y0, z0 = mn; x1, y1, z1 = mx
    if x1 - x0 < 1e-4 or y1 - y0 < 1e-4 or z1 - z0 < 1e-4: return
    top = top or side; bottom = bottom or side
    faces = {"bottom": (bottom, [(x0, y0, z0), (x0, y1, z0), (x1, y1, z0), (x1, y0, z0)]),
             "top": (top, [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]),
             "-y": (side, [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)]),
             "+y": (side, [(x0, y1, z0), (x0, y1, z1), (x1, y1, z1), (x1, y1, z0)]),
             "-x": (side, [(x0, y0, z0), (x0, y0, z1), (x0, y1, z1), (x0, y1, z0)]),
             "+x": (side, [(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)])}
    for k, (gg, pts) in faces.items():
        if k in skip: continue
        if M is not None: pts = [M @ Vector(p) for p in pts]
        poly(gg, pts)

def obox(center, size, yaw, gg, pitch=0.0):
    M = Matrix.Translation(center) @ Matrix.Rotation(yaw, 4, "Z") @ Matrix.Rotation(pitch, 4, "X")
    sx, sy, sz = [s / 2 for s in size]
    box((-sx, -sy, -sz), (sx, sy, sz), gg, M=M)

def wall(axis, t0, t1, a, b, z0, z1, gaps, gg, **kw):
    """axis 'x': wall runs along x from a..b, thickness y t0..t1. axis 'y': runs along y, thickness x t0..t1.
    gaps: list of (g0, g1, gz0, gz1) openings."""
    def B(s0, s1, za, zb):
        if s1 - s0 < 1e-3 or zb - za < 1e-3: return
        if axis == "x": box((s0, t0, za), (s1, t1, zb), gg, **kw)
        else: box((t0, s0, za), (t1, s1, zb), gg, **kw)
    cur = a
    for g0, g1, gz0, gz1 in sorted(gaps):
        B(cur, g0, z0, z1); B(g0, g1, z0, gz0); B(g0, g1, gz1, z1); cur = g1
    B(cur, b, z0, z1)

def prism(gg, base, r, h, sides, r_top=None, apex=None, M=None, cap=True, top_cap=True):
    r_top = r if r_top is None else r_top
    T = Matrix.Translation(base) @ (M or Matrix.Identity(4))
    ring = lambda rr, z: [T @ Vector((rr * math.cos(2 * math.pi * k / sides), rr * math.sin(2 * math.pi * k / sides), z)) for k in range(sides)]
    b = ring(r, 0)
    if r_top > 0:
        t = ring(r_top, h)
        for k in range(sides): poly(gg, [b[k], b[(k + 1) % sides], t[(k + 1) % sides], t[k]])
        if apex:
            tip = T @ Vector((0, 0, h + apex))
            for k in range(sides): poly(gg, [t[k], t[(k + 1) % sides], tip])
        elif top_cap: poly(gg, t)
    else:
        tip = T @ Vector((0, 0, h))
        for k in range(sides): poly(gg, [b[k], b[(k + 1) % sides], tip])
    if cap: poly(gg, list(reversed(b)))

def crystal_cluster(gg, pos, scale, up=Vector((0, 0, 1))):
    base_rot = up.normalized().to_track_quat("Z", "Y").to_matrix().to_4x4()
    for _ in range(random.randint(4, 7)):
        tilt = Matrix.Rotation(random.uniform(-0.6, 0.6), 4, "X") @ Matrix.Rotation(random.uniform(-0.6, 0.6), 4, "Y")
        r = random.uniform(0.15, 0.35) * scale; h = random.uniform(0.8, 2.2) * scale
        off = base_rot @ Vector((random.uniform(-0.4, 0.4) * scale, random.uniform(-0.4, 0.4) * scale, -0.1))
        prism(gg, pos + off, r, h, 6, r_top=r * 0.9, apex=r * 1.8, M=base_rot @ tilt, cap=False)

def boulder(gg, x, y, z, s):
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0)
    sc = Vector((s * random.uniform(0.8, 1.4), s * random.uniform(0.8, 1.4), s * random.uniform(0.5, 0.9)))
    yaw = random.uniform(0, 6.28)
    for v in bm.verts:
        p = v.co * random.uniform(0.85, 1.1); p = Vector((p.x * sc.x, p.y * sc.y, p.z * sc.z))
        v.co = Matrix.Rotation(yaw, 3, "Z") @ p + Vector((x, y, z))
    for f in bm.faces: poly(gg, [v.co.copy() for v in f.verts])
    bm.free()

def picture(gg, center, w, h, yaw, tilt=0.0):
    """Plane facing -Y before yaw; UVs 0..1 assigned later for UV01 objects."""
    M = Matrix.Translation(center) @ Matrix.Rotation(yaw, 4, "Z") @ Matrix.Rotation(tilt, 4, "X")
    poly(gg, [M @ Vector(p) for p in [(-w / 2, 0, -h / 2), (w / 2, 0, -h / 2), (w / 2, 0, h / 2), (-w / 2, 0, h / 2)]])

EMPTIES, LIGHTS = [], []
def empty(name, loc, kind="PLAIN_AXES", size=1.0, rot=(0, 0, 0)): EMPTIES.append((name, Vector(loc), kind, size, rot))
def light(name, loc, color, energy, radius=30): LIGHTS.append((name, Vector(loc), color, energy, radius))

# ============================================================== THE LOBBY (box on top of the tower)
LX0, LX1, LY0, LY1 = -45.5, 42.4, -38.8, 39.2   # inner faces
FZ, CZ = 69.1, 82.0                            # lobby floor / cozy ceiling
HOLE = (-12.4, -7.6, 9.9, 9.7)                 # shaft opening from the ground
MINE_GAP = (0.6, 5.6)                          # y-range of the hole to the mines in the west wall
OUT = g("Lobby_Walls", "M_CliffRock"); PAN = g("Lobby_Walls", "M_Wood")
GL = g("Lobby_Windows", "M_Glass"); WF = g("Lobby_Windows", "M_Wood")
WIN_Z = (72.0, 78.0)
n_win = [(-40, -34), (-28, -22), (12, 18), (24, 30), (34, 39)]
s_win = [(-40, -34), (-28, -22), (-16, -10), (12, 18), (24, 30), (34, 39)]
e_win = [(-30, -24), (18, 24)]
EAST_DOOR = (-2.0, 3.0, FZ, 75.1)
def gaps(lst): return [(a, b, WIN_Z[0], WIN_Z[1]) for a, b in lst]
# outer rock shell (full height up to the roof)
wall("x", LY1, 40.6, -47.0, 43.5, 67.5, 104.6, gaps(n_win), OUT)
wall("x", -40.2, LY0, -47.0, 43.5, 67.5, 104.6, gaps(s_win), OUT)
wall("y", LX1, 43.5, LY0, LY1, 67.5, 104.6, gaps(e_win) + [EAST_DOOR], OUT)
wall("y", -47.0, LX0, LY0, LY1, 67.5, 104.6, [(MINE_GAP[0], MINE_GAP[1], FZ, 76.0)], OUT)
# warm wood paneling inside, up to the cozy ceiling
wall("x", LY1 - 0.25, LY1, LX0, LX1, FZ, CZ, gaps(n_win), PAN)
wall("x", LY0, LY0 + 0.25, LX0, LX1, FZ, CZ, gaps(s_win), PAN)
wall("y", LX1 - 0.25, LX1, LY0, LY1, FZ, CZ, gaps(e_win) + [EAST_DOOR], PAN)
wall("y", LX0, LX0 + 0.25, LY0, LY1, FZ, CZ, [(MINE_GAP[0], MINE_GAP[1], FZ, 76.0)], PAN)
# glass + frames
for lst, axis, c in [(n_win, "x", LY1 + 0.6), (s_win, "x", LY0 - 0.6), (e_win, "y", LX1 + 0.5)]:
    for a, b in lst:
        if axis == "x":
            poly(GL, [(a, c, WIN_Z[0]), (b, c, WIN_Z[0]), (b, c, WIN_Z[1]), (a, c, WIN_Z[1])])
            poly(GL, [(a, c, WIN_Z[0]), (a, c, WIN_Z[1]), (b, c, WIN_Z[1]), (b, c, WIN_Z[0])])
            box((a, c - 0.9, WIN_Z[0] - 0.3), (b, c + 0.9, WIN_Z[0]), WF)
            box(((a + b) / 2 - 0.15, c - 0.2, WIN_Z[0]), ((a + b) / 2 + 0.15, c + 0.2, WIN_Z[1]), WF)
            box((a, c - 0.2, (WIN_Z[0] + WIN_Z[1]) / 2 - 0.15), (b, c + 0.2, (WIN_Z[0] + WIN_Z[1]) / 2 + 0.15), WF)
        else:
            poly(GL, [(c, a, WIN_Z[0]), (c, a, WIN_Z[1]), (c, b, WIN_Z[1]), (c, b, WIN_Z[0])])
            poly(GL, [(c, a, WIN_Z[0]), (c, b, WIN_Z[0]), (c, b, WIN_Z[1]), (c, a, WIN_Z[1])])
            box((c - 0.9, a, WIN_Z[0] - 0.3), (c + 0.9, b, WIN_Z[0]), WF)
            box((c - 0.2, (a + b) / 2 - 0.15, WIN_Z[0]), (c + 0.2, (a + b) / 2 + 0.15, WIN_Z[1]), WF)
# floor (planks) around the shaft opening, ceiling + beams
LF = g("Lobby_Floor", "M_Wood")
hx0, hy0, hx1, hy1 = HOLE
for mn, mx in [((LX0, LY0), (LX1, hy0)), ((LX0, hy1), (LX1, LY1)), ((LX0, hy0), (hx0, hy1)), ((hx1, hy0), (LX1, hy1))]:
    box((mn[0], mn[1], FZ - 0.3), (mx[0], mx[1], FZ), LF)
LC = g("Lobby_Ceiling", "M_Wood")
box((LX0, LY0, CZ), (LX1, LY1, CZ + 0.5), LC)
x = LX0 + 6
while x < LX1:
    box((x - 0.35, LY0, CZ - 0.8), (x + 0.35, LY1, CZ), LC); x += 8
# railing round the shaft opening (south side left open to climb in/out)
RL = g("Lobby_Furniture", "M_Wood")
for (ax, c, a, b) in [("x", hy1, hx0, hx1), ("y", hx0, hy0, hy1), ("y", hx1, hy0, hy1)]:
    s = a
    while s <= b + 0.01:
        if ax == "x": box((s - 0.15, c - 0.15, FZ), (s + 0.15, c + 0.15, FZ + 1.6), RL)
        else: box((c - 0.15, s - 0.15, FZ), (c + 0.15, s + 0.15, FZ + 1.6), RL)
        s += 2.5
    if ax == "x": box((a, c - 0.2, FZ + 1.6), (b, c + 0.2, FZ + 1.9), RL)
    else: box((c - 0.2, a, FZ + 1.6), (c + 0.2, b, FZ + 1.9), RL)
empty("PlayerSpawn", (-1, 16, FZ + 1), "SINGLE_ARROW", 3)
# --- fireplace + Lord Imprecator portrait (north wall)
FP = g("Lobby_Fireplace", "M_StoneWall"); FIRE = g("Lobby_Fireplace", "M_Fire"); SOOT = g("Lobby_Fireplace", "M_MineCeiling")
box((-6.5, LY1 - 3.2, FZ), (4.5, LY1 - 0.25, FZ + 5.0), FP)
box((-4.0, LY1 - 3.25, FZ + 0.4), (2.0, LY1 - 1.2, FZ + 3.4), SOOT)  # firebox recess face
box((-5.0, LY1 - 2.6, FZ + 5.0), (3.0, LY1 - 0.25, CZ), FP)          # chimney
box((-7.0, LY1 - 3.6, FZ + 5.0), (5.0, LY1 - 0.25, FZ + 5.5), FP)    # mantel
box((-5.5, LY1 - 5.2, FZ), (3.5, LY1 - 3.2, FZ + 0.3), FP)  # hearth
for k in range(4):
    prism(FIRE, Vector((-2.6 + k * 1.1, LY1 - 4.2, FZ + 0.3)), 0.45, 1.6 + random.uniform(0, 0.8), 5, r_top=0)
light("Light_Lobby_Fireplace", (-1, LY1 - 5, FZ + 1.5), (1.0, 0.5, 0.2), 2500, 25)
PO = g("UV01_Lobby_Portrait", "M_LordImprecator")
picture(PO, Vector((-1.0, LY1 - 2.65, FZ + 8.6)), 4.6, 4.6, 0.0)
for mn, mx in [((-3.6, LY1 - 2.9, FZ + 6.0), (1.6, LY1 - 2.6, FZ + 6.3)), ((-3.6, LY1 - 2.9, FZ + 10.9), (1.6, LY1 - 2.6, FZ + 11.2)),
               ((-3.6, LY1 - 2.9, FZ + 6.0), (-3.3, LY1 - 2.6, FZ + 11.2)), ((1.3, LY1 - 2.9, FZ + 6.0), (1.6, LY1 - 2.6, FZ + 11.2))]:
    box(mn, mx, RL)
# --- rug + couches in front of the fire
box((-10, 22, FZ), (8, 33, FZ + 0.06), g("Lobby_Furniture", "M_Rug"))
FA = g("Lobby_Furniture", "M_Fabric")
def couch(x0, y0, x1, y1, back):
    box((x0, y0, FZ), (x1, y1, FZ + 0.75), FA)
    if back == "S": box((x0, y0 - 0.6, FZ), (x1, y0, FZ + 1.8), FA)
    if back == "W": box((x0 - 0.6, y0, FZ), (x0, y1, FZ + 1.8), FA)
    if back == "E": box((x1, y0, FZ), (x1 + 0.6, y1, FZ + 1.8), FA)
couch(-7, 19.5, 5, 21.5, "S"); couch(-14, 23, -12, 31, "W"); couch(10, 23, 12, 31, "E")
box((-3.5, 25, FZ), (1.5, 28, FZ + 0.9), RL)  # coffee table
# --- the computer corner (north-east)
DK = g("Lobby_Computer", "M_Wood"); PL = g("Lobby_Computer", "M_Plastic")
box((27, 31, FZ + 1.1), (37, 35, FZ + 1.25), DK)
for xx in (27.2, 36.4):
    for yy in (31.2, 34.4): box((xx, yy, FZ), (xx + 0.4, yy + 0.4, FZ + 1.1), DK)
box((30.2, 33.6, FZ + 1.25), (33.8, 34.0, FZ + 3.5), PL)   # monitor
box((31.7, 33.8, FZ + 1.25), (32.3, 34.4, FZ + 1.6), PL)   # stand
box((30.4, 31.5, FZ + 1.25), (33.6, 32.4, FZ + 1.35), PL)  # keyboard
box((34.6, 31.4, FZ + 1.25), (35.0, 31.9, FZ + 1.3), PL)   # mouse
box((35.6, 32.0, FZ), (36.8, 34.6, FZ + 2.2), PL)          # PC tower
picture(g("UV01_Lobby_ComputerScreen", "M_ComputerScreen"), Vector((32.0, 33.55, FZ + 2.4)), 3.3, 1.95, 0.0)
box((30.5, 28.0, FZ + 0.9), (33.5, 30.5, FZ + 1.15), FA)   # chair seat
box((30.5, 27.6, FZ + 1.15), (33.5, 28.0, FZ + 3.0), FA)   # chair back
box((31.8, 29.0, FZ), (32.2, 29.4, FZ + 0.9), PL)
box((26, 26, FZ), (38, 37, FZ + 0.06), g("Lobby_Furniture", "M_Rug"))
empty("Lobby_Computer", (32.0, 33.4, FZ + 2.4), "CUBE", 1)
light("Light_Lobby_Computer", (32, 31, FZ + 3.5), (0.5, 0.8, 1.0), 400, 10)
# --- bookshelves (south wall), crates, tables, hanging lamps
BOOK = [g("Lobby_Furniture", "M_Rug"), g("Lobby_Furniture", "M_Fabric"), g("Lobby_Furniture", "M_Granite")]
for x0 in (-33.5, -21.5, -8, -1, 6):
    y0, y1 = LY0 + 0.25, LY0 + 1.6
    box((x0, y0, FZ), (x0 + 0.3, y1, FZ + 6), RL); box((x0 + 4.7, y0, FZ), (x0 + 5, y1, FZ + 6), RL)
    box((x0, y0, FZ), (x0 + 5, y0 + 0.2, FZ + 6), RL)
    for k in range(5):
        z = FZ + 0.2 + k * 1.4
        box((x0, y0, z), (x0 + 5, y1, z + 0.15), RL)
        if k < 4:
            bx = x0 + 0.4
            while bx < x0 + 4.4:
                w = random.uniform(0.2, 0.4)
                box((bx, y0 + 0.3, z + 0.15), (bx + w, y1 - 0.1, z + 0.15 + random.uniform(0.8, 1.15)), random.choice(BOOK))
                bx += w + 0.03
for (x, y, n) in [(36, -8, 3), (38, 9, 2), (-40, 30, 2), (-40, -30, 3)]:
    for k in range(n): obox(Vector((x + random.uniform(-0.3, 0.3), y, FZ + 0.9 + 1.8 * k)), (1.8, 1.8, 1.8), random.uniform(-0.3, 0.3), RL)
for (x, y) in [(-28, 10), (22, 10), (-28, -22), (22, -22)]:
    box((x - 1.6, y - 1.6, FZ + 1.1), (x + 1.6, y + 1.6, FZ + 1.3), RL); box((x - 0.3, y - 0.3, FZ), (x + 0.3, y + 0.3, FZ + 1.1), RL)
    for dx, dy in ((2.4, 0), (-2.4, 0), (0, 2.4), (0, -2.4)):
        box((x + dx - 0.6, y + dy - 0.6, FZ), (x + dx + 0.6, y + dy + 0.6, FZ + 0.8), FA)
LG = g("Lobby_Furniture", "M_LampGlow")
for k, (x, y) in enumerate([(-28, 10), (22, 10), (-28, -22), (22, -22), (-1, 26), (32, 31)]):
    box((x - 0.05, y - 0.05, CZ - 4), (x + 0.05, y + 0.05, CZ - 0.8), g("Lobby_Furniture", "M_Iron"))
    box((x - 0.5, y - 0.5, CZ - 4.8), (x + 0.5, y + 0.5, CZ - 4), LG)
    if k < 4: light(f"Light_Lobby_Lamp_{k}", (x, y, CZ - 5.2), (1.0, 0.75, 0.45), 900, 18)
# hole to the mines in the west wall: rough rocks round the edges + timber frame
RB = g("Lobby_MineHole", "M_CliffRock"); MT = g("Lobby_MineHole", "M_Wood")
for k in range(9):
    yy = random.choice([MINE_GAP[0] - 0.6, MINE_GAP[1] + 0.6, random.uniform(*MINE_GAP)])
    zz = FZ + 7.3 if MINE_GAP[0] < yy < MINE_GAP[1] else random.uniform(FZ, 76)
    boulder(RB, LX0 + 0.6, yy, zz, random.uniform(0.6, 1.2))
for yy in (MINE_GAP[0] - 0.25, MINE_GAP[1] - 0.25):
    box((LX0 + 0.25, yy, FZ), (LX0 + 0.75, yy + 0.5, 76.0), MT)
box((LX0 + 0.25, MINE_GAP[0] - 0.25, 76.0), (LX0 + 0.75, MINE_GAP[1] + 0.25, 76.6), MT)
empty("Lobby_ToMines", (LX0 + 1, sum(MINE_GAP) / 2, FZ + 1), "SINGLE_ARROW", 2)

# ============================================================== shaft ledges (ground -> lobby) + east balcony scaffold
ST = g("Shaft_Ledges", "M_Wood")
z = 4.0; k = 0
while z < 66:
    w = "WNES"[k % 4]; off = random.uniform(-2.5, 2.5)
    if w == "W": box((-10.4, -1 + off, z - 0.35), (-8.6, 4 + off, z), ST)
    if w == "E": box((5.7, -1 + off, z - 0.35), (7.5, 4 + off, z), ST)
    if w == "N" or (w == "S" and z <= 13): box((-4 + off, 5.7, z - 0.35), (1 + off, 7.5, z), ST)
    if w == "S" and z > 13: box((-4 + off, -5.9, z - 0.35), (1 + off, -4.1, z), ST)
    z += 4.2; k += 1
for z in (20, 40, 58): box((-10.4, 0.6, z), (7.5, 1.2, z + 0.6), ST)
crystal_cluster(g("Shaft_Crystals", "M_CrystalBlue"), Vector((-10.2, 4, 35)), 1.2, Vector((1, 0, 0.2)))
light("Light_Shaft_Mid", (-1, 1, 35), (0.4, 0.6, 1.0), 3000, 25)
SC = g("Scaffold_Tower", "M_Wood")
box((43.5, -3.0, 68.7), (49.0, 4.0, 69.35), SC)
for yy in (-3.0, 3.6): box((48.6, yy, 69.35), (49.0, yy + 0.4, 70.6), SC)
TC = Vector((63.0, 0.5, 0))
for dx, dy in ((-1.5, -1.5), (1.5, -1.5), (-1.5, 1.5), (1.5, 1.5)):
    box((TC.x + dx - 0.4, TC.y + dy - 0.4, ground(TC.x + dx, TC.y + dy) - 1), (TC.x + dx + 0.4, TC.y + dy + 0.4, 68), SC)
z = 12.0
while z < 68:
    box((TC.x - 1.9, TC.y - 1.9, z), (TC.x + 1.9, TC.y - 1.1, z + 0.5), SC); box((TC.x - 1.9, TC.y + 1.1, z), (TC.x + 1.9, TC.y + 1.9, z + 0.5), SC); z += 8
ang = math.pi; z = 66.0
while z > ground(TC.x, TC.y) + 3:
    p = Vector((TC.x + 8.5 * math.cos(ang), TC.y + 8.5 * math.sin(ang), z))
    obox(p, (4.5, 4.5, 0.45), ang, SC)
    obox((p + Vector((TC.x, TC.y, z))) / 2 + Vector((0, 0, 0.6)), (6.5, 0.5, 0.5), ang, SC)
    ang -= math.radians(45); z -= 4.0
empty("Exit_Balcony", (46, 0.5, 70.5), "SINGLE_ARROW", 3)

# ============================================================== THE MOUNTAIN (holds the mines, the arena and the cave)
MX0, MX1, MY0, MY1 = -158.0, -48.0, -158.0, 158.0
TOPZ = 114.0
MT_ = g("Mountain_Shell", "M_CliffRock"); MTOP = g("Mountain_Shell", "M_SnowGrass")
TUN_L = (MINE_GAP[0], MINE_GAP[1], FZ, 76.0)
def jagged_face(axis, t_in, t_out, a, b, gaps_, ext=(-1.5, 4.0)):
    s = a
    while s < b - 0.01:
        ln = min(random.uniform(9, 15), b - s)
        extra = random.uniform(*ext)
        hg = TOPZ + random.uniform(0, 14)
        sub = [(max(g0, s), min(g1, s + ln), gz0, gz1) for g0, g1, gz0, gz1 in gaps_ if g1 > s and g0 < s + ln]
        if axis == "y":  # face runs along y, thickness in x
            o0, o1 = (t_in, t_out + extra) if t_out > t_in else (t_out - extra, t_in)
            wall("y", o0, o1, s, s + ln, -6, hg, sub, MT_)
        else:
            o0, o1 = (t_in, t_out + extra) if t_out > t_in else (t_out - extra, t_in)
            wall("x", o0, o1, s, s + ln, -6, hg, sub, MT_)
        s += ln
jagged_face("y", -57.0, -48.5, MY0, MY1, [TUN_L], ext=(-1.0, 0.4))   # east face (towards the lobby)
jagged_face("y", -150.0, -158.0, MY0, MY1, [])      # west face
jagged_face("x", 150.0, 158.0, MX0, MX1, [])        # north face
jagged_face("x", -150.0, -158.0, MX0, MX1, [])      # south face
box((MX0, MY0, TOPZ), (MX1 - 1, MY1, TOPZ + 2.0), MT_, top=MTOP)
for _ in range(14):
    boulder(MTOP, random.uniform(MX0 + 8, MX1 - 8), random.uniform(MY0 + 8, MY1 - 8), TOPZ + 2, random.uniform(4, 9))
# tunnel lobby -> mines
TN = g("Mines_Tunnels", "M_StoneWall"); TNF = g("Mines_Tunnels", "M_Dirt"); TNC = g("Mines_Tunnels", "M_MineCeiling"); TNT = g("Mines_Tunnels", "M_Wood")
def tunnel(axis, a, b, c0, c1, z0, z1):
    if axis == "x":
        box((a, c0, z0 - 0.4), (b, c1, z0), TNF); box((a, c0, z1), (b, c1, z1 + 0.6), TNC)
        box((a, c0 - 0.8, z0), (b, c0, z1), TN); box((a, c1, z0), (b, c1 + 0.8, z1), TN)
        s = a + 1
        while s < b:
            box((s, c0, z0), (s + 0.5, c0 + 0.5, z1), TNT); box((s, c1 - 0.5, z0), (s + 0.5, c1, z1), TNT)
            box((s, c0, z1 - 0.6), (s + 0.5, c1, z1), TNT); s += 3
    else:
        box((c0, a, z0 - 0.4), (c1, b, z0), TNF); box((c0, a, z1), (c1, b, z1 + 0.6), TNC)
        box((c0 - 0.8, a, z0), (c0, b, z1), TN); box((c1, a, z0), (c1 + 0.8, b, z1), TN)
        s = a + 1
        while s < b:
            box((c0, s, z0), (c0 + 0.5, s + 0.5, z1), TNT); box((c1 - 0.5, s, z0), (c1, s + 0.5, z1), TNT)
            box((c0, s, z1 - 0.6), (c1, s + 0.5, z1), TNT); s += 3
tunnel("x", -58.5, LX0 - 1.4, MINE_GAP[0], MINE_GAP[1], FZ, 76.0)

# ============================================================== THE MINES (maze, 2 levels)
X0, X1, Y0, Y1 = -146.0, -58.5, -56.0, 56.0
NX, NY = 14, 18
CX, CY = (X1 - X0) / NX, (Y1 - Y0) / NY
cx = lambda i: X0 + i * CX
cy = lambda j: Y0 + j * CY
def cell_of(x, y): return (int((x - X0) // CX), int((y - Y0) // CY))
ENTRY_CELL = cell_of(X1 - 1, sum(MINE_GAP) / 2)
BOSS_DOOR = (-105.0, -99.0)
CAVE_DOOR = (-104.0, -99.0)
LEVELS = {
    "L1": dict(floor=FZ, ceil=77.0,
               rooms={"BlueSafeRoom": [(i, j) for i in range(0, 3) for j in range(7, 10)],
                      "BossAntechamber": [(i, j) for i in range(5, 9) for j in range(15, 18)],
                      "CaveAntechamber": [(i, j) for i in range(5, 9) for j in range(0, 2)]},
               border={"E": [(MINE_GAP[0], MINE_GAP[1], FZ, 76.0)], "N": [(BOSS_DOOR[0], BOSS_DOOR[1], FZ, 76.5)],
                       "S": [(CAVE_DOOR[0], CAVE_DOOR[1], FZ, 76.0)], "W": []}),
    "L2": dict(floor=78.1, ceil=86.0,
               rooms={"RedLair": [(i, j) for i in range(10, 13) for j in range(13, 16)],
                      "BlueCavern": [(i, j) for i in range(1, 4) for j in range(2, 5)]},
               border={"E": [], "N": [], "S": [], "W": []}),
}
CLIMB_CELLS = [(3, 12), (10, 4), (7, 9), (12, 10)]
WALL_T = 0.8
ek = lambda a, b: tuple(sorted((a, b)))

def make_maze(rooms, seed):
    rnd = random.Random(seed)
    cells = [(i, j) for i in range(NX) for j in range(NY)]
    open_e = set(); seen = {cells[0]}; stack = [cells[0]]
    while stack:
        c = stack[-1]
        nb = [(c[0] + dx, c[1] + dy) for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))]
        nb = [n for n in nb if 0 <= n[0] < NX and 0 <= n[1] < NY and n not in seen]
        if nb:
            n = rnd.choice(nb); open_e.add(ek(c, n)); seen.add(n); stack.append(n)
        else: stack.pop()
    for r in rooms.values():
        for a in r:
            for b in r:
                if abs(a[0] - b[0]) + abs(a[1] - b[1]) == 1: open_e.add(ek(a, b))
    allint = [ek((i, j), n) for i in range(NX) for j in range(NY) for n in ((i + 1, j), (i, j + 1)) if n[0] < NX and n[1] < NY]
    closed = [e for e in allint if e not in open_e]
    for e in rnd.sample(closed, int(len(closed) * 0.18)): open_e.add(e)
    for i in range(NX):           # no dead ends
        for j in range(NY):
            c = (i, j)
            nbs = [n for n in [(i + 1, j), (i - 1, j), (i, j + 1), (i, j - 1)] if 0 <= n[0] < NX and 0 <= n[1] < NY]
            if sum(ek(c, n) in open_e for n in nbs) < 2:
                cand = [n for n in nbs if ek(c, n) not in open_e]
                if cand: open_e.add(ek(c, rnd.choice(cand)))
    return open_e

MAZES = {}
def build_level(L, cfg, seed):
    fz, cz = cfg["floor"], cfg["ceil"]
    W = g(f"Mines_{L}_Walls", "M_StoneWall"); FL = g(f"Mines_{L}_Floor", "M_Dirt"); GR = g(f"Mines_{L}_Floor", "M_Granite")
    CE = g(f"Mines_{L}_Ceiling", "M_MineCeiling"); TB = g(f"Mines_{L}_Timber", "M_Wood")
    CB = g(f"Mines_{L}_Crystals", "M_CrystalBlue"); CR = g(f"Mines_{L}_Crystals", "M_CrystalRed")
    open_e = make_maze(cfg["rooms"], seed); MAZES[L] = open_e
    room_cells = {c for r in cfg["rooms"].values() for c in r}
    for i in range(NX):
        for j in range(NY):
            c = (i, j); fm = GR if c in room_cells else FL
            x0, x1, y0, y1 = cx(i), cx(i + 1), cy(j), cy(j + 1)
            if L == "L2" and c in CLIMB_CELLS: continue
            box((x0, y0, fz - (1.1 if L == "L2" else 0.4)), (x1, y1, fz), fm, bottom=CE if L == "L2" else fm)
            if L == "L2": box((x0, y0, cz), (x1, y1, cz + 1.0), CE, skip=("top",))
    for i in range(NX):
        for j in range(NY):
            if i + 1 < NX and ek((i, j), (i + 1, j)) not in open_e:
                x = cx(i + 1); box((x - WALL_T / 2, cy(j), fz), (x + WALL_T / 2, cy(j + 1), cz), W, skip=("top",))
            if j + 1 < NY and ek((i, j), (i, j + 1)) not in open_e:
                y = cy(j + 1); box((cx(i), y - WALL_T / 2, fz), (cx(i + 1), y + WALL_T / 2, cz), W, skip=("top",))
    b = cfg["border"]
    wall("y", X0 - 0.8, X0, Y0 - 0.8, Y1 + 0.8, fz - 0.4, cz + 1, b["W"], W)
    wall("y", X1, X1 + 0.8, Y0 - 0.8, Y1 + 0.8, fz - 0.4, cz + 1, b["E"], W)
    wall("x", Y0 - 0.8, Y0, X0, X1, fz - 0.4, cz + 1, b["S"], W)
    wall("x", Y1, Y1 + 0.8, X0, X1, fz - 0.4, cz + 1, b["N"], W)
    in_room = lambda i, j: any(all(a in r for a in [(i - 1, j - 1), (i, j - 1), (i - 1, j), (i, j)]) for r in cfg["rooms"].values())
    for i in range(1, NX):
        for j in range(1, NY):
            if not in_room(i, j):
                box((cx(i) - 0.45, cy(j) - 0.45, fz), (cx(i) + 0.45, cy(j) + 0.45, cz), TB, skip=("top",))
    bz0, bz1 = cz - 1.4, cz - 0.8
    for (a, bb) in open_e:
        if any(a in r and bb in r for r in cfg["rooms"].values()): continue
        if a[0] != bb[0]:
            x = cx(max(a[0], bb[0])); box((x - 0.3, cy(a[1]), bz0), (x + 0.3, cy(a[1] + 1), bz1), TB)
        else:
            y = cy(max(a[1], bb[1])); box((cx(a[0]), y - 0.3, bz0), (cx(a[0] + 1), y + 0.3, bz1), TB)
    for name, cells in cfg["rooms"].items():
        rx0, rx1 = cx(min(c[0] for c in cells)), cx(max(c[0] for c in cells) + 1)
        ry0, ry1 = cy(min(c[1] for c in cells)), cy(max(c[1] for c in cells) + 1)
        ctr = Vector(((rx0 + rx1) / 2, (ry0 + ry1) / 2, fz))
        red = "Red" in name or "Boss" in name
        gg = CR if red else CB
        for _ in range(7):
            p = Vector((random.uniform(rx0 + 1.5, rx1 - 1.5), random.choice([ry0 + 0.8, ry1 - 0.8]), random.uniform(fz + 1, cz - 1.5)))
            crystal_cluster(gg, p, random.uniform(0.7, 1.3), Vector((0, 1 if p.y < ctr.y else -1, 0.3)))
        light(f"Light_{L}_{name}", ctr + Vector((0, 0, (cz - fz) * 0.6)), (1.0, 0.15, 0.1) if red else (0.25, 0.55, 1.0), 3500)
        if "Red" in name: empty(f"MonsterSpawn_{L}_{name}", ctr + Vector((0, 0, 1)), "ARROWS", 2)
        elif "Blue" in name: empty(f"SafeZone_{L}_{name}", ctr + Vector((0, 0, 1)), "CUBE", 6)
    corridor = [(i, j) for i in range(NX) for j in range(NY) if (i, j) not in room_cells and (i, j) not in CLIMB_CELLS]
    for c in random.sample(corridor, 16):
        p = Vector((cx(c[0]) + random.choice([1.0, CX - 1.0]), cy(c[1]) + random.choice([1.0, CY - 1.0]), fz))
        crystal_cluster(CB if random.random() < (0.7 if L == "L1" else 0.3) else CR, p, random.uniform(0.4, 0.7))
    for k, c in enumerate(random.sample(corridor, 12)):
        empty(f"Patrol_{L}_{k:02d}", (cx(c[0]) + CX / 2, cy(c[1]) + CY / 2, fz + 1), "SPHERE", 0.5)

for n, (L, cfg) in enumerate(LEVELS.items()): build_level(L, cfg, 200 + n)
TB = g("Mines_Ladders", "M_Wood")
for (i, j) in CLIMB_CELLS:
    x = cx(i) + 1.2; y0, y1 = cy(j) + 1.5, cy(j + 1) - 1.5
    for y in (y0, y1): box((x - 0.2, y - 0.2, FZ), (x + 0.2, y + 0.2, 80.5), TB)
    z = 70.0
    while z < 80: box((x - 0.15, y0, z), (x + 0.15, y1, z + 0.3), TB); z += 1.4
    empty(f"ClimbHole_{i}_{j}", (cx(i) + CX / 2, cy(j) + CY / 2, 73), "CUBE", 2)

# ============================================================== HEAVY BOSS DOOR + tunnel
tunnel("y", Y1 + 0.8, 62.0, BOSS_DOOR[0], BOSS_DOOR[1], FZ, 76.5)
DR = g("BossDoor", "M_Wood"); DI = g("BossDoor", "M_Iron")
dy0, dy1 = 58.6, 59.6
box((BOSS_DOOR[0], dy0, FZ), (BOSS_DOOR[1], dy1, 76.5), DR)
for z in (70.0, 72.6, 75.2):
    box((BOSS_DOOR[0], dy0 - 0.15, z), (BOSS_DOOR[1], dy1 + 0.15, z + 0.5), DI)
for x in (BOSS_DOOR[0] + 0.6, (BOSS_DOOR[0] + BOSS_DOOR[1]) / 2 - 0.25, BOSS_DOOR[1] - 1.1):
    box((x, dy0 - 0.15, FZ), (x + 0.5, dy1 + 0.15, 76.5), DI)
for x in (BOSS_DOOR[0] + 0.4, BOSS_DOOR[1] - 0.4):
    for z in (70.25, 72.85, 75.45):
        prism(DI, Vector((x, dy0 - 0.15, z)), 0.18, 0.25, 6, r_top=0, M=Matrix.Rotation(math.pi / 2, 4, "X"))
FRM = g("BossDoor_Frame", "M_StoneWall")
box((BOSS_DOOR[0] - 1.6, dy0 - 0.6, FZ), (BOSS_DOOR[0], dy1 + 0.6, 78), FRM)
box((BOSS_DOOR[1], dy0 - 0.6, FZ), (BOSS_DOOR[1] + 1.6, dy1 + 0.6, 78), FRM)
box((BOSS_DOOR[0] - 1.6, dy0 - 0.6, 76.5), (BOSS_DOOR[1] + 1.6, dy1 + 0.6, 78), FRM)
for x in (BOSS_DOOR[0] - 1.0, BOSS_DOOR[1] + 1.0):
    crystal_cluster(g("BossDoor_Frame", "M_CrystalRed"), Vector((x, dy0 - 0.7, 76.2)), 0.6, Vector((0, -1, 0.2)))
light("Light_BossDoor", ((BOSS_DOOR[0] + BOSS_DOOR[1]) / 2, dy0 - 3, 75), (1.0, 0.15, 0.1), 1500, 15)
empty("BossDoor_Hinge", (BOSS_DOOR[0], (dy0 + dy1) / 2, FZ), "PLAIN_AXES", 2)

# ============================================================== BOSS ARENA
AX0, AX1, AY0, AY1 = -148.0, -58.5, 62.0, 148.0
AFZ, ACZ = 48.0, 112.0
AW = g("BossArena_Shell", "M_CliffRock"); AF = g("BossArena_Shell", "M_Dirt"); AC = g("BossArena_Shell", "M_MineCeiling")
box((AX0, AY0, AFZ - 1), (AX1, AY1, AFZ), AF)
box((AX0, AY0, ACZ), (AX1, AY1, ACZ + 1), AC)
wall("x", AY0 - 1.2, AY0, AX0 - 1.2, AX1 + 1.2, AFZ - 1, ACZ + 1, [(BOSS_DOOR[0], BOSS_DOOR[1], FZ, 76.5)], AW)
wall("x", AY1, AY1 + 1.2, AX0 - 1.2, AX1 + 1.2, AFZ - 1, ACZ + 1, [], AW)
wall("y", AX0 - 1.2, AX0, AY0, AY1, AFZ - 1, ACZ + 1, [], AW)
wall("y", AX1, AX1 + 1.2, AY0, AY1, AFZ - 1, ACZ + 1, [], AW)
AT = g("BossArena_Timber", "M_Wood"); AR = g("BossArena_Rocks", "M_CliffRock")
# entry ledge where the tunnel opens high on the wall
box((-110, AY0, FZ - 1.0), (-94, AY0 + 9, FZ), AT)
for x in (-109, -95.5): box((x, AY0 + 7.5, AFZ), (x + 1.5, AY0 + 9, FZ - 1), AT)
for k in range(5):   # climb-back ledges
    xx = -118 if k % 2 == 0 else -114
    zz = AFZ + 3.5 + 3.4 * k
    box((xx - 2, AY0, zz - 0.4), (xx + 2, AY0 + 1.8, zz), AT)
# big pillars players can climb to get away from the boss
for (x, y) in [(-120, 92), (-86, 92), (-120, 118), (-86, 118)]:
    prism(AR, Vector((x, y, AFZ - 0.5)), 4.5, ACZ - AFZ + 1, 8, cap=False, top_cap=False)
    for k in range(3):
        boulder(AR, x + random.uniform(-6, 6), y + random.uniform(-6, 6), AFZ, random.uniform(1.5, 3.5))
for _ in range(10):
    boulder(AR, random.uniform(AX0 + 25, AX1 - 25), random.uniform(AY0 + 15, AY1 - 30), AFZ, random.uniform(1.5, 4))
# boss-only escape pens: thick iron bars from floor to ceiling, gaps too narrow for players
BARS = g("BossArena_BossOnlyBars", "M_Iron"); BLK = g("BossArena_BossOnlyBlockers", "M_BossOnlyBlocker")
def bar_fence(axis, c, a, b):
    s = a + 0.45
    while s < b - 0.2:
        if axis == "x": box((s - 0.18, c - 0.18, AFZ), (s + 0.18, c + 0.18, ACZ), BARS, skip=("top", "bottom"))
        else: box((c - 0.18, s - 0.18, AFZ), (c + 0.18, s + 0.18, ACZ), BARS, skip=("top", "bottom"))
        s += 0.85
    z = AFZ + 4
    while z < ACZ:
        if axis == "x": box((a, c - 0.25, z), (b, c + 0.25, z + 0.5), BARS)
        else: box((c - 0.25, a, z), (c + 0.25, b, z + 0.5), BARS)
        z += 8
    if axis == "x": box((a, c - 0.3, AFZ), (b, c + 0.3, ACZ), BLK)
    else: box((c - 0.3, a, AFZ), (c + 0.3, b, ACZ), BLK)
PENS = {"NW": (AX0, -126.0, 124.0, AY1), "NE": (-80.5, AX1, 124.0, AY1), "W": (AX0, -132.0, 84.0, 104.0)}
bar_fence("y", -126.0, 124.0, AY1); bar_fence("x", 124.0, AX0, -126.0)
bar_fence("y", -80.5, 124.0, AY1); bar_fence("x", 124.0, -80.5, AX1)
bar_fence("y", -132.0, 84.0, 104.0); bar_fence("x", 84.0, AX0, -132.0); bar_fence("x", 104.0, AX0, -132.0)
for name, (x0, x1, y0, y1) in PENS.items():
    empty(f"BossRetreat_{name}", ((x0 + x1) / 2, (y0 + y1) / 2, AFZ + 2), "CUBE", 5)
    for _ in range(3): boulder(AR, random.uniform(x0 + 3, x1 - 3), random.uniform(y0 + 3, y1 - 3), AFZ, random.uniform(2, 4))
empty("BossSpawn_Arena", (-103, 105, AFZ + 1), "ARROWS", 6)
for k, (x, y) in enumerate([(-103, 80), (-103, 130), (-135, 105), (-70, 105)]):
    light(f"Light_Arena_{k}", (x, y, ACZ - 10), (1.0, 0.25, 0.15), 30000, 60)
for _ in range(16):
    p = Vector((random.uniform(AX0 + 3, AX1 - 3), random.uniform(AY0 + 12, AY1 - 3), ACZ - 0.2))
    crystal_cluster(g("BossArena_Crystals", "M_CrystalRed"), p, random.uniform(1.5, 3.0), Vector((0, 0, -1)))

# ============================================================== GIANT CRYSTAL CAVE
tunnel("y", -62.0, Y0 - 0.8, CAVE_DOOR[0], CAVE_DOOR[1], FZ, 76.0)
KX0, KX1, KY0, KY1 = -148.0, -58.5, -148.0, -62.0
KFZ, KCZ = 44.0, 112.0
KW = g("CrystalCave_Shell", "M_CliffRock"); KF = g("CrystalCave_Shell", "M_Granite"); KC = g("CrystalCave_Shell", "M_MineCeiling")
box((KX0, KY0, KFZ - 1), (KX1, KY1, KFZ), KF)
box((KX0, KY0, KCZ), (KX1, KY1, KCZ + 1), KC)
wall("x", KY1, KY1 + 1.2, KX0 - 1.2, KX1 + 1.2, KFZ - 1, KCZ + 1, [(CAVE_DOOR[0], CAVE_DOOR[1], FZ, 76.0)], KW)
wall("x", KY0 - 1.2, KY0, KX0 - 1.2, KX1 + 1.2, KFZ - 1, KCZ + 1, [], KW)
wall("y", KX0 - 1.2, KX0, KY0, KY1, KFZ - 1, KCZ + 1, [], KW)
wall("y", KX1, KX1 + 1.2, KY0, KY1, KFZ - 1, KCZ + 1, [], KW)
KT = g("CrystalCave_Timber", "M_Wood")
box((-109, KY1 - 9, FZ - 1.0), (-93, KY1, FZ), KT)
for x in (-108, -94.5): box((x, KY1 - 9, KFZ), (x + 1.5, KY1 - 7.5, FZ - 1), KT)
for k in range(7):
    xx = -117 if k % 2 == 0 else -113
    zz = KFZ + 3.5 + 3.4 * k
    box((xx - 2, KY1 - 1.8, zz - 0.4), (xx + 2, KY1, zz), KT)
COLORS = ["Blue", "Red", "Green", "Purple"]
CRYS_POS = {"Blue": (-128, -82), "Red": (-79, -82), "Green": (-128, -128), "Purple": (-79, -128)}
LCOL = {"Blue": (0.3, 0.55, 1.0), "Red": (1.0, 0.2, 0.15), "Green": (0.3, 1.0, 0.4), "Purple": (0.7, 0.3, 1.0)}
GH = 30.0
for col in COLORS:
    x, y = CRYS_POS[col]; gg = g(f"GiantCrystal_{col}", f"M_Crystal{col}")
    prism(gg, Vector((x, y, KFZ - 0.5)), 6.0, GH, 6, r_top=4.0, cap=False)   # flat top to stand on
    for k in range(6):
        a = k * math.pi / 3 + 0.4; r = 7.5
        tilt = Matrix.Rotation(0.35, 4, "X")
        M = Matrix.Rotation(a + math.pi / 2, 4, "Z") @ tilt
        prism(gg, Vector((x + r * math.cos(a), y + r * math.sin(a), KFZ - 0.5)), random.uniform(1.2, 2.2),
              random.uniform(7, 15), 6, r_top=1.0, apex=1.8, M=M, cap=False)
    empty(f"BossSummon_{col}", (x, y, KFZ + GH + 0.5), "CONE", 3)
    light(f"Light_Cave_{col}", (x, y, KFZ + GH + 6), LCOL[col], 25000, 45)
# pedestal in the middle with the four crystal pictures facing their crystals
PX, PY = -103.5, -105.0
PD = g("CrystalCave_Pedestal", "M_StoneWall"); PG = g("CrystalCave_Pedestal", "M_Granite")
box((PX - 4, PY - 4, KFZ), (PX + 4, PY + 4, KFZ + 1.0), PD)
box((PX - 3, PY - 3, KFZ + 1.0), (PX + 3, PY + 3, KFZ + 1.6), PD)
box((PX - 1.4, PY - 1.4, KFZ + 1.6), (PX + 1.4, PY + 1.4, KFZ + 4.0), PG)
box((PX - 2.6, PY - 2.6, KFZ + 4.0), (PX + 2.6, PY + 2.6, KFZ + 4.5), PD)
for col in COLORS:
    x, y = CRYS_POS[col]; d = Vector((x - PX, y - PY)).normalized()
    yaw = math.atan2(d.x, -d.y)
    c = Vector((PX + d.x * 1.75, PY + d.y * 1.75, KFZ + 5.4))
    picture(g(f"UV01_Pedestal_Picture_{col}", f"M_Icon_Crystal{col}"), c, 1.8, 1.8, yaw, tilt=-0.45)
empty("CrystalCave_Pedestal", (PX, PY, KFZ + 5), "SPHERE", 2)
light("Light_Cave_Pedestal", (PX, PY, KFZ + 9), (0.9, 0.9, 1.0), 4000, 20)
CCs = {c: g("CrystalCave_Crystals", f"M_Crystal{c}") for c in COLORS}
for _ in range(45):
    col = random.choice(COLORS); where = random.random()
    if where < 0.4:
        p = Vector((random.uniform(KX0 + 3, KX1 - 3), random.uniform(KY0 + 3, KY1 - 12), KFZ))
        if (p.xy - Vector((PX, PY))).length < 8: continue
        crystal_cluster(CCs[col], p, random.uniform(1.0, 3.0))
    elif where < 0.7:
        p = Vector((random.uniform(KX0 + 3, KX1 - 3), random.uniform(KY0 + 3, KY1 - 3), KCZ - 0.2))
        crystal_cluster(CCs[col], p, random.uniform(1.5, 3.5), Vector((0, 0, -1)))
    else:
        side = random.choice(["W", "E", "S"]); z = random.uniform(KFZ + 3, KCZ - 6)
        if side == "W": p, up = Vector((KX0 + 0.4, random.uniform(KY0 + 3, KY1 - 3), z)), Vector((1, 0, 0.3))
        elif side == "E": p, up = Vector((KX1 - 0.4, random.uniform(KY0 + 3, KY1 - 3), z)), Vector((-1, 0, 0.3))
        else: p, up = Vector((random.uniform(KX0 + 3, KX1 - 3), KY0 + 0.4, z)), Vector((0, 1, 0.3))
        crystal_cluster(CCs[col], p, random.uniform(1.0, 2.5), up)

# ============================================================== OUTDOORS
TX, TY = 152.7, 161.2
CL = g("Outdoor_Cliffs", "M_CliffRock")
for (ax, sgn) in (("x", 1), ("y", 1), ("y", -1)):
    Lh = TY if ax == "x" else TX
    s = -Lh
    while s < Lh:
        ln = random.uniform(12, 18); dep = random.uniform(10, 18); hgt = random.uniform(24, 46); t = s + ln / 2
        if ax == "y" and t < MX1 + 4: s += ln * 0.8; continue
        if ax == "x": c = Vector((sgn * (TX - dep / 2 + 3), t, hgt / 2 - 6)); sz = (dep, ln, hgt)
        else: c = Vector((t, sgn * (TY - dep / 2 + 3), hgt / 2 - 6)); sz = (ln, dep, hgt)
        obox(c, sz, random.uniform(-0.12, 0.12), CL); s += ln * 0.8
def far_enough(x, y):
    if x < MX1 + 6: return False
    if -52 < x < 49 and -45 < y < 45: return False
    if math.hypot(x - TC.x, y - TC.y) < 16: return False
    if abs(x) > TX - 22 or abs(y) > TY - 22: return False
    return True
BK = g("Outdoor_Trees", "M_Wood"); ND = g("Outdoor_Trees", "M_SnowGrass")
placed = tries = 0
while placed < 60 and tries < 4000:
    tries += 1; x, y = random.uniform(-TX, TX), random.uniform(-TY, TY)
    if not far_enough(x, y): continue
    gz = ground(x, y); H = random.uniform(10, 18)
    prism(BK, Vector((x, y, gz - 0.5)), 0.55, H * 0.35, 6, r_top=0.45)
    for t in range(3): prism(ND, Vector((x, y, gz + H * (0.25 + 0.22 * t))), H * (0.32 - 0.07 * t), H * 0.38, 8, r_top=0)
    placed += 1
BO = g("Outdoor_Boulders", "M_CliffRock")
for _ in range(26):
    for _t in range(200):
        x, y = random.uniform(-TX, TX), random.uniform(-TY, TY)
        if far_enough(x, y): break
    boulder(BO, x, y, ground(x, y), random.uniform(2, 6))
for k, (x, y) in enumerate([(30, 110), (95, 90), (60, -100)]):
    empty(f"MonsterSpawn_Forest_{k}", (x, y, ground(x, y) + 1), "ARROWS", 3)
empty("MonsterSpawn_ShaftBottom", (-1, 1, ground(-1, 1) + 1), "ARROWS", 3)

# ============================================================== build objects
coll = bpy.data.collections.new("MapV3"); scene.collection.children.link(coll)
by_obj = {}
for (oname, mname), gg in GEO.items():
    if gg.f: by_obj.setdefault(oname, []).append((mname, gg))
for oname, parts in by_obj.items():
    verts, faces, mats, fm = [], [], [], []
    for mi, (mname, gg) in enumerate(parts):
        off = len(verts); verts += gg.v
        for f in gg.f: faces.append(tuple(i + off for i in f)); fm.append(mi)
        mats.append(MATS[mname])
    name = oname.replace("UV01_", "")
    me = bpy.data.meshes.new(name); me.from_pydata(verts, [], faces)
    for m in mats: me.materials.append(m)
    me.polygons.foreach_set("material_index", fm); me.update()
    ob = bpy.data.objects.new(name, me); coll.objects.link(ob)
    if oname.startswith("UV01_"):
        me.uv_layers.new(name="UVMap")
        for li, l in enumerate(me.uv_layers.active.data): l.uv = [(0, 0), (1, 0), (1, 1), (0, 1)][li % 4]
    else:
        bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0001); bm.to_mesh(me); bm.free()
        world_uvs(ob)
mk = bpy.data.collections.new("Markers"); scene.collection.children.link(mk)
for name, loc, kind, size, rot in EMPTIES:
    e = bpy.data.objects.new(name, None); e.empty_display_type = kind; e.empty_display_size = size
    e.location = loc; e.rotation_euler = rot; mk.objects.link(e)
for name, loc, col, en, rad in LIGHTS:
    ld = bpy.data.lights.new(name, "POINT"); ld.color = col; ld.energy = en; ld.shadow_soft_size = 0.5
    ld.use_custom_distance = True; ld.cutoff_distance = rad
    lo = bpy.data.objects.new(name, ld); lo.location = loc; mk.objects.link(lo)

# connectivity check of each maze level from the lobby entrance
for L, oe in MAZES.items():
    adj = {}
    for a, b in oe: adj.setdefault(a, []).append(b); adj.setdefault(b, []).append(a)
    start = ENTRY_CELL; seen = {start}; st = [start]
    while st:
        c = st.pop()
        for n in adj.get(c, []):
            if n not in seen: seen.add(n); st.append(n)
    dead = sum(1 for i in range(NX) for j in range(NY) if len(adj.get((i, j), [])) < 2)
    print(f"CONNECT {L}: {len(seen)}/{NX * NY} cells reachable, dead ends={dead}")
print("ENTRY", ENTRY_CELL, "boss door cells", cell_of(-102, 55), "cave door cell", cell_of(-101.5, -55))
tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in scene.objects if o.type == "MESH")
print("STATS meshes=%d tris=%d empties=%d lights=%d" % (sum(o.type == "MESH" for o in scene.objects), tris, len(EMPTIES), len(LIGHTS)))
for o in sorted(scene.objects, key=lambda o: o.name):
    if o.type == "MESH": print("  ", o.name, sum(len(p.vertices) - 2 for p in o.data.polygons))
for img in bpy.data.images:
    if img.filepath and os.path.exists(bpy.path.abspath(img.filepath)) and not img.packed_file: img.pack()
bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND, compress=True)
bpy.ops.export_scene.fbx(filepath=OUT_FBX, use_selection=False, object_types={"MESH", "EMPTY", "LIGHT"},
                         apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
                         bake_space_transform=True, mesh_smooth_type="FACE", path_mode="STRIP", embed_textures=False)
print("DONE")
