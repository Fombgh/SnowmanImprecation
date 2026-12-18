# Snowman Imprecation ore models: Gold, Iron, Carbon x levels 1-3, PCVR + Quest GLBs.
# Run: python -I build_ores.py <out_dir>    (bpy 5 in a py3.11 venv)
# Pivot = centre of the flat base, base at height 0, up = Unity +Y. Align up with the
# OreSpawn marker's surface normal (floor, wall or ceiling).
import bpy, bmesh, math, random, sys, os
from mathutils import Vector, Matrix, noise
from mathutils.bvhtree import BVHTree

OUT = sys.argv[-1]
TEX = os.path.join(OUT, "Textures")

# ---------------------------------------------------------------- materials
def img(path):
    return bpy.data.images.load(path, check_existing=True)

def mat_rock(quest):
    m = bpy.data.materials.new("M_OreRock" + ("_Quest" if quest else ""))
    m.use_nodes = True; nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = img(f"{TEX}/T_OreRock_{'Quest' if quest else 'PCVR'}.jpg")
    nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = 0.88
    if not quest:
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = img(f"{TEX}/T_OreRock_Normal.jpg"); n.image.colorspace_settings.name = "Non-Color"
        nm = nt.nodes.new("ShaderNodeNormalMap"); nm.inputs["Strength"].default_value = 0.8
        nt.links.new(n.outputs["Color"], nm.inputs["Color"]); nt.links.new(nm.outputs["Normal"], b.inputs["Normal"])
    return m

ORE_LOOK = {
    # base colour (linear), metallic, roughness, emission colour, emission strength
    "Gold":   ((1.00, 0.62, 0.16), 1.0, 0.26, (1.0, 0.55, 0.10), 0.06),
    "Iron": ((0.36, 0.33, 0.31), 1.0, 0.42, (0.55, 0.25, 0.10), 0.02),   # dark steel grey, warm rusty glint
    "Carbon": ((0.012, 0.012, 0.015), 0.0, 0.36, (0, 0, 0), 0.0),
}
def mat_ore(kind):
    c, met, rough, ec, es = ORE_LOOK[kind]
    m = bpy.data.materials.new(f"M_{kind}Ore"); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*c, 1); b.inputs["Metallic"].default_value = met
    b.inputs["Roughness"].default_value = rough
    if es > 0:
        b.inputs["Emission Color"].default_value = (*ec, 1); b.inputs["Emission Strength"].default_value = es
    if kind == "Carbon":
        b.inputs["Specular IOR Level"].default_value = 0.45
    return m

# ---------------------------------------------------------------- geometry helpers
def box_uv(bm, scale=1.6):
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]))
        for l in f.loops:
            p = l.vert.co
            u, v = [(p.y, p.z), (p.x, p.z), (p.x, p.y)][ax]
            l[uv].uv = (u * scale + ax * 0.31, v * scale + ax * 0.17)

def host_rock(seed, rx, ry, rz, sub, chips):
    """Lumpy chipped boulder with a flat base at z=0."""
    rnd = random.Random(seed)
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1.0)
    off = Vector((rnd.uniform(0, 50), rnd.uniform(0, 50), rnd.uniform(0, 50)))
    planes = []
    for _ in range(chips):
        d = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-0.2, 1))).normalized()
        planes.append((d, rnd.uniform(0.72, 0.9)))
    for v in bm.verts:
        d = v.co.normalized()
        r = 1 + 0.22 * noise.fractal(d * 1.4 + off, 0.55, 2.0, 4) + 0.05 * noise.noise(d * 6 + off)
        p = d * r
        for n, k in planes:             # chipped flat facets
            s = p.dot(n)
            if s > k: p -= n * (s - k)
        v.co = Vector((p.x * rx, p.y * ry, p.z * rz))
    zcut = -0.35 * rz
    for v in bm.verts:
        if v.co.z < zcut: v.co.z = zcut
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.004)
    for v in bm.verts: v.co.z -= zcut
    bm.normal_update(); return bm

def blob(rnd_seed, size, sub, stretch=(1, 1, 1), lump=0.35):
    """Rounded lumpy nugget (gold)."""
    rnd = random.Random(rnd_seed)
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1.0)
    off = Vector((rnd.uniform(0, 90), rnd.uniform(0, 90), rnd.uniform(0, 90)))
    for v in bm.verts:
        d = v.co.normalized()
        r = 1 + lump * noise.fractal(d * 1.7 + off, 0.5, 2.0, 3)
        v.co = Vector((d.x * stretch[0], d.y * stretch[1], d.z * stretch[2])) * r * size
    return bm

