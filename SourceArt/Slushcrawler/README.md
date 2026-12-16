# Slushcrawler source

The snowman player model (`SourceArt/SnowmanPlayer/SnowmanPlayer.blend`) melted into a crawling zombie.

- Left arm torn off at the shoulder: a splintered stick stump in a torn, icy socket.
- The right mitten holds the severed left arm by its broken end, so the left mitten at the far end reaches about 1 m in front of its body.
- Drooping face sliding down its left side, coal-stained tear streaks, a sunken maw with icicle teeth, cold glowing pupils, crushed hat, bent carrot, meltwater puddle.

Rebuild (Blender 5 as a Python module: `uv venv -p 3.11 && uv pip install bpy`):

    python build_slushcrawler.py ../SnowmanPlayer/SnowmanPlayer.blend out
    python render_prev.py out/Slushcrawler.blend previews rest

Outputs `Slushcrawler.blend`, `Slushcrawler_PCVR.glb` (about 20k triangles) and `Slushcrawler_Quest.glb` (about 6.4k triangles, decimated). One skinned mesh with 11 bones:
Root, Body, Tail, Head, EyeCenter (no deform), Stump_L, UpperArm_R, ForeArm_R, Hand_R, SeveredArm, SeveredHand.

Clips (30 fps): Idle 2.4 s loop, Crawl 1 s loop (move the object at 0.46 m/s), Attack 1.4 s (slam lands at 0.57 s), Death 2 s.
The arm in every clip is solved with IK and baked to plain keys, so no constraints are needed in Unity.
