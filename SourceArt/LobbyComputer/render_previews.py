# Preview renders for the lobby computer: the model on a desk like the map's, with the 1.8x snowman.
import math, sys, bpy
from mathutils import Vector, Matrix
D = "/mnt/project-files/lobby-computer/"
OUT = sys.argv[sys.argv.index("--out") + 1] if "--out" in sys.argv else D + "previews/"
bpy.ops.wm.open_mainfile(filepath=D + "LobbyComputer.blend")
scn = bpy.context.scene
DESK = 1.25
root = bpy.data.objects["LobbyComputer"]; root.location = (0, -1.4, DESK)   # desk front at y=-1.5

wood = bpy.data.materials["M_Wood"]
def solid(name, col):
    m = bpy.data.materials.new(name); m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*col, 1); return m
def cube(name, mn, mx, mat):
    bpy.ops.mesh.primitive_cube_add(size=1)
    o = bpy.context.object; o.name = name
    o.location = [(a + b) / 2 for a, b in zip(mn, mx)]; o.scale = [b - a for a, b in zip(mn, mx)]
    bpy.ops.object.transform_apply(scale=True)
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.uv.cube_project(cube_size=1.6); bpy.ops.object.mode_set(mode="OBJECT")
    o.data.materials.append(mat); return o
# desk (same size as the map's: 10 x 4 m, top 1.25 m), floor, back wall, rug
cube("Desk_Top", (-5, -1.5, 1.1), (5, 2.5, DESK), wood)
for x in (-4.8, 4.4):
    for y in (-1.3, 1.9): cube("Desk_Leg", (x, y, 0), (x + 0.4, y + 0.4, 1.1), wood)
cube("Floor", (-12, -12, -0.1), (12, 6, 0), wood)
cube("Wall", (-12, 3.2, 0), (12, 3.6, 9), wood)
cube("Rug", (-6, -6, 0), (6, 3, 0.04), solid("M_Rug", (0.35, 0.06, 0.05)))

# snowman at 1.8x, eye about 2.45 m up (a typical Gorilla Tag crouch: 1.36 m real)
bpy.ops.wm.append(directory="/mnt/project-files/snowman-player/SnowmanPlayer.blend/Object/", files=[{"name": n} for n in
    ("SnowmanPlayer", "Mesh_Arm_L", "Mesh_Arm_R", "Mesh_Mitten_L", "Mesh_Mitten_R", "Mesh_Snowman_Body", "Mesh_Snowman_Head")])
arm = bpy.data.objects["SnowmanPlayer"]
S = 1.8
arm.scale = (S, S, S); arm.rotation_euler = (0, 0, math.radians(180))  # face +Y
eye_local = arm.data.bones["EyeCenter"].head_local
arm.location = (0.45, -1.75, 2.3 - eye_local.z * S)
bpy.context.view_layer.update()

def pose_hand(side, target_world):
    """Moves Hand_<side> so the mitten tip touches target_world and stretches the stick arm to it."""
    hb = arm.data.bones["Hand_" + side]; ab = arm.data.bones["Arm_" + side]; fb = arm.data.bones["Fingers_" + side]
    inv = arm.matrix_world.inverted()
    tip_rest = fb.tail_local
    t = inv @ Vector(target_world)
    delta = t - tip_rest
    pb = arm.pose.bones["Hand_" + side]
    pb.matrix = Matrix.Translation(delta) @ hb.matrix_local
    wrist = arm.data.bones["Wrist_" + side].head_local + delta
    pa = arm.pose.bones["Arm_" + side]
    d0 = (ab.tail_local - ab.head_local); d1 = wrist - ab.head_local
    rot = d0.rotation_difference(d1).to_matrix().to_4x4()
    m = Matrix.Translation(ab.head_local) @ rot @ Matrix.Translation(-ab.head_local) @ ab.matrix_local
    pa.matrix = m
    bpy.context.view_layer.update()
    pa.scale = (1, d1.length / d0.length, 1)
    bpy.context.view_layer.update()

