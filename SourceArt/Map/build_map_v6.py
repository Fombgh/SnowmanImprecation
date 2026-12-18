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
MINE_GAP = (-3.0, 3.0)                          # y-range of the hole to the mines in the west wall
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
wall("y", -47.0, LX0, LY0, LY1, 67.5, 104.6, [], OUT)
# warm wood paneling inside, up to the cozy ceiling
wall("x", LY1 - 0.25, LY1, LX0, LX1, FZ, CZ, gaps(n_win), PAN)
wall("x", LY0, LY0 + 0.25, LX0, LX1, FZ, CZ, gaps(s_win), PAN)
wall("y", LX1 - 0.25, LX1, LY0, LY1, FZ, CZ, gaps(e_win) + [EAST_DOOR], PAN)
wall("y", LX0, LX0 + 0.25, LY0, LY1, FZ, CZ, [], PAN)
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

# ============================================================== THE MINES v4: branching tunnel network
CLF = "M_CliffRock"
def hexa(axis, s0, s1, c0, c1, zb0, zb1, zt0, zt1, mats, skip=()):
    P = (lambda s, c, z: (s, c, z)) if axis == "x" else (lambda s, c, z: (c, s, z))
    C = [P(s0, c0, zb0), P(s1, c0, zb1), P(s1, c1, zb1), P(s0, c1, zb0),
         P(s0, c0, zt0), P(s1, c0, zt1), P(s1, c1, zt1), P(s0, c1, zt0)]
    F = {"bottom": [0, 3, 2, 1], "top": [4, 5, 6, 7], "c-": [0, 1, 5, 4], "c+": [3, 7, 6, 2], "s-": [0, 4, 7, 3], "s+": [1, 2, 6, 5]}
    for k, idx in F.items():
        if k in skip: continue
        if axis == "y": idx = list(reversed(idx))
        poly(g(mats["obj"], mats.get(k, mats["default"])), [C[i] for i in idx])

TW, TH, WT = 3.0, 7.0, 0.6
TW_DEF, TH_DEF = TW, TH        # tunnel half-width, height, wall thickness
CH, HC = 5.0, 9.0                 # chamber half-size, chamber height
MOUTH_X = 128.0
F0 = ground(MOUTH_X, 0.0) + 0.1
# the snow must not poke up through the entrance tunnel's floor: two surfaces that close together trap hands
for v in terrain.data.vertices:
    if 120.0 <= v.co.x <= 162.0 and abs(v.co.y) <= 7.0 and v.co.z > F0 - 0.35: v.co.z = F0 - 0.35
terrain.data.update()
GX = lambda i: 236.0 + 22.0 * i
GY = lambda j: -44.0 + 22.0 * j
HREL = {4: [2, 4, 6, 3], 3: [1, 3, 2, -1], 2: [0, -2, -4, -2], 1: [-1, -4, -7, -5], 0: [-2, -5, -8, -6]}
NODES = {}
for j in range(5):
    for i in range(4):
        NODES[("L", i, j)] = (GX(i), GY(j), F0 + 8.0 + HREL[j][i])
UP = [(1, 1), (2, 1), (1, 2), (2, 2), (1, 3), (2, 3)]
for i, j in UP:
    x, y, z = NODES[("L", i, j)]; NODES[("U", i, j)] = (x, y, z + 15.0)
SHAFTS = [(1, 1), (2, 3)]
rnd = random.Random(7)
# lower layer: random spanning tree over neighbouring chambers + extra loops
cand = []
for j in range(5):
    for i in range(4):
        for di, dj in ((1, 0), (0, 1)):
            if i + di < 4 and j + dj < 5: cand.append((("L", i, j), ("L", i + di, j + dj)))
rnd.shuffle(cand)
parent = {n: n for n in NODES}
def find(a):
    while parent[a] != a: parent[a] = parent[parent[a]]; a = parent[a]
    return a
EDGES = []
for a, b in cand:
    if find(a) != find(b): parent[find(a)] = find(b); EDGES.append((a, b))
rest = [e for e in cand if e not in EDGES]
EDGES += rest[:5]
# upper layer: a loop of 6 chambers
for a, b in [((1, 1), (2, 1)), ((1, 1), (1, 2)), ((2, 1), (2, 2)), ((1, 2), (1, 3)), ((2, 2), (2, 3)), ((1, 3), (2, 3))]:
    EDGES.append((("U",) + a, ("U",) + b))
deg = {n: 0 for n in NODES}
for a, b in EDGES: deg[a] += 1; deg[b] += 1
ENTRY, BOSSN, CAVEN = ("L", 0, 2), ("L", 2, 4), ("L", 2, 0)
deg[ENTRY] += 1; deg[BOSSN] += 1; deg[CAVEN] += 1
for i, j in SHAFTS: deg[("L", i, j)] += 1; deg[("U", i, j)] += 1
OPEN = {n: set() for n in NODES}
for a, b in EDGES:
    (ax, ay, _), (bx, by, _) = NODES[a], NODES[b]
    if abs(ax - bx) > 1: OPEN[a].add("+x" if bx > ax else "-x"); OPEN[b].add("+x" if ax > bx else "-x")
    else: OPEN[a].add("+y" if by > ay else "-y"); OPEN[b].add("+y" if ay > by else "-y")
OPEN[ENTRY].add("-x"); OPEN[BOSSN].add("+y"); OPEN[CAVEN].add("-y")

