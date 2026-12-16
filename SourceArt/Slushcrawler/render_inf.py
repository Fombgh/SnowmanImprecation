import bpy, sys, os, math
from mathutils import Vector
blend, outdir = sys.argv[1], sys.argv[2]
os.makedirs(outdir, exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=blend)
sc = bpy.context.scene
sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"
sc.cycles.samples = int(os.environ.get("SAMPLES", "8")); sc.cycles.use_denoising = True
sc.render.resolution_x = int(os.environ.get("RX", "560")); sc.render.resolution_y = int(os.environ.get("RY", "400"))
sc.view_settings.view_transform = "AgX"
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.02, 0.025, 0.04, 1)
bpy.ops.mesh.primitive_plane_add(size=10, location=(0, 0, -0.001))
gm = bpy.data.materials.new("G"); gm.use_nodes = True
gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.09, 0.1, 0.12, 1)
bpy.context.active_object.data.materials.append(gm)
def light(name, loc, energy, size, color=(1, 1, 1)):
    l = bpy.data.lights.new(name, "AREA"); l.energy = energy; l.size = size; l.color = color
    o = bpy.data.objects.new(name, l); sc.collection.objects.link(o); o.location = loc
    o.rotation_euler = (Vector((0, -0.7, 0.2)) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
light("Key", (-1.6, -2.2, 2.2), 130, 1.5, (1, 0.95, 0.9)); light("Rim", (1.4, 1.2, 1.4), 140, 1.0, (0.55, 0.7, 1))
light("Fill", (2.0, -1.8, 0.8), 30, 1.5, (0.7, 0.8, 1))
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = float(os.environ.get("LENS", "35"))
loc = Vector(tuple(float(x) for x in os.environ.get("CAM", "-2.4,-1.9,1.3").split(","))); tgt = Vector(tuple(float(x) for x in os.environ.get("TGT", "0,-0.75,0.2").split(",")))
cam.location = loc; cam.rotation_euler = (tgt - loc).to_track_quat("-Z", "Y").to_euler()
objs = {"Slushcrawler": "", "Victim": "_victim", "Newborn": "_newborn"}
for clip, frames in [(c.split(":")[0], [int(v) for v in c.split(":")[1].split("/")]) for c in os.environ["CLIPS"].split(",")]:
    for on, suf in objs.items():
        o = bpy.data.objects[on]
        for tr in o.animation_data.nla_tracks: tr.mute = True
        o.animation_data.action = bpy.data.actions[clip + suf]
    for f in frames:
        sc.frame_set(f)
        sc.render.filepath = os.path.join(outdir, f"{clip}_{f:03d}.png")
        bpy.ops.render.render(write_still=True)
