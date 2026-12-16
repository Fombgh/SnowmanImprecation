# Hoarclaw source

Hoarclaw is sculpted, rigged and animated in code (no .blend). Rebuild with Node 20 or newer:

    npm install
    npm run build

That writes `out/pc.glb` and `out/quest.glb`, the same files as `Hoarclaw_PCVR.glb` and `Hoarclaw_Quest.glb` in the sample.

| File | What it is |
|---|---|
| `build_hoarclaw.mjs` | Shape, fur, ice, skeleton, skin weights and triangle budgets (`LOD` near the end) |
| `clips.mjs` | All animation clips, and the ground speeds that match them |
| `viewer/` | Source of the web viewer: ice shaders and all the effects. For reference, not needed in Unity |
| `previews/` | Renders from the viewer |
