# Slushcrawler source

The snowman player model (the new look from `SourceArt/SnowmanPlayer/SnowmanPlayer.blend`, with scarf and hat band) melted into a crawling zombie.

- Left arm torn off at the shoulder: a splintered stick stump in a torn, icy socket.
- The right mitten holds the severed left arm by its broken end, so the left mitten at the far end reaches about 1 m in front of its body.
- Drooping face sliding down its left side, coal-stained tear streaks, a wide jagged grin full of icicle fangs, cold glowing pupils, crushed hat, bent carrot, slipped scarf, meltwater puddle.

Rebuild (Blender 5 as a Python module: `uv venv -p 3.11 && uv pip install bpy`):

    python build_slushcrawler.py ../SnowmanPlayer/SnowmanPlayer.blend out   # use the new-look player blend
    python render_prev.py out/Slushcrawler.blend previews rest

Outputs `Slushcrawler.blend`, `Slushcrawler_PCVR.glb` (about 21k triangles), `Slushcrawler_Quest.glb` (about 6.8k triangles, decimated) and the infection cutscene `Slushcrawler_Infection_PCVR.glb` / `_Quest.glb`.
Everything is modelled at the player model's own size and exported with a 1.8 root scale (GAME_SCALE), to match PlayerSize in game. One skinned mesh with 11 bones:
Root, Body, Tail, Head, EyeCenter (no deform), Stump_L, UpperArm_R, ForeArm_R, Hand_R, SeveredArm, SeveredHand.

Clips (30 fps): Idle 2.4 s loop, Crawl 1 s loop (move the object at 0.83 m/s in game), Attack 1.4 s (slam lands at 0.57 s), Death 2 s, Rise 3.5 s (rises and rips off its own left arm), Jumpscare 1.4 s (rears up into the camera, arm raised).
Infection cutscene: KillPlayer 3.2 s (hook, drag down, three bites) then PlayerTurns 6 s (twitch, melt, sink; a new Slushcrawler named Newborn rises with its left arm on, then rips it off and holds it by the broken end). Use Runtime/Monsters/SlushcrawlerInfection.cs to play them in order.
The arm in every clip is solved with IK and baked to plain keys, so no constraints are needed in Unity.