def hull(rnd_seed, size, npts, stretch=(1, 1, 1), flat=0.0):
    """Faceted chunk from the convex hull of random points (coal, iron)."""
    rnd = random.Random(rnd_seed)
    bm = bmesh.new(); pts = []
    for _ in range(npts):
        d = Vector((rnd.gauss(0, 1), rnd.gauss(0, 1), rnd.gauss(0, 1))).normalized()
        r = rnd.uniform(0.75, 1.0)
        pts.append(bm.verts.new(Vector((d.x * stretch[0], d.y * stretch[1], d.z * stretch[2] * (1 - flat))) * r * size))
    res = bmesh.ops.convex_hull(bm, input=pts)
    bmesh.ops.delete(bm, geom=list({g for g in res["geom_interior"] + res["geom_unused"] if isinstance(g, bmesh.types.BMVert)}), context="VERTS")
    return bm

def crystal(rnd_seed, size, sides, length):
    """Pointed prism crystal along +Z, base at 0 (iron spikes)."""
    rnd = random.Random(rnd_seed); bm = bmesh.new()
    r = size; ring0, ring1 = [], []
    for i in range(sides):
        a = 2 * math.pi * i / sides + rnd.uniform(-0.15, 0.15)
        rr = r * rnd.uniform(0.85, 1.1)
        ring0.append(bm.verts.new((math.cos(a) * rr, math.sin(a) * rr, -size * 0.6)))
        ring1.append(bm.verts.new((math.cos(a) * rr * 0.92, math.sin(a) * rr * 0.92, length * 0.72)))
    tip = bm.verts.new((rnd.uniform(-0.2, 0.2) * r, rnd.uniform(-0.2, 0.2) * r, length))
    bm.faces.new(list(reversed(ring0)))
    for i in range(sides):
        j = (i + 1) % sides
        bm.faces.new((ring0[i], ring0[j], ring1[j], ring1[i]))
        bm.faces.new((ring1[i], ring1[j], tip))
    return bm

def add_bm(dst, src, M, mat_index, smooth):
    """Append src bmesh into dst with transform M."""
    src.transform(M)
    me = bpy.data.meshes.new("tmp"); src.to_mesh(me); src.free()
    for p in me.polygons: p.material_index = mat_index; p.use_smooth = smooth
    dst.from_mesh(me); bpy.data.meshes.remove(me)

def orient(normal, spin):
    z = normal.normalized()
    q = Vector((0, 0, 1)).rotation_difference(z).to_matrix().to_4x4()
    return q @ Matrix.Rotation(spin, 4, 'Z')

# ---------------------------------------------------------------- layouts
# per level: rock size (rx, ry, rz), number of ore pieces, piece size range, centre cluster scale
LEVELS = {
    1: dict(rock=(0.36, 0.30, 0.30), n=4,  size=(0.06, 0.09),   core=0.0,  chips=7),
    2: dict(rock=(0.42, 0.36, 0.34), n=11, size=(0.06, 0.12),   core=0.10, chips=8),
    3: dict(rock=(0.46, 0.40, 0.30), n=24, size=(0.10, 0.19),   core=0.24, chips=9),
}

def surface_points(bvh, rnd, n, zmin, spread_top):
    """Points on the rock found by casting rays inward from random directions above the base."""
    out = []; tries = 0
    while len(out) < n and tries < n * 60:
        tries += 1
        d = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(zmin, 1.0) ** spread_top if spread_top != 1 else rnd.uniform(zmin, 1.0)))
        if d.length < 1e-3: continue
        d.normalize()
        start = Vector((0, 0, 0.18)) + d * 3
        hit = bvh.ray_cast(start, -d)
        if hit[0] is None: continue
        p, nrm = hit[0], hit[1]
        if p.z < 0.05 or nrm.z < -0.3: continue
        if any((p - q).length < 0.06 for q, _ in out): continue
        out.append((p, nrm))
    return out

