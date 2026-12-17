# Preview: shop box left of the lobby computer, door open with the pickaxe inside, next to the 1.8x snowman.
import math, sys, bpy
from mathutils import Vector
D = "/mnt/project-files/lobby-computer/"
OUT = sys.argv[sys.argv.index("--out") + 1] if "--out" in sys.argv else D + "previews/"
sys.argv += ["--only", "none"]
exec(open("/home/user/lc/render_previews.py").read().replace("for n in only:", "for n in []:"))
names = ["ShopBox", "ShopBox_Body", "ShopBox_Lamp", "ShopBox_LampBase", "ShopBox_ReadyLight", "ShopBox_Door", "ShopBox_Door2", "ShopBox_ItemSpawn", "Pickaxe", "Pickaxe_Grip"]
bpy.ops.wm.append(directory=D + "ShopBox.blend/Object/", files=[{"name": n} for n in names])
box = bpy.data.objects["ShopBox"]
box.location = (-7.0, -1.2, 0); box.rotation_euler = (0, 0, math.radians(15))
OPEN = "--closed" not in sys.argv
LIFT = float(sys.argv[sys.argv.index("--lift") + 1]) if "--lift" in sys.argv else (1.18 if OPEN else 0.0)
A, B = bpy.data.objects["ShopBox_Door"], bpy.data.objects["ShopBox_Door2"]
A.location.z += LIFT; B.location.z += max(0.0, LIFT - (0.61 - 0.07))   # same rule as ShopBox.cs
TAG = sys.argv[sys.argv.index("--tag") + 1] if "--tag" in sys.argv else ("" if OPEN else "_closed")
pk = bpy.data.objects["Pickaxe"]
bpy.context.view_layer.update()
sp = bpy.data.objects["ShopBox_ItemSpawn"].matrix_world
pk.matrix_world = sp @ __import__("mathutils").Matrix.Rotation(math.radians(90), 4, "Z")
pk.hide_render = LIFT <= 0
# the new snowman's textures live in the package sample
for im in bpy.data.images:
    if im.filepath.startswith("/home/user/work/tex/"):
        im.filepath = "/home/user/repo/Packages/com.snowmanimprection.game/Samples~/SnowmanPlayer/Textures/" + im.filepath.split("/")[-1]; im.reload()
# snowman stands between the box and the computer
arm.location = (-4.3, -3.3, 0.1 * 1.8); arm.rotation_euler = (0, 0, math.radians(200))
bpy.data.lights["Lamp"].energy = 900
bpy.data.objects["Lamp"].location = (-5.5, -3, 5.5)
shots = {"shop_overview": ((-1.0, -11.0, 4.6), (-4.6, -0.8, 1.4), 26), "shop_open": ((-6.2, -5.8, 2.4), (-7.0, -1.2, 1.25), 30), "shop_side": ((-3.6, -3.4, 3.4), (-7.0, -1.2, 1.3), 30)}
only = sys.argv[sys.argv.index("--shots") + 1].split(",") if "--shots" in sys.argv else list(shots)
head.hide_render = body.hide_render = False
for n in only:
    loc, tgt, lens = shots[n]
    scn.camera = cam(n, loc, tgt, lens)
    scn.render.filepath = OUT + n + TAG + ".png"
    bpy.ops.render.render(write_still=True); print("rendered", n)