kb = bpy.data.objects["Keyboard"]
def key_top(name):
    k = bpy.data.objects[name]; return k.matrix_world @ Vector((0, 0, 0.075))
pose_hand("R", key_top("Key_Enter") + Vector((0, 0, 0.02)))
pose_hand("L", key_top("Key_H") + Vector((0, -0.05, 0.25)))

# show a Snowman OS mock-up on the screen
if "--screen" in sys.argv:
    img = bpy.data.images.load(sys.argv[sys.argv.index("--screen") + 1])
    for n in bpy.data.materials["M_LobbyComputerScreen"].node_tree.nodes:
        if n.type == "TEX_IMAGE": n.image = img; n.interpolation = "Linear"
    p = bpy.data.materials["M_LobbyComputerScreen"].node_tree.nodes["Principled BSDF"]; p.inputs["Emission Strength"].default_value = 1.0
    p.inputs["Base Color"].default_value = (0, 0, 0, 1); p.inputs["Roughness"].default_value = 1.0
    p.inputs["Specular IOR Level"].default_value = 0.0
    for l in bpy.data.materials["M_LobbyComputerScreen"].node_tree.links:
        if l.to_socket.name == "Base Color": bpy.data.materials["M_LobbyComputerScreen"].node_tree.links.remove(l)

# lights and render settings
scn.render.engine = "CYCLES"; scn.cycles.samples = 48; scn.cycles.use_denoising = True
scn.render.resolution_x, scn.render.resolution_y = 1600, 1000
scn.view_settings.view_transform = "AgX"
w = bpy.data.worlds.new("W"); scn.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.05, 0.06, 0.09, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.6
def light(name, kind, loc, energy, col=(1, 0.85, 0.65), size=2.0, rot=None):
    l = bpy.data.lights.new(name, kind); l.energy = energy; l.color = col
    if kind == "AREA": l.size = size
    o = bpy.data.objects.new(name, l); scn.collection.objects.link(o); o.location = loc
    if rot: o.rotation_euler = rot
    return o
light("Key", "AREA", (-4, -6, 7), 2500, size=5, rot=(math.radians(50), 0, math.radians(-35)))
light("Fill", "AREA", (5, -4, 4), 700, col=(0.6, 0.75, 1.0), size=4, rot=(math.radians(60), 0, math.radians(50)))
light("Lamp", "POINT", (0, -0.5, 5.0), 600)

def cam(name, loc, target, lens=30):
    c = bpy.data.cameras.new(name); c.lens = lens
    o = bpy.data.objects.new(name, c); scn.collection.objects.link(o); o.location = loc
    d = Vector(target) - Vector(loc); o.rotation_euler = d.to_track_quat("-Z", "Y").to_euler(); return o
shots = {
    "overview": ((-5.2, -6.8, 4.4), (0.2, 0, 1.9), 30),
    "player_view": ((0.3, -2.1, 2.35), (0.15, 0.0, 1.75), 14),   # roughly what you see from the snowman's eyes
    "side": ((7.5, -1.6, 2.2), (0, -0.2, 1.8), 32),
    "keys_close": ((2.6, -2.6, 3.0), (0.9, -0.7, 1.45), 32),
}
only = sys.argv[sys.argv.index("--only") + 1].split(",") if "--only" in sys.argv else list(shots)
head = bpy.data.objects["Mesh_Snowman_Head"]; body = bpy.data.objects["Mesh_Snowman_Body"]
for n in only:
    loc, tgt, lens = shots[n]
    scn.camera = cam(n, loc, tgt, lens)
    head.hide_render = body.hide_render = (n == "player_view")
    scn.render.filepath = OUT + "computer_" + n + ".png"
    bpy.ops.render.render(write_still=True)
    print("rendered", n)