def build(kind, level, quest):
    L = LEVELS[level]
    seed = {"Gold": 100, "Iron": 200, "Carbon": 300}[kind] + level * 7
    rnd = random.Random(seed)
    sub_rock = 3 if quest else 4
    rock = host_rock(seed, *L["rock"], sub=sub_rock, chips=L["chips"])
    bvh = BVHTree.FromBMesh(rock)
    zmin = 0.05 if level == 1 else -0.1
    spots = surface_points(bvh, rnd, L["n"], zmin, 1)
    if level == 1:  # a little ore: keep it on one side as a small vein
        side = Vector((1, -0.4, 0.5)).normalized()
        spots = sorted(surface_points(bvh, rnd, 14, 0.05, 1), key=lambda s: -(s[0].normalized().dot(side)))[:L["n"]]
    box_uv(rock)
    out = bmesh.new()
    me = bpy.data.meshes.new("tmp"); rock.to_mesh(me); rock.free()
    for p in me.polygons: p.material_index = 0; p.use_smooth = False
    out.from_mesh(me); bpy.data.meshes.remove(me)

    pieces = []  # (pos, normal, size)
    for p, n in spots:
        s = rnd.uniform(*L["size"])
        pieces.append((p, n, s))
    if L["core"] > 0:  # crown cluster on top of the rock
        top = bvh.ray_cast(Vector((0.02, -0.03, 3)), Vector((0, 0, -1)))
        cp = top[0]
        k = {2: 3, 3: 7}[level]
        for i in range(k):
            a = 2 * math.pi * i / k + rnd.uniform(-0.3, 0.3)
            rr = 0 if i == 0 else L["core"] * rnd.uniform(0.5, 0.9)
            off = Vector((math.cos(a) * rr, math.sin(a) * rr, 0))
            h = bvh.ray_cast(cp + off + Vector((0, 0, 2)), Vector((0, 0, -1)))
            if h[0] is None: continue
            nn = (h[1] + Vector((0, 0, 1.2))).normalized()
            pieces.append((h[0], nn, L["core"] * (1.0 if i == 0 else rnd.uniform(0.55, 0.8))))
        if level == 3:   # second layer piled on the crown: the cluster rises above the rock
            for i in range(5):
                a = 2 * math.pi * i / 5 + rnd.uniform(-0.4, 0.4)
                rr = 0 if i == 0 else L["core"] * rnd.uniform(0.35, 0.6)
                pp = cp + Vector((math.cos(a) * rr, math.sin(a) * rr, L["core"] * (0.75 if i == 0 else 0.45)))
                nn = Vector((math.cos(a) * rr, math.sin(a) * rr, L["core"] * 1.2)).normalized()
                pieces.append((pp, nn, L["core"] * (0.75 if i == 0 else rnd.uniform(0.45, 0.6))))

    for i, (p, n, s) in enumerate(pieces):
        ps = seed * 1000 + i
        spin = rnd.uniform(0, 2 * math.pi)
        tilt = Matrix.Rotation(rnd.uniform(-0.35, 0.35), 4, 'X')
        R = orient(n, spin) @ tilt
        if kind == "Gold":
            st = (1.0, rnd.uniform(0.75, 1.0), rnd.uniform(0.7, 0.95))
            bm = blob(ps, s, 1 if quest else 2, st, lump=0.33)
            M = Matrix.Translation(p - n * s * 0.3) @ R
            add_bm(out, bm, M, 1, True)
            if not quest or level == 3:   # tiny flakes around a nugget
                for j in range(1 if quest else 2):
                    fp = p + R.to_3x3() @ Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), 0)).normalized() * s * 1.5
                    h = bvh.find_nearest(fp)
                    if h[0] is None: continue
                    bm = blob(ps + 50 + j, s * 0.32, 1, (1, 0.8, 0.5), lump=0.5)
                    add_bm(out, bm, Matrix.Translation(h[0] - h[1] * s * 0.08) @ orient(h[1], spin), 1, True)
        elif kind == "Iron":
            if rnd.random() < (0.55 if level > 1 else 0.7):   # pointed metallic crystal sprays
                cnt = 3 if level == 1 else rnd.randint(3, 5)
                for j in range(cnt):
                    lean = Matrix.Rotation(rnd.uniform(0.15, 0.6), 4, 'X') @ Matrix.Rotation(rnd.uniform(0, 6.3), 4, 'Y')
                    lean = Matrix.Rotation(j * 2 * math.pi / cnt + rnd.uniform(-.4, .4), 4, 'Z') @ Matrix.Rotation(rnd.uniform(0.1, 0.55) if j else 0.05, 4, 'X')
                    bm = crystal(ps + j, s * rnd.uniform(0.28, 0.4), 5 if quest else 6, s * rnd.uniform(1.3, 2.3))
                    add_bm(out, bm, Matrix.Translation(p - n * s * 0.1) @ R @ lean, 1, False)
            else:                                                  # chunky nugget of native iron
                bm = hull(ps, s, 10 if quest else 18, (1, rnd.uniform(0.7, 1), rnd.uniform(0.5, 0.75)))
                add_bm(out, bm, Matrix.Translation(p - n * s * 0.2) @ R, 1, False)
        else:  # Carbon (coal): blocky glossy black lumps, some in stacked plates
            st = (1.0, rnd.uniform(0.7, 0.95), rnd.uniform(0.65, 0.9))
            bm = hull(ps, s * 1.3, 10 if quest else 16, st)
            add_bm(out, bm, Matrix.Translation(p - n * s * 0.3) @ R, 1, False)
            if level >= 2 and rnd.random() < 0.5:
                bm = hull(ps + 9, s * 0.6, 8 if quest else 12, (1, 0.8, 0.6))
                add_bm(out, bm, Matrix.Translation(p + n * s * 0.35) @ R @ Matrix.Rotation(0.7, 4, 'Z'), 1, False)

    name = f"Ore_{kind}_L{level}"
    me = bpy.data.meshes.new(name + ("_Quest" if quest else "_PCVR"))
    out.normal_update(); out.to_mesh(me); out.free()
    me.materials.append(ROCK_Q if quest else ROCK_PC); me.materials.append(ORE_MATS[kind])
    ob = bpy.data.objects.new(name, me)
    return ob