def tunnel_piece(axis, sA, sB, c, fA, fB, name="Mines_Tunnels", tw=None, th=None, rails=True):
    """Square tube from s=sA (floor fA) to s=sB (floor fB), centred on cross coord c."""
    TW = tw or TW_DEF; TH = th or TH_DEF
    if sA > sB: sA, sB, fA, fB = sB, sA, fB, fA
    c0, c1 = c - TW, c + TW
    hexa(axis, sA, sB, c0 - WT, c1 + WT, fA - WT, fB - WT, fA, fB, {"obj": name, "default": CLF, "top": "M_Dirt"}, skip=("s-", "s+"))
    hexa(axis, sA, sB, c0 - WT, c1 + WT, fA + TH, fB + TH, fA + TH + WT, fB + TH + WT, {"obj": name, "default": CLF, "bottom": "M_MineCeiling"}, skip=("s-", "s+"))
    hexa(axis, sA, sB, c0 - WT, c0, fA, fB, fA + TH, fB + TH, {"obj": name, "default": CLF, "c+": "M_StoneWall"}, skip=("s-", "s+"))
    hexa(axis, sA, sB, c1, c1 + WT, fA, fB, fA + TH, fB + TH, {"obj": name, "default": CLF, "c-": "M_StoneWall"}, skip=("s-", "s+"))
    for r in ((-1.2, 1.2) if rails else ()):  # mine-cart rails
        hexa(axis, sA, sB, c + r - 0.1, c + r + 0.1, fA, fB, fA + 0.18, fB + 0.18, {"obj": name, "default": "M_Iron"}, skip=("s-", "s+", "bottom"))
    L = sB - sA; n = int(L // 3)
    for k in range(1, n + 1):
        s = sA + k * L / (n + 1); f = fA + (fB - fA) * (s - sA) / L
        if axis == "x":
            box((s - 0.25, c0, f), (s + 0.25, c0 + 0.45, f + TH), g(name, "M_Wood"), skip=("top", "bottom"))
            box((s - 0.25, c1 - 0.45, f), (s + 0.25, c1, f + TH), g(name, "M_Wood"), skip=("top", "bottom"))
            box((s - 0.25, c0, f + TH - 0.6), (s + 0.25, c1, f + TH), g(name, "M_Wood"), skip=("top",))
            box((s - 0.6, c - 1.6, f - 0.02), (s + 0.6, c + 1.6, f + 0.1), g(name, "M_Wood"), skip=("bottom",))
        else:
            box((c0, s - 0.25, f), (c0 + 0.45, s + 0.25, f + TH), g(name, "M_Wood"), skip=("top", "bottom"))
            box((c1 - 0.45, s - 0.25, f), (c1, s + 0.25, f + TH), g(name, "M_Wood"), skip=("top", "bottom"))
            box((c0, s - 0.25, f + TH - 0.6), (c1, s + 0.25, f + TH), g(name, "M_Wood"), skip=("top",))
            box((c - 1.6, s - 0.6, f - 0.02), (c + 1.6, s + 0.6, f + 0.1), g(name, "M_Wood"), skip=("bottom",))

for a, b in EDGES:
    (ax, ay, af), (bx, by, bf) = NODES[a], NODES[b]
    if abs(ax - bx) > 1:
        sa, sb = (ax + CH, bx - CH) if bx > ax else (ax - CH, bx + CH)
        tunnel_piece("x", sa, sb, ay, af, bf)
    else:
        sa, sb = (ay + CH, by - CH) if by > ay else (ay - CH, by + CH)
        tunnel_piece("y", sa, sb, ax, af, bf)
ex, ey, ef = NODES[ENTRY]
tunnel_piece("x", MOUTH_X, 161.0, ey, F0, F0)
tunnel_piece("x", 210.0, ex - CH, ey, F0, ef)
# ============================================================== THE DROP (hub cavern) + 3 DEEP LEVELS
# Sized for the Broodpincer spider (5.2 m tall, 6.4 m leg span): tunnels 12 m wide x 9 m tall, rooms 20 x 20 x 14 m.
drnd = random.Random(4242)
HX0, HX1, HY0, HY1, HH = 161.0, 210.0, -28.0, 28.0, 22.0
DTW, DTH, DCH, DHC = 6.0, 9.0, 10.0, 14.0
DSX = lambda i: 172.0 + 36.0 * i
DSY = lambda j: -48.0 + 32.0 * j
LEVEL_F = {1: F0 - 22.0, 2: F0 - 44.0, 3: F0 - 66.0}
DROPS = {0: (0, 1), 1: (3, 2), 2: (0, 3)}          # hole in level k's floor -> level k+1 node below (k=0 is the hub)
HOLE = 4.0
DN = {}
for k in (1, 2, 3):
    for i in range(4):
        for j in range(4):
            fixed = DROPS[k - 1] == (i, j) or DROPS.get(k) == (i, j)
            DN[(k, i, j)] = (DSX(i), DSY(j), LEVEL_F[k] + (0.0 if fixed else drnd.uniform(-1.8, 1.8)))
DE = []
for k in (1, 2, 3):
    cand = [((k, i, j), (k, i + di, j + dj)) for i in range(4) for j in range(4) for di, dj in ((1, 0), (0, 1)) if i + di < 4 and j + dj < 5 - 1 and j + dj < 4]
    drnd.shuffle(cand)
    par = {n: n for n in DN if n[0] == k}
    def fnd(a):
        while par[a] != a: par[a] = par[par[a]]; a = par[a]
        return a
    tree = []
    for a, b in cand:
        if fnd(a) != fnd(b): par[fnd(a)] = fnd(b); tree.append((a, b))
    DE += tree + [e for e in cand if e not in tree][:4]      # 4 extra loops per level so you can circle round the spider
DOPEN = {n: set() for n in DN}
for a, b in DE:
    (ax, ay, _), (bx, by, _) = DN[a], DN[b]
    if abs(ax - bx) > 1: DOPEN[a].add("+x" if bx > ax else "-x"); DOPEN[b].add("+x" if ax > bx else "-x")
    else: DOPEN[a].add("+y" if by > ay else "-y"); DOPEN[b].add("+y" if ay > by else "-y")
ddeg = {n: len(DOPEN[n]) for n in DN}

def slab_with_hole(gname, x0, x1, y0, y1, z0, z1, hole, top, bottom):
    if hole is None:
        box((x0, y0, z0), (x1, y1, z1), g(gname, CLF), top=g(gname, top), bottom=g(gname, bottom)); return
    hx, hy = hole
    for mn, mx in [((x0, y0), (x1, hy - HOLE)), ((x0, hy + HOLE), (x1, y1)), ((x0, hy - HOLE), (hx - HOLE, hy + HOLE)), ((hx + HOLE, hy - HOLE), (x1, hy + HOLE))]:
        box((mn[0], mn[1], z0), (mx[0], mx[1], z1), g(gname, CLF), top=g(gname, top), bottom=g(gname, bottom))

def room_walls(gname, x0, x1, y0, y1, f, h, gaps_by_side):
    W = g(gname, CLF); V = g(gname, "M_StoneWall")
    for side, gp in gaps_by_side.items():
        if side == "+x": wall("y", x1, x1 + 0.05, y0, y1, f, f + h, gp, V); wall("y", x1 + 0.05, x1 + WT, y0 - WT, y1 + WT, f, f + h, gp, W)
        if side == "-x": wall("y", x0 - 0.05, x0, y0, y1, f, f + h, gp, V); wall("y", x0 - WT, x0 - 0.05, y0 - WT, y1 + WT, f, f + h, gp, W)
        if side == "+y": wall("x", y1, y1 + 0.05, x0, x1, f, f + h, gp, V); wall("x", y1 + 0.05, y1 + WT, x0, x1, f, f + h, gp, W)
        if side == "-y": wall("x", y0 - 0.05, y0, x0, x1, f, f + h, gp, V); wall("x", y0 - WT, y0 - 0.05, x0, x1, f, f + h, gp, W)

def drop_shaft(gname, x, y, z_low_ceiling_top, z_up_floor_bottom):
    if z_up_floor_bottom - z_low_ceiling_top < 0.05: return
    S = g(gname, CLF); V = g(gname, "M_StoneWall")
    a, b = z_low_ceiling_top, z_up_floor_bottom
    wall("x", y - HOLE - WT, y - HOLE, x - HOLE - WT, x + HOLE + WT, a, b, [], S, )
    wall("x", y + HOLE, y + HOLE + WT, x - HOLE - WT, x + HOLE + WT, a, b, [], S)
    wall("y", x - HOLE - WT, x - HOLE, y - HOLE, y + HOLE, a, b, [], S)
    wall("y", x + HOLE, x + HOLE + WT, y - HOLE, y + HOLE, a, b, [], S)

def climb_ladder(gname, x, y, z0, z1):
    """Ladder on the -x edge of a drop hole: jump down beside it, climb back up it."""
    LD = g(gname, "M_Wood")
    lx = x - HOLE + 0.6
    for yy in (y - 1.4, y + 1.4): box((lx - 0.2, yy - 0.2, z0), (lx + 0.2, yy + 0.2, z1 + 1.6), LD)
    z = z0 + 1.0
    while z < z1 + 1.2: box((lx - 0.15, y - 1.4, z), (lx + 0.15, y + 1.4, z + 0.28), LD); z += 1.3

ORE_N = 0
def ore_spot(L, x, y, z, normal, tag):
    global ORE_N
    empty(f"OreSpawn_L{L}_{tag}_{ORE_N:03d}", (x, y, z), "SPHERE", 0.6); ORE_N += 1
    # a dark rock bump marks the spot; ores can replace or sit on it later
    boulder(g(f"MinesDeep_L{L}_OreVeins", "M_MineCeiling"), x - normal.x * 0.3, y - normal.y * 0.3, z - 0.4 if normal.z == 0 else z - 0.5, drnd.uniform(0.5, 0.8))

# ------------------------------------------------ the hub cavern ("The Drop")
HG = "Mines_TheDrop"
hx_, hy_ = DSX(DROPS[0][0]), DSY(DROPS[0][1])
slab_with_hole(HG, HX0 - WT, HX1 + WT, HY0 - WT, HY1 + WT, HF - WT if False else F0 - WT, F0, (hx_, hy_), "M_Dirt", CLF)
box((HX0 - WT, HY0 - WT, F0 + HH), (HX1 + WT, HY1 + WT, F0 + HH + 1.5), g(HG, CLF), bottom=g(HG, "M_MineCeiling"))
room_walls(HG, HX0, HX1, HY0, HY1, F0, HH, {"-x": [(ey - TW, ey + TW, F0, F0 + TH)], "+x": [(ey - TW, ey + TW, F0, F0 + TH)], "-y": [], "+y": []})
HT = g(HG, "M_Wood")
# head-frame (winch gantry) over the pit, plank rim, a few rail posts, warning boards
for dx in (-HOLE - 0.6, HOLE + 0.2):
    box((hx_ + dx, hy_ - 0.2, F0), (hx_ + dx + 0.4, hy_ + 0.2, F0 + 9), HT)
box((hx_ - HOLE - 0.8, hy_ - 0.3, F0 + 9), (hx_ + HOLE + 0.8, hy_ + 0.3, F0 + 9.6), HT)
prism(g(HG, "M_Iron"), Vector((hx_ + 1.0, hy_, F0 + 8.2)), 0.6, 0.8, 8)
box((hx_ + 0.95, hy_ - 0.03, F0 + 2.0), (hx_ + 1.05, hy_ + 0.03, F0 + 8.2), g(HG, "M_Iron"))
box((hx_ + 0.3, hy_ - 0.7, F0 + 1.2), (hx_ + 1.7, hy_ + 0.7, F0 + 2.0), HT)   # hanging bucket
for (ax, c, a, b) in [("x", hy_ + HOLE + 0.3, hx_ - HOLE, hx_ + HOLE), ("y", hx_ + HOLE + 0.3, hy_ - HOLE, hy_ + HOLE)]:
    s = a
    while s <= b + 0.01:
        if ax == "x": box((s - 0.15, c - 0.15, F0), (s + 0.15, c + 0.15, F0 + 1.4), HT)
        else: box((c - 0.15, s - 0.15, F0), (c + 0.15, s + 0.15, F0 + 1.4), HT)
        s += 2.0
    if ax == "x": box((a, c - 0.15, F0 + 1.2), (b, c + 0.15, F0 + 1.45), HT)
    else: box((c - 0.15, a, F0 + 1.2), (c + 0.15, b, F0 + 1.45), HT)
box((hx_ + HOLE + 1.2, hy_ + HOLE + 1.2, F0), (hx_ + HOLE + 1.5, hy_ + HOLE + 1.5, F0 + 3), HT)
box((hx_ + HOLE + 0.4, hy_ + HOLE + 1.15, F0 + 2.0), (hx_ + HOLE + 2.6, hy_ + HOLE + 1.2, F0 + 3.0), g(HG, "M_CrystalRed"))  # red warning board
for _ in range(6): obox(Vector((drnd.uniform(195, 207), drnd.uniform(14, 25), F0 + 0.9)), (1.8, 1.8, 1.8), drnd.uniform(0, 1.5), HT)
for p in [(200, -22), (165, 22), (206, 8)]:
    crystal_cluster(g(HG, "M_CrystalBlue"), Vector((p[0], p[1], F0)), drnd.uniform(1.0, 1.8))
for p in [(HX0 + 0.4, -12), (HX1 - 0.4, 14)]:
    box((p[0] - 0.3, p[1] - 0.3, F0 + 5), (p[0] + 0.3, p[1] + 0.3, F0 + 5.8), g(HG, "M_LampGlow"))
light("Light_TheDrop", (185, 0, F0 + 14), (1.0, 0.7, 0.4), 6000, 40)
empty("TheDrop_Hub", (185, 0, F0 + 1), "CUBE", 3)

# ------------------------------------------------ deep chambers
DEEP_KINDS = ["OrePocket", "Nest", "Collapsed", "Flooded", "Camp"]
dk = 0
for n, (x, y, f) in DN.items():
    k, i, j = n; GN = f"MinesDeep_L{k}_Rooms"
    floor_hole = (x, y) if DROPS.get(k) == (i, j) else None
    ceil_hole = (x, y) if DROPS[k - 1] == (i, j) else None
    slab_with_hole(GN, x - DCH - WT, x + DCH + WT, y - DCH - WT, y + DCH + WT, f - WT, f, floor_hole, "M_Dirt" if k < 3 else "M_Granite", CLF)
    slab_with_hole(GN, x - DCH - WT, x + DCH + WT, y - DCH - WT, y + DCH + WT, f + DHC, f + DHC + WT, ceil_hole, CLF, "M_MineCeiling")
    gp = {}
    for side in ("+x", "-x", "+y", "-y"):
        c = y if side[1] == "x" else x
        gp[side] = [(c - DTW, c + DTW, f, f + DTH)] if side in DOPEN[n] else []
    room_walls(GN, x - DCH, x + DCH, y - DCH, y + DCH, f, DHC, gp)
    T = g(GN, "M_Wood")
    for dx in (-DCH + 0.4, DCH - 0.4):
        for dy in (-DCH + 0.4, DCH - 0.4):
            box((x + dx - 0.4, y + dy - 0.4, f), (x + dx + 0.4, y + dy + 0.4, f + DHC), T, skip=("top", "bottom"))
    empty(f"Patrol_Deep{k}_{i}{j}", (x, y, f + 1), "SPHERE", 0.5)
    # ore spots on the wall corners (the middle of each wall may be a tunnel)
    nore = 8 if ddeg[n] == 1 else 2 + k
    for _ in range(nore):
        side = drnd.choice(["+x", "-x", "+y", "-y"]); s = drnd.choice([-1, 1]) * drnd.uniform(DTW + 1.0, DCH - 1.2)
        z = f + drnd.uniform(0.6, 4.5)
        if side == "+x": ore_spot(k, x + DCH, y + s, z, Vector((-1, 0, 0)), f"{i}{j}")
        if side == "-x": ore_spot(k, x - DCH, y + s, z, Vector((1, 0, 0)), f"{i}{j}")
        if side == "+y": ore_spot(k, x + s, y + DCH, z, Vector((0, -1, 0)), f"{i}{j}")
        if side == "-y": ore_spot(k, x + s, y - DCH, z, Vector((0, 1, 0)), f"{i}{j}")
    kind = None
    if ddeg[n] == 1 and not floor_hole and not ceil_hole: kind = DEEP_KINDS[dk % len(DEEP_KINDS)]; dk += 1
    if kind == "Nest":
        for _ in range(5): boulder(g(GN, "M_Dirt"), x + drnd.uniform(-6, 6), y + drnd.uniform(-6, 6), f, drnd.uniform(0.8, 1.6))
        for _ in range(6):   # web strands corner to corner
            a = Vector((x + drnd.choice([-1, 1]) * (DCH - 0.5), y + drnd.uniform(-DCH, DCH), f + drnd.uniform(6, DHC - 0.5)))
            b = Vector((x + drnd.uniform(-DCH, DCH), y + drnd.choice([-1, 1]) * (DCH - 0.5), f + drnd.uniform(4, DHC - 0.5)))
            d = b - a; obox((a + b) / 2, (0.08, d.length, 0.08), math.atan2(-d.x, d.y), g(GN, "M_Glass"), pitch=math.asin(max(-1, min(1, d.z / d.length))))
        empty(f"Nest_Deep{k}_{i}{j}", (x, y, f + 1), "ARROWS", 3)
    if kind == "Collapsed":
        for _ in range(7): boulder(g(GN, CLF), x + drnd.uniform(-7, 7), y + drnd.uniform(-7, 7), f, drnd.uniform(1.0, 3.0))
    if kind == "Flooded":
        box((x - DCH + 1, y - DCH + 1, f + 0.01), (x + DCH - 1, y + DCH - 1, f + 0.4), g(GN, "M_Glass"))
    if kind == "Camp":
        for _ in range(4): obox(Vector((x + drnd.uniform(-6, 6), y + drnd.uniform(-6, 6), f + 0.9)), (1.8, 1.8, 1.8), drnd.uniform(0, 1.5), T)
        box((x - 0.3, y - 0.3, f), (x + 0.3, y + 0.3, f + 0.5), g(GN, "M_Fire"))
        light(f"Light_Deep{k}_Camp", (x, y, f + 2), (1.0, 0.5, 0.2), 900, 14)
    if kind == "OrePocket":
        empty(f"OrePocket_Deep{k}_{i}{j}", (x, y, f + 1), "CUBE", 4)
    if drnd.random() < 0.45 or kind == "OrePocket":
        col = drnd.choice(["M_CrystalBlue", "M_CrystalPurple", "M_CrystalGreen"] + (["M_CrystalRed"] if k == 3 else []))
        for _ in range(2): crystal_cluster(g(f"MinesDeep_L{k}_Crystals", col), Vector((x + drnd.choice([-1, 1]) * (DCH - 1.5), y + drnd.choice([-1, 1]) * (DCH - 1.5), f)), drnd.uniform(0.8, 1.6))

for a, b in DE:
    (ax, ay, af), (bx, by, bf) = DN[a], DN[b]; k = a[0]
    nm = f"MinesDeep_L{k}_Tunnels"
    if abs(ax - bx) > 1:
        sa, sb = (ax + DCH, bx - DCH) if bx > ax else (ax - DCH, bx + DCH)
        tunnel_piece("x", sa, sb, ay, af, bf, name=nm, tw=DTW, th=DTH, rails=(k == 1))
    else:
        sa, sb = (ay + DCH, by - DCH) if by > ay else (ay - DCH, by + DCH)
        tunnel_piece("y", sa, sb, ax, af, bf, name=nm, tw=DTW, th=DTH, rails=(k == 1))

# drop shafts + climb-back ladders
for k in (0, 1, 2):
    i, j = DROPS[k]; x, y = DSX(i), DSY(j)
    f_up = F0 if k == 0 else DN[(k, i, j)][2]
    f_low = DN[(k + 1, i, j)][2]
    drop_shaft(f"MinesDeep_DropShafts", x, y, f_low + DHC + WT, f_up - WT)
    climb_ladder("MinesDeep_DropShafts", x, y, f_low, f_up)
    empty(f"DropShaft_{k}_to_{k + 1}", (x, y, f_low + 1), "CUBE", HOLE)
    for dx, dy in ((-DCH + 1.0, DCH - 1.0), (DCH - 1.0, -DCH + 1.0)):
        box((x + dx - 0.3, y + dy - 0.3, f_low + DHC - 2.8), (x + dx + 0.3, y + dy + 0.3, f_low + DHC - 2.2), g("MinesDeep_DropShafts", "M_LampGlow"))
    light(f"Light_Deep{k + 1}_Landing", (x + 3, y, f_low + 6), (1.0, 0.7, 0.4), 1500, 18)
# monster spawns (names sort after nothing else in the mines, so the scene builder puts Hoarclaw on A)
empty("MonsterSpawn_Mines_A_Deep1", (DSX(2), DSY(1), DN[(1, 2, 1)][2] + 1), "ARROWS", 3)
# Broodpincer spider: one spawn on each deep level, none on the upper mines
for k_, (i_, j_) in {1: (2, 3), 2: (2, 2), 3: (3, 0)}.items():
    empty(f"SpiderSpawn_Deep{k_}", (DSX(i_), DSY(j_), DN[(k_, i_, j_)][2] + 0.5), "ARROWS", 3)
empty("DeepSpawn_L3", (DSX(3), DSY(0), DN[(3, 3, 0)][2] + 1), "ARROWS", 3)

# rock under the whole network (it sits outside the playable snowfield)
box((226.0, -58.0, F0 - 3), (312.0, 58.0, F0 - 0.7), g("Mines_Bedrock", CLF), top=g("Mines_Bedrock", "M_SnowGrass"))
# the entrance: a rock portal cut into the cliff wall, big timber frame, lanterns
PR = g("Mines_Entrance", CLF); PT = g("Mines_Entrance", "M_Wood")
box((MOUTH_X + 4, -34.0, F0 - 6), (160.4, -TW - WT, F0 + 40), PR)
box((MOUTH_X + 4, TW + WT, F0 - 6), (160.4, 34.0, F0 + 40), PR)
box((MOUTH_X + 4, -TW - WT, F0 + TH + WT), (160.4, TW + WT, F0 + 40), PR)
for _ in range(10): boulder(PR, MOUTH_X + random.uniform(2, 8), random.choice([-1, 1]) * random.uniform(5, 13), F0 + random.uniform(-1, 20), random.uniform(1.5, 4))
X_ = MOUTH_X - 0.2
for yy in (-TW - WT - 0.6, TW + WT - 0.2):
    box((X_, yy, F0 - 0.5), (X_ + 0.8, yy + 0.8, F0 + TH + 1.4), PT)
box((X_ - 0.1, -TW - WT - 1.2, F0 + TH + 0.6), (X_ + 0.9, TW + WT + 1.2, F0 + TH + 1.6), PT)
box((X_ - 0.3, -2.6, F0 + TH + 1.6), (X_ + 0.1, 2.6, F0 + TH + 3.0), PT)   # sign board over the entrance
for yy in (-TW - WT - 1.1, TW + WT + 1.1):
    box((X_ - 0.6, yy - 0.3, F0 + 4.2), (X_ - 0.0, yy + 0.3, F0 + 5.0), g("Mines_Entrance", "M_LampGlow"))
crystal_cluster(g("Mines_Entrance", "M_CrystalBlue"), Vector((X_ - 1.0, -TW - 2.5, F0)), 0.8)
light("Light_Mines_Entrance", (X_ - 3, 0, F0 + 5), (1.0, 0.7, 0.4), 800, 16)
empty("Mines_Entrance", (X_ - 2, 0, F0 + 1), "SINGLE_ARROW", 3)

def chamber(node):
    x, y, f = NODES[node]; op = OPEN[node]
    W = g("Mines_Chambers", CLF); V = g("Mines_Chambers", "M_StoneWall")
    holes = []
    is_shaft_low = node[0] == "L" and (node[1], node[2]) in SHAFTS
    is_shaft_up = node[0] == "U" and (node[1], node[2]) in SHAFTS
    def slab(z0, z1, top, bottom, hole):
        if not hole: box((x - CH - WT, y - CH - WT, z0), (x + CH + WT, y + CH + WT, z1), g("Mines_Chambers", CLF), top=g("Mines_Chambers", top), bottom=g("Mines_Chambers", bottom))
        else:
            for mn, mx in [((x - CH - WT, y - CH - WT), (x + CH + WT, y - 2)), ((x - CH - WT, y + 2), (x + CH + WT, y + CH + WT)),
                           ((x - CH - WT, y - 2), (x - 2, y + 2)), ((x + 2, y - 2), (x + CH + WT, y + 2))]:
                box((mn[0], mn[1], z0), (mx[0], mx[1], z1), g("Mines_Chambers", CLF), top=g("Mines_Chambers", top), bottom=g("Mines_Chambers", bottom))
    slab(f - WT, f, "M_Dirt", CLF, is_shaft_up)
    slab(f + HC, f + HC + WT, CLF, "M_MineCeiling", is_shaft_low)
    for side in ("+x", "-x", "+y", "-y"):
        gp = [(( y if side[1] == "x" else x) - TW, (y if side[1] == "x" else x) + TW, f, f + TH)] if side in op else []
        if side == "+x":
            wall("y", x + CH, x + CH + 0.05, y - CH, y + CH, f, f + HC, gp, V); wall("y", x + CH + 0.05, x + CH + WT, y - CH - WT, y + CH + WT, f, f + HC, gp, W)
        if side == "-x":
            wall("y", x - CH - 0.05, x - CH, y - CH, y + CH, f, f + HC, gp, V); wall("y", x - CH - WT, x - CH - 0.05, y - CH - WT, y + CH + WT, f, f + HC, gp, W)
        if side == "+y":
            wall("x", y + CH, y + CH + 0.05, x - CH, x + CH, f, f + HC, gp, V); wall("x", y + CH + 0.05, y + CH + WT, x - CH, x + CH, f, f + HC, gp, W)
        if side == "-y":
            wall("x", y - CH - 0.05, y - CH, x - CH, x + CH, f, f + HC, gp, V); wall("x", y - CH - WT, y - CH - 0.05, x - CH, x + CH, f, f + HC, gp, W)
    T = g("Mines_Chambers", "M_Wood")
    for dx in (-CH + 0.3, CH - 0.3):
        for dy in (-CH + 0.3, CH - 0.3):
            box((x + dx - 0.3, y + dy - 0.3, f), (x + dx + 0.3, y + dy + 0.3, f + HC), T, skip=("top", "bottom"))
    box((x - CH, y - 0.3, f + HC - 0.7), (x + CH, y + 0.3, f + HC), T, skip=("top",))
    if node[0] == "L":   # rock pillar down to the snow
        box((x - CH - WT, y - CH - WT, F0 - 0.7), (x + CH + WT, y + CH + WT, f - WT), g("Mines_Supports", CLF), skip=("bottom",))
    return x, y, f

LEAF_KINDS = ["BlueGrotto", "Storage", "RedGrotto", "MineCart", "Collapsed"]
leaf_i = 0
for node in NODES:
    x, y, f = chamber(node)
    empty(f"Patrol_{node[0]}_{node[1]}{node[2]}", (x, y, f + 1), "SPHERE", 0.5)
    kind = None
    if deg[node] == 1: kind = LEAF_KINDS[leaf_i % len(LEAF_KINDS)]; leaf_i += 1
    elif rnd.random() < 0.35: kind = "Crystals"
    if node[0] == "L" and (node[1], node[2]) in SHAFTS or kind is None and rnd.random() < 0.5: kind = kind or "Lantern"
    D = g("Mines_Decor", "M_Wood")
    if kind in ("BlueGrotto", "RedGrotto", "Crystals"):
        mat = "M_CrystalRed" if kind == "RedGrotto" or (kind == "Crystals" and rnd.random() < 0.4) else "M_CrystalBlue"
        for _ in range(8 if "Grotto" in kind else 3):
            corner = Vector((x + rnd.choice([-1, 1]) * (CH - 1), y + rnd.choice([-1, 1]) * (CH - 1), f))
            if rnd.random() < 0.5: crystal_cluster(g("Mines_Crystals", mat), corner, rnd.uniform(0.6, 1.4))
            else: crystal_cluster(g("Mines_Crystals", mat), Vector((corner.x, corner.y, f + HC - 0.2)), rnd.uniform(0.6, 1.2), Vector((0, 0, -1)))
        if kind == "BlueGrotto": empty(f"SafeZone_Mines_{node[1]}{node[2]}", (x, y, f + 1), "CUBE", 4)
        if kind == "RedGrotto": empty(f"MonsterSpawn_Mines_{node[1]}{node[2]}", (x, y, f + 1), "ARROWS", 2)
        if "Grotto" in kind:
            light(f"Light_Mines_{kind}_{node[1]}{node[2]}", (x, y, f + HC - 2), (1, 0.2, 0.15) if "Red" in kind else (0.3, 0.55, 1), 1200, 14)
    if kind == "Storage":
        for _ in range(7):
            obox(Vector((x + rnd.uniform(-3.5, 3.5), y + rnd.uniform(-3.5, 3.5), f + 0.9 + 1.8 * rnd.randint(0, 1))), (1.8, 1.8, 1.8), rnd.uniform(0, 1.5), D)
        box((x - CH + 0.1, y - 3, f), (x - CH + 1.4, y + 3, f + 5), D)  # shelf
    if kind == "Collapsed":
        for _ in range(6): boulder(g("Mines_Decor", CLF), x + rnd.uniform(-3.5, 3.5), y + rnd.uniform(-3.5, 3.5), f, rnd.uniform(0.8, 2.2))
        obox(Vector((x, y, f + 2.0)), (9.0, 0.6, 0.6), 0.6, D, pitch=0.35)
    if kind == "MineCart":
        I = g("Mines_Decor", "M_Iron")
        for k, (dx, yaw) in enumerate([(-1.5, 0.0), (1.8, 0.2)]):
            M = Matrix.Translation((x + dx, y + k * 2.4 - 1.2, f)) @ Matrix.Rotation(yaw, 4, "Z")
            box((-1.3, -0.8, 0.5), (1.3, 0.8, 1.7), D, M=M)
            for wx in (-0.8, 0.8):
                for wy in (-0.85, 0.85):
                    prism(I, (M @ Vector((wx, wy, 0.42))), 0.42, 0.2, 8, M=Matrix.Rotation(math.pi / 2, 4, "X") @ Matrix.Identity(4))
        for _ in range(3): crystal_cluster(g("Mines_Crystals", "M_CrystalBlue"), Vector((x - 1.5, y - 1.2, f + 1.7)), 0.35)
    if kind in ("Lantern", "Storage", "MineCart", "Collapsed"):
        box((x - 0.05, y - 0.05, f + HC - 2.2), (x + 0.05, y + 0.05, f + HC), g("Mines_Decor", "M_Iron"))
        box((x - 0.35, y - 0.35, f + HC - 2.8), (x + 0.35, y + 0.35, f + HC - 2.2), g("Mines_Decor", "M_LampGlow"))
        if kind != "Lantern": light(f"Light_Mines_{kind}_{node[1]}{node[2]}", (x, y, f + HC - 3.2), (1.0, 0.7, 0.4), 500, 12)
# vertical shafts with ladders between the layers
for i, j in SHAFTS:
    x, y, f = NODES[("L", i, j)]; fu = NODES[("U", i, j)][2]
    S = g("Mines_Shafts", CLF)
    z0, z1 = f + HC + WT, fu - WT
    wall("x", y - 2.6, y - 2.0, x - 2.6, x + 2.6, z0, z1, [], S); wall("x", y + 2.0, y + 2.6, x - 2.6, x + 2.6, z0, z1, [], S)
    wall("y", x - 2.6, x - 2.0, y - 2.0, y + 2.0, z0, z1, [], S); wall("y", x + 2.0, x + 2.6, y - 2.0, y + 2.0, z0, z1, [], S)
    LD = g("Mines_Shafts", "M_Wood")
    for yy in (y - 1.2, y + 1.2): box((x - 1.9, yy - 0.15, f), (x - 1.6, yy + 0.15, fu + 1.5), LD)
    z = f + 1.0
    while z < fu + 1: box((x - 1.9, y - 1.2, z), (x - 1.6, y + 1.2, z + 0.25), LD); z += 1.3
    empty(f"ClimbShaft_{i}{j}", (x, y, (f + fu) / 2), "CUBE", 2)
light("Light_Mines_Entry", (ex, ey, ef + HC - 2), (1.0, 0.7, 0.4), 500, 12)

# ============================================================== HEAVY BOSS DOOR (in the tunnel north of the boss chamber)
bx_, by_, bf_ = NODES[BOSSN]
AX0, AX1, AY0, AY1 = bx_ - 37.0, bx_ + 37.0, 62.0, 140.0
AFZ, ACZ = bf_ - 22.0, bf_ + 42.0
tunnel_piece("y", by_ + CH, AY0 - 1.2, bx_, bf_, bf_)
BOSS_DOOR = (bx_ - TW, bx_ + TW); DZ1 = bf_ + TH
DR = g("BossDoor", "M_Wood"); DI = g("BossDoor", "M_Iron")
dy0, dy1 = 55.0, 56.0
box((BOSS_DOOR[0], dy0, bf_), (BOSS_DOOR[1], dy1, DZ1), DR)
for z in (bf_ + 0.9, bf_ + 3.4, bf_ + 5.9):
    box((BOSS_DOOR[0], dy0 - 0.15, z), (BOSS_DOOR[1], dy1 + 0.15, z + 0.5), DI)
for x in (BOSS_DOOR[0] + 0.6, bx_ - 0.25, BOSS_DOOR[1] - 1.1):
    box((x, dy0 - 0.15, bf_), (x + 0.5, dy1 + 0.15, DZ1), DI)
for x in (BOSS_DOOR[0] + 0.4, BOSS_DOOR[1] - 0.4):
    for z in (bf_ + 1.15, bf_ + 3.65, bf_ + 6.15):
        prism(DI, Vector((x, dy0 - 0.15, z)), 0.18, 0.25, 6, r_top=0, M=Matrix.Rotation(math.pi / 2, 4, "X"))
FRM = g("BossDoor_Frame", "M_StoneWall")
box((BOSS_DOOR[0] - 0.01, dy0 - 0.8, bf_), (BOSS_DOOR[0] + 0.5, dy1 + 0.8, DZ1), FRM)
box((BOSS_DOOR[1] - 0.5, dy0 - 0.8, bf_), (BOSS_DOOR[1] + 0.01, dy1 + 0.8, DZ1), FRM)
for x in (BOSS_DOOR[0] + 0.9, BOSS_DOOR[1] - 0.9):
    crystal_cluster(g("BossDoor_Frame", "M_CrystalRed"), Vector((x, dy0 - 1.2, DZ1 - 0.2)), 0.5, Vector((0, 0, -1)))
light("Light_BossDoor", (bx_, dy0 - 3, DZ1 - 1), (1.0, 0.15, 0.1), 1200, 14)
empty("BossDoor_Hinge", (BOSS_DOOR[0], (dy0 + dy1) / 2, bf_), "PLAIN_AXES", 2)

# ============================================================== BOSS ARENA (rock tower, floor high above the snow)
def rock_hall(name, X0_, X1_, Y0_, Y1_, F, C, door_side, door_x, door_z0, door_z1, floor_mat):
    W = g(f"{name}_Shell", "M_CliffRock"); Fm = g(f"{name}_Shell", floor_mat); Cm = g(f"{name}_Shell", "M_MineCeiling")
    S = g(f"{name}_Shell", "M_SnowGrass")
    box((X0_, Y0_, F - 1), (X1_, Y1_, F), W, top=Fm)
    box((X0_ - 1.2, Y0_ - 1.2, C), (X1_ + 1.2, Y1_ + 1.2, C + 1.5), W, top=S, bottom=Cm)
    gs = [(door_x - TW, door_x + TW, door_z0, door_z1)]
    base = F - 8
    wall("x", Y0_ - 1.2, Y0_, X0_ - 1.2, X1_ + 1.2, base, C, gs if door_side == "S" else [], W)
    wall("x", Y1_, Y1_ + 1.2, X0_ - 1.2, X1_ + 1.2, base, C, gs if door_side == "N" else [], W)
    wall("y", X0_ - 1.2, X0_, Y0_, Y1_, base, C, [], W)
    wall("y", X1_, X1_ + 1.2, Y0_, Y1_, base, C, [], W)
    # jagged rock buttresses on the outside so it reads as a rock spire
    for _ in range(26):
        side = random.choice("NSEW")
        hgt = random.uniform(30, C - base + 6)
        if side in "NS":
            x = random.uniform(X0_, X1_); y = (Y1_ + 2.5) if side == "N" else (Y0_ - 2.5)
            if side == ("S" if door_side == "S" else "N") and abs(x - door_x) < 9: continue
        else:
            y = random.uniform(Y0_, Y1_); x = (X1_ + 2.5) if side == "E" else (X0_ - 2.5)
        obox(Vector((x, y, base + hgt / 2)), (random.uniform(4, 9), random.uniform(4, 9), hgt), random.uniform(0, 1.5), g(f"{name}_Shell", "M_CliffRock"))
rock_hall("BossArena", AX0, AX1, AY0, AY1, AFZ, ACZ, "S", bx_, bf_, DZ1, "M_Dirt")
AT = g("BossArena_Timber", "M_Wood"); AR = g("BossArena_Rocks", "M_CliffRock")
box((bx_ - 8, AY0, bf_ - 1.0), (bx_ + 8, AY0 + 9, bf_), AT)
for x in (bx_ - 7, bx_ + 5.5): box((x, AY0 + 7.5, AFZ), (x + 1.5, AY0 + 9, bf_ - 1), AT)
k = 0; zz = AFZ + 3.5
while zz < bf_ - 2:
    xx = bx_ - 14 if k % 2 == 0 else bx_ - 10
    box((xx - 2, AY0, zz - 0.4), (xx + 2, AY0 + 1.8, zz), AT); zz += 3.4; k += 1
for (x, y) in [(bx_ - 15, 90), (bx_ + 15, 90), (bx_ - 15, 114), (bx_ + 15, 114)]:
    prism(AR, Vector((x, y, AFZ - 0.5)), 4.5, ACZ - AFZ + 1, 8, cap=False, top_cap=False)
    for _ in range(3): boulder(AR, x + random.uniform(-6, 6), y + random.uniform(-6, 6), AFZ, random.uniform(1.5, 3.5))
for _ in range(8): boulder(AR, random.uniform(AX0 + 22, AX1 - 22), random.uniform(AY0 + 15, AY1 - 25), AFZ, random.uniform(1.5, 4))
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
PENS = {"NW": (AX0, AX0 + 20, 120.0, AY1), "NE": (AX1 - 20, AX1, 120.0, AY1), "E": (AX1 - 14, AX1, 80.0, 100.0)}
bar_fence("y", AX0 + 20, 120.0, AY1); bar_fence("x", 120.0, AX0, AX0 + 20)
bar_fence("y", AX1 - 20, 120.0, AY1); bar_fence("x", 120.0, AX1 - 20, AX1)
bar_fence("y", AX1 - 14, 80.0, 100.0); bar_fence("x", 80.0, AX1 - 14, AX1); bar_fence("x", 100.0, AX1 - 14, AX1)
for name, (x0, x1, y0, y1) in PENS.items():
    empty(f"BossRetreat_{name}", ((x0 + x1) / 2, (y0 + y1) / 2, AFZ + 2), "CUBE", 5)
    for _ in range(3): boulder(AR, random.uniform(x0 + 3, x1 - 3), random.uniform(y0 + 3, y1 - 3), AFZ, random.uniform(2, 4))
empty("BossSpawn_Arena", (bx_, 102, AFZ + 1), "ARROWS", 6)
for k, (x, y) in enumerate([(bx_, 78), (bx_, 125), (bx_ - 27, 102), (bx_ + 27, 102)]):
    light(f"Light_Arena_{k}", (x, y, ACZ - 10), (1.0, 0.25, 0.15), 30000, 60)
for _ in range(16):
    crystal_cluster(g("BossArena_Crystals", "M_CrystalRed"), Vector((random.uniform(AX0 + 3, AX1 - 3), random.uniform(AY0 + 12, AY1 - 3), ACZ - 0.2)), random.uniform(1.5, 3.0), Vector((0, 0, -1)))

# ============================================================== GIANT CRYSTAL CAVE
cx_, cy_, cf_ = NODES[CAVEN]
KX0, KX1, KY0, KY1 = cx_ - 37.0, cx_ + 37.0, -140.0, -62.0
KFZ, KCZ = cf_ - 30.0, cf_ + 40.0
tunnel_piece("y", KY1 + 1.2, cy_ - CH, cx_, cf_, cf_)
rock_hall("CrystalCave", KX0, KX1, KY0, KY1, KFZ, KCZ, "N", cx_, cf_, cf_ + TH, "M_Granite")
KT = g("CrystalCave_Timber", "M_Wood")
box((cx_ - 8, KY1 - 9, cf_ - 1.0), (cx_ + 8, KY1, cf_), KT)
for x in (cx_ - 7, cx_ + 5.5): box((x, KY1 - 9, KFZ), (x + 1.5, KY1 - 7.5, cf_ - 1), KT)
k = 0; zz = KFZ + 3.5
while zz < cf_ - 2:
    xx = cx_ - 14 if k % 2 == 0 else cx_ - 10
    box((xx - 2, KY1 - 1.8, zz - 0.4), (xx + 2, KY1, zz), KT); zz += 3.4; k += 1
COLORS = ["Blue", "Red", "Green", "Purple"]
CRYS_POS = {"Blue": (cx_ - 22, -82), "Red": (cx_ + 22, -82), "Green": (cx_ - 22, -122), "Purple": (cx_ + 22, -122)}
LCOL = {"Blue": (0.3, 0.55, 1.0), "Red": (1.0, 0.2, 0.15), "Green": (0.3, 1.0, 0.4), "Purple": (0.7, 0.3, 1.0)}
GH = 30.0
for col in COLORS:
    x, y = CRYS_POS[col]; gg = g(f"GiantCrystal_{col}", f"M_Crystal{col}")
    prism(gg, Vector((x, y, KFZ - 0.5)), 6.0, GH, 6, r_top=4.0, cap=False)
    for k in range(6):
        a = k * math.pi / 3 + 0.4
        M = Matrix.Rotation(a + math.pi / 2, 4, "Z") @ Matrix.Rotation(0.35, 4, "X")
        prism(gg, Vector((x + 7.5 * math.cos(a), y + 7.5 * math.sin(a), KFZ - 0.5)), random.uniform(1.2, 2.2), random.uniform(7, 15), 6, r_top=1.0, apex=1.8, M=M, cap=False)
    empty(f"BossSummon_{col}", (x, y, KFZ + GH + 0.5), "CONE", 3)
    light(f"Light_Cave_{col}", (x, y, KFZ + GH + 6), LCOL[col], 25000, 45)
PX, PY = cx_, -102.0
PD = g("CrystalCave_Pedestal", "M_StoneWall"); PG = g("CrystalCave_Pedestal", "M_Granite")
box((PX - 4, PY - 4, KFZ), (PX + 4, PY + 4, KFZ + 1.0), PD)
box((PX - 3, PY - 3, KFZ + 1.0), (PX + 3, PY + 3, KFZ + 1.6), PD)
box((PX - 1.4, PY - 1.4, KFZ + 1.6), (PX + 1.4, PY + 1.4, KFZ + 4.0), PG)
box((PX - 2.6, PY - 2.6, KFZ + 4.0), (PX + 2.6, PY + 2.6, KFZ + 4.5), PD)
for col in COLORS:
    x, y = CRYS_POS[col]; d = Vector((x - PX, y - PY)).normalized()
    yaw = math.atan2(d.x, -d.y); tilt = -0.45
    R = Matrix.Rotation(yaw, 4, "Z") @ Matrix.Rotation(tilt, 4, "X")
    c = Vector((PX + d.x * 1.5, PY + d.y * 1.5, KFZ + 4.5 + 1.0))
    picture(g(f"UV01_Pedestal_Picture_{col}", f"M_Icon_Crystal{col}"), c - (R @ Vector((0, 0.02, 0))), 1.8, 1.8, yaw, tilt=tilt)
    # stone backing plate the picture is set into, resting on the pedestal top, plus a back strut
    obox(c + (R @ Vector((0, 0.16, 0))), (2.1, 0.3, 2.1), yaw, PD, pitch=tilt)
    back = c - Vector((d.x, d.y, 0)) * 0.55
    box((back.x - 0.2, back.y - 0.2, KFZ + 4.5), (back.x + 0.2, back.y + 0.2, c.z + 0.2), PD)
empty("CrystalCave_Pedestal", (PX, PY, KFZ + 5), "SPHERE", 2)
light("Light_Cave_Pedestal", (PX, PY, KFZ + 9), (0.9, 0.9, 1.0), 4000, 20)
CCs = {c: g("CrystalCave_Crystals", f"M_Crystal{c}") for c in COLORS}
for _ in range(50):
    col = random.choice(COLORS); where = random.random()
    if where < 0.4:
        p = Vector((random.uniform(KX0 + 3, KX1 - 3), random.uniform(KY0 + 3, KY1 - 12), KFZ))
        if (p.xy - Vector((PX, PY))).length < 8: continue
        crystal_cluster(CCs[col], p, random.uniform(1.0, 3.0))
    elif where < 0.7:
        crystal_cluster(CCs[col], Vector((random.uniform(KX0 + 3, KX1 - 3), random.uniform(KY0 + 3, KY1 - 3), KCZ - 0.2)), random.uniform(1.5, 3.5), Vector((0, 0, -1)))
    else:
        side = random.choice(["W", "E", "S"]); z = random.uniform(KFZ + 3, KCZ - 6)
        if side == "W": p, up = Vector((KX0 + 0.4, random.uniform(KY0 + 3, KY1 - 3), z)), Vector((1, 0, 0.3))
        elif side == "E": p, up = Vector((KX1 - 0.4, random.uniform(KY0 + 3, KY1 - 3), z)), Vector((-1, 0, 0.3))
        else: p, up = Vector((random.uniform(KX0 + 3, KX1 - 3), KY0 + 0.4, z)), Vector((0, 1, 0.3))
        crystal_cluster(CCs[col], p, random.uniform(1.0, 2.5), up)

# ============================================================== OUTDOORS
TX, TY = 152.7, 161.2
CL = g("Outdoor_Cliffs", "M_CliffRock")
for (ax, sgn) in (("x", 1), ("x", -1), ("y", 1), ("y", -1)):
    Lh = TY if ax == "x" else TX
    s = -Lh
    while s < Lh:
        ln = random.uniform(12, 18); dep = random.uniform(10, 18); hgt = random.uniform(24, 46); t = s + ln / 2
        if ax == "x" and sgn == 1 and t - ln / 2 < 15 and t + ln / 2 > -15: s += ln * 0.8; continue
        if ax == "x": c = Vector((sgn * (TX - dep / 2 + 3), t, hgt / 2 - 6)); sz = (dep, ln, hgt)
        else: c = Vector((t, sgn * (TY - dep / 2 + 3), hgt / 2 - 6)); sz = (ln, dep, hgt)
        obox(c, sz, random.uniform(-0.12, 0.12), CL); s += ln * 0.8
def far_enough(x, y):
    if x > 110 and abs(y) < 16: return False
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
coll = bpy.data.collections.new("MapV6"); scene.collection.children.link(coll)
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
    ld = bpy.data.lights.new(name, "POINT"); ld.color = col; ld.energy = round(min(20.0, max(1.5, en / 1500.0)), 2);  # Unity intensity = Blender energy (FBX x100, Unity /100)
    ld.shadow_soft_size = 0.5
    ld.use_custom_distance = True; ld.cutoff_distance = rad
    lo = bpy.data.objects.new(name, ld); lo.location = loc; mk.objects.link(lo)

# connectivity check over the tunnel graph (shafts + entry included)
adj = {}
for a_, b_ in EDGES + [(("L",) + s_, ("U",) + s_) for s_ in SHAFTS]:
    adj.setdefault(a_, []).append(b_); adj.setdefault(b_, []).append(a_)
for a_, b_ in DE: adj.setdefault(a_, []).append(b_); adj.setdefault(b_, []).append(a_)
for k_, (i_, j_) in DROPS.items():
    up_ = "HUB" if k_ == 0 else (k_, i_, j_); lo_ = (k_ + 1, i_, j_)
    adj.setdefault(up_, []).append(lo_); adj.setdefault(lo_, []).append(up_)
adj.setdefault("HUB", []).append(ENTRY); adj.setdefault(ENTRY, []).append("HUB")
seen = {"HUB"}; st = ["HUB"]
while st:
    n_ = st.pop()
    for m_ in adj.get(n_, []):
        if m_ not in seen: seen.add(m_); st.append(m_)
print(f"CONNECT deep rooms reachable from the drop: {sum(1 for n_ in DN if n_ in seen)}/{len(DN)}, ore spots={ORE_N}")
print(f"CONNECT chambers reachable from lobby: {len([n_ for n_ in NODES if n_ in seen])}/{len(NODES)}; tunnels={len(EDGES)}; boss={BOSSN in seen} cave={CAVEN in seen}")
print("HEIGHTS", {k: round(v[2], 1) for k, v in NODES.items() if k in (ENTRY, BOSSN, CAVEN)})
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
