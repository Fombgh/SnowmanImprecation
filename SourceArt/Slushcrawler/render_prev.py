import bpy, sys, math, os
from mathutils import Vector
blend, outdir, mode = sys.argv[1], sys.argv[2], sys.argv[3]
os.makedirs(outdir, exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=blend)
sc = bpy.context.scene
rig = bpy.data.objects["Slushcrawler"]
sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"
sc.cycles.samples = int(os.environ.get("SAMPLES", "24")); sc.cycles.use_denoising = True
sc.render.resolution_x = int(os.environ.get("RX", "900")); sc.render.resolution_y = int(os.environ.get("RY", "700"))
sc.view_settings.view_transform = "AgX"
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.02, 0.025, 0.04, 1)
w.node_tree.nodes["Background"].inputs[1].default_value = 0.6
# ground
bpy.ops.mesh.primitive_plane_add(size=8, location=(0, 0, -0.001))
g = bpy.context.active_object
gm = bpy.data.materials.new("Ground"); gm.use_nodes = True
gb = gm.node_tree.nodes["Principled BSDF"]; gb.inputs["Base Color"].default_value = (0.09, 0.1, 0.12, 1); gb.inputs["Roughness"].default_value = 0.8
g.data.materials.append(gm)
def light(name, loc, energy, size, color=(1, 1, 1)):
    l = bpy.data.lights.new(name, "AREA"); l.energy = energy; l.size = size; l.color = color
    o = bpy.data.objects.new(name, l); sc.collection.objects.link(o); o.location = loc
    d = Vector((0, -0.2, 0.15)) - Vector(loc); o.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
light("Key", (-1.4, -1.6, 1.8), 90, 1.2, (1.0, 0.95, 0.9))
light("Rim", (1.2, 1.5, 1.2), 140, 1.0, (0.55, 0.7, 1.0))
light("Fill", (1.6, -1.2, 0.6), 18, 1.5, (0.7, 0.8, 1.0))
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 50
def shoot(name, loc, target, lens=50, frame=None, action=None):
    if action:
        rig.animation_data.action = bpy.data.actions[action]
        sc.frame_set(frame)
    cam.data.lens = lens
    cam.location = loc
    cam.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = os.path.join(outdir, name + ".png")
    bpy.ops.render.render(write_still=True)
for tr in rig.animation_data.nla_tracks: tr.mute = True
for o in bpy.data.objects:      # the kill-scene extras are not part of the model previews
    top = o
    while top.parent: top = top.parent
    if top.name in ("Victim", "Newborn"):
        o.hide_render = True
T = (0, -0.3, 0.15)
shots = {
 "front34": ((-1.3, -2.3, 0.9), T, 50),
 "side": ((-2.6, -0.3, 0.45), (0, -0.3, 0.15), 50),
 "stump": ((1.1, -0.9, 0.55), (0.2, -0.1, 0.17), 60),
 "face": ((-0.25, -1.25, 0.40), (0.0, -0.25, 0.25), 70),
 "top": ((0.3, 0.6, 2.4), (0, -0.3, 0.1), 40),
 "grip": ((-0.9, -0.75, 0.4), (-0.17, -0.5, 0.1), 75),
}
want = os.environ.get("SHOTS")
if mode == "scale":
    with bpy.data.libraries.load(os.environ.get("PLAYER_BLEND", "/home/user/work/SnowmanPlayer_new.blend")) as (src, dst):
        dst.objects = list(src.objects)
    for o in dst.objects:
        sc.collection.objects.link(o)
        if o.parent is None:
            o.location = (0.80, -0.35, 0); o.rotation_euler = (0, 0, math.radians(-20))
    shoot("scale", (-0.6, -2.9, 0.75), (0.25, -0.4, 0.35), 45)
    raise SystemExit
for k, (l, t, lens) in shots.items():
    if want and k not in want.split(","): continue
    shoot(k, l, t, lens)
if mode == "anim":
    for act, frames in [tuple(x.split(":")[0:1]) + (tuple(int(v) for v in x.split(":")[1].split("/")),) for x in os.environ.get("ANIMS", "Crawl:0/8/17/23,Attack:11/14/17/30,Idle:44,Death:60").split(",")]:
        for f in frames:
            cl = os.environ.get("ACAM"); ct = os.environ.get("ATGT")
            shoot(f"anim_{act}_{f}", tuple(float(x) for x in cl.split(",")) if cl else (-1.7, -1.9, 1.1),
                  tuple(float(x) for x in ct.split(",")) if ct else (0, -0.4, 0.2), 40, f, act)
