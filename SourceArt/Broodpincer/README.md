# Broodpincer source

`Broodpincer.blend` is the PC VR model with its rig, textures (packed) and all 9 animations. See `Docs/Broodpincer.md` for using him in the game.

To rebuild from scratch (made with Blender 5.3.1 as a Python module):

    pip install bpy numpy scipy scikit-image opencv-python xatlas
    python mesh.py                        # low-poly parts from the sculpt
    python bake.py pc:2048 quest:1024     # UVs and textures
    python build.py pc blend              # rig, animations, .glb and .blend
    python build.py quest

Everything is written to `out/`. `sdf.py` holds the sculpt, sizes and triangle budgets; `anim.py` holds the skeleton and the animations.
