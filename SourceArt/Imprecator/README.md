# Imprecator source

The Imprecator, god of this universe. Sculpted, rigged and animated in code (Blender 5.3 as a Python module):

    pip install bpy scikit-image pillow
    python sculpt.py            # body + hands: signed-distance sculpt, marching cubes  -> out/sculpt_*.npz
    python build.py pc          # cloak, hat, pin, teeth, eyes, halo, textures, rig, weights, clips -> out/Imprecator_PCVR.glb
    python build.py quest       #                                                                  -> out/Imprecator_Quest.glb
    python render.py out/Imprecator_pc.blend previews     # Cycles preview renders

Copy the two .glb files to `Packages/com.snowmanimprection.game/Samples~/Imprecator/`.

| File | What it is |
|---|---|
| `layout.py` | Proportions shared by the sculpt and the rig (joint positions, fingers, halo, hat), and `HEIGHT` |
| `sculpt.py` | The muscular body, the realistic skull and jaw, and the hand as distance fields; meshes everything (PC sculpt takes about 3 minutes) |
| `armor.py` | Distance fields for the plate armor: gauntlet, vambrace, pauldron, breastplate, greave |
| `build.py` | Everything else: armor and skull shading (vertex colours), teeth, glowing cracks, eyes, flames, torn cloak + collar, chain, top hat, hat pin, halo, skeleton, skin weights, the 5 clips and the glTF export. Triangle budgets are in `BUDGET` at the top |
| `textures.py` | Cloak texture (front trim, hem band of top hats and eyes, sigil on the back, grime and scorch), the starfield lining and the flame gradient |
| `render.py` | Preview renders. Cycles ignores backface culling, so it hides the cloth's far side the way the game does |

Everything is modelled in design units (head top about 1.73) and scaled so the top of the hat is `HEIGHT` = 15.75 m.