# ---------------------------------------------------------------- main
bpy.ops.wm.read_factory_settings(use_empty=True)
ROCK_PC = mat_rock(False); ROCK_Q = mat_rock(True)
ORE_MATS = {k: mat_ore(k) for k in ORE_LOOK}
stats = []
blend_col = bpy.data.collections.new("Ores"); bpy.context.scene.collection.children.link(blend_col)
for kind in ("Gold", "Iron", "Carbon"):
    for level in (1, 2, 3):
        for quest in (False, True):
            ob = build(kind, level, quest)
            tag = "Quest" if quest else "PCVR"
            col = bpy.data.collections.new(f"{ob.name}_{tag}"); bpy.context.scene.collection.children.link(col)
            col.objects.link(ob)
            for o in bpy.context.view_layer.objects: o.select_set(False)
            ob.select_set(True); bpy.context.view_layer.objects.active = ob
            path = os.path.join(OUT, tag, f"{ob.name}_{tag}.glb")
            os.makedirs(os.path.dirname(path), exist_ok=True)
            bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_yup=True,
                                      export_apply=True, export_animations=False, export_image_format='AUTO')
            ob.data.calc_loop_triangles()
            tris = len(ob.data.loop_triangles)
            dims = ob.dimensions
            stats.append(f"{ob.name}_{tag}: {tris} tris, {dims.x:.2f} x {dims.y:.2f} x {dims.z:.2f} m, {os.path.getsize(path)//1024} KB")
            ob.name = f"{ob.name}_{tag}"
# lay out for the .blend: columns = ore, rows = level, Quest copies behind
for col in bpy.data.collections:
    for ob in col.objects:
        k = ob.name.split("_")
        x = {"Gold": -1.6, "Iron": 0, "Carbon": 1.6}[k[1]]; y = (int(k[2][1]) - 2) * 1.4 + (6 if k[3] == "Quest" else 0)
        ob.location = (x, y, 0)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "Ores.blend"))
print("\n".join(stats))
with open(os.path.join(OUT, "stats.txt"), "w") as f: f.write("\n".join(stats) + "\n")

# ---------------------------------------------------------------- dropped ore items (one small chunk per ore, Quest-cheap, used on both)
def build_item(kind):
    out = bmesh.new(); rnd = random.Random({"Gold": 11, "Iron": 22, "Carbon": 33}[kind])
    if kind == "Gold":
        add_bm(out, blob(901, 0.055, 2, (1, 0.85, 0.7), 0.35), Matrix.Translation((0, 0, 0.035)), 0, True)
        add_bm(out, blob(902, 0.03, 1, (1, 0.8, 0.7), 0.4), Matrix.Translation((0.045, 0.01, 0.022)), 0, True)
    elif kind == "Iron":
        add_bm(out, hull(903, 0.045, 12, (1, 0.85, 0.6)), Matrix.Translation((0, 0, 0.028)), 0, False)
        for j in range(3):
            lean = Matrix.Rotation(j * 2.1, 4, 'Z') @ Matrix.Rotation(0.15 + 0.3 * j, 4, 'X')
            add_bm(out, crystal(904 + j, 0.016, 6, 0.07 + 0.015 * j), Matrix.Translation((0, 0, 0.04)) @ lean, 0, False)
    else:
        add_bm(out, hull(905, 0.06, 12, (1, 0.8, 0.65)), Matrix.Translation((0, 0, 0.04)), 0, False)
        add_bm(out, hull(906, 0.032, 10, (1, 0.8, 0.7)), Matrix.Translation((0.05, -0.02, 0.025)), 0, False)
    zmin = min(v.co.z for v in out.verts)
    for v in out.verts: v.co.z -= zmin
    me = bpy.data.meshes.new(f"Ore_Item_{kind}"); out.normal_update(); out.to_mesh(me); out.free()
    me.materials.append(ORE_MATS[kind])
    ob = bpy.data.objects.new(f"Ore_Item_{kind}", me); bpy.context.scene.collection.objects.link(ob)
    for o in bpy.context.view_layer.objects: o.select_set(False)
    ob.select_set(True); bpy.context.view_layer.objects.active = ob
    path = os.path.join(OUT, "Items", f"Ore_Item_{kind}.glb"); os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_yup=True, export_apply=True, export_animations=False)
    ob.data.calc_loop_triangles(); print(f"Ore_Item_{kind}: {len(ob.data.loop_triangles)} tris, {ob.dimensions.x:.2f} m")
for k in ("Gold", "Iron", "Carbon"): build_item(k)
