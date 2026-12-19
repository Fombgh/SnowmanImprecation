"""Preview renders (Cycles, CPU). python render.py out/Imprecator_pc.blend previews"""
import sys, os, math, bpy
from mathutils import Vector
blend, outdir = sys.argv[1], sys.argv[2]
SIZE = int(sys.argv[3]) if len(sys.argv) > 3 else 900
bpy.ops.wm.open_mainfile(filepath=blend)
os.makedirs(outdir, exist_ok=True)
sc = bpy.context.scene; rig = bpy.data.objects['Imprecator']
sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 48; sc.cycles.use_denoising = True
sc.render.resolution_x, sc.render.resolution_y = SIZE * 3 // 4, SIZE
sc.view_settings.view_transform = 'AgX'; sc.view_settings.look = 'AgX - Medium High Contrast'
w = bpy.data.worlds.new('W'); sc.world = w; w.use_nodes = True
w.node_tree.nodes['Background'].inputs['Color'].default_value = (.035, .033, .04, 1)
w.node_tree.nodes['Background'].inputs['Strength'].default_value = 1
def light(name, kind, loc, energy, size=5, color=(1, 1, 1)):
    l = bpy.data.lights.new(name, kind); l.energy = energy; l.color = color
    if kind == 'AREA': l.size = size
    o = bpy.data.objects.new(name, l); sc.collection.objects.link(o); o.location = loc
    o.rotation_euler = (Vector((0, 0, 7)) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler(); return o
light('Key', 'AREA', (-14, -22, 20), 40000, 12)
light('Rim', 'AREA', (16, 18, 14), 30000, 10, (.75, .82, 1))
light('Fill', 'AREA', (18, -16, 4), 6000, 10, (1, .9, .85))
floor = bpy.data.meshes.new('Floor'); floor.from_pydata([(-80, -80, 0), (80, -80, 0), (80, 80, 0), (-80, 80, 0)], [], [(0, 1, 2, 3)])
fm = bpy.data.materials.new('F'); fm.use_nodes = True; fm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (.05, .05, .06, 1)
floor.materials.append(fm); fo = bpy.data.objects.new('Floor', floor); sc.collection.objects.link(fo)
# Cycles ignores backface culling: hide the outline shell's near side so it reads like the game (single-sided)
om = bpy.data.materials['Imprecator_Outline']; nt = om.node_tree
geo = nt.nodes.new('ShaderNodeNewGeometry'); tr = nt.nodes.new('ShaderNodeBsdfTransparent'); mx = nt.nodes.new('ShaderNodeMixShader')
out = nt.nodes['Material Output']; bsdf = nt.nodes['Principled BSDF']
nt.links.new(geo.outputs['Backfacing'], mx.inputs[0]); nt.links.new(bsdf.outputs[0], mx.inputs[1]); nt.links.new(tr.outputs[0], mx.inputs[2])
nt.links.new(mx.outputs[0], out.inputs['Surface'])
for mname in ('Imprecator_Cloak', 'Imprecator_Lining'):
    m = bpy.data.materials[mname]; nt = m.node_tree; geo = nt.nodes.new('ShaderNodeNewGeometry'); tr = nt.nodes.new('ShaderNodeBsdfTransparent')
    mx = nt.nodes.new('ShaderNodeMixShader'); out = nt.nodes['Material Output']; bsdf = nt.nodes['Principled BSDF']
    nt.links.new(geo.outputs['Backfacing'], mx.inputs[0]); nt.links.new(bsdf.outputs[0], mx.inputs[1]); nt.links.new(tr.outputs[0], mx.inputs[2])
    nt.links.new(mx.outputs[0], out.inputs['Surface'])
cam = bpy.data.objects.new('Cam', bpy.data.cameras.new('Cam')); sc.collection.objects.link(cam); sc.camera = cam
def shot(name, action, t, pos, target, lens=50):
    rig.animation_data.action = bpy.data.actions[action]; sc.frame_set(int(round(t * 30)) + 1)
    cam.location = pos; cam.data.lens = lens
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(outdir, name + '.png'); bpy.ops.render.render(write_still=True)
which = sys.argv[4].split(',') if len(sys.argv) > 4 else None
SHOTS = {
    'front': ('RestPose', 0, (0, -42, 8.5), (0, 0, 7.9), 45),
    'three_quarter': ('Idle', 1.0, (-24, -30, 11), (0, 0, 7.6), 45),
    'back': ('Idle', 2.0, (14, 36, 9), (0, 0, 7.6), 45),
    'back_close': ('RestPose', 0, (0, 20, 11), (0, 0, 10), 50),
    'face': ('Idle', 0.5, (1.5, -9.5, 11.6), (0, -.6, 12.2), 60),
    'head': ('Idle', 0.5, (-3.5, -12, 13.5), (0, 0, 13.0), 55),
    'walk': ('Walk', 0.6, (-30, -26, 9), (0, 0, 7.6), 45),
    'judgement_raise': ('Judgement', 1.1, (-16, -36, 10), (0, 0, 8.6), 40),
    'judgement_point': ('Judgement', 2.0, (-22, -30, 9), (0, 0, 7.6), 45),
    'hat_tip_close': ('HatTip', 1.2, (-9, -16, 13), (0, 0, 12.4), 50),
    'hat_tip': ('HatTip', 1.2, (-16, -30, 12), (0, 0, 9.0), 45),
}
for k, v in SHOTS.items():
    if which and k not in which: continue
    shot(k, *v)
