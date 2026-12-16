# Snowman Imprection – Map v3

## Files
- `SnowmanMap_v3.blend`: Blender 5.0 file with the textures packed inside.
- `SnowmanMap_v3.fbx`: Unity-ready export with meshes, marker empties and lights.
- `Textures/`: all textures (`T_*.png`), including the new green and purple crystals and the 4 crystal pictures.
- `previews/`: renders. `build_map_v3.py` is the generator script. `old_v2/` holds the previous version.

## Layout
- **Lobby** (the box on top of the tower) is where players spawn. It has wood-panelled walls, windows with glass on 3 sides, a fireplace with the Lord Imprecator portrait, couches and a rug, a computer desk in the NE corner (the screen shows the headset icon), bookshelves, tables, hanging lamps and crates. Players climb up the shaft from the ground and come in through the railing opening in the floor. The east door leads to the balcony and the scaffold down to the ground.
- **Hole to the mines**: a rough hole in the west wall of the lobby leads into a timbered tunnel and then into the mountain.
- **The Mines** are inside the mountain: 2 levels, 14×18 hallways, with 4 ladder holes between the levels. Every square is reachable and there are no dead ends.
  - Level 1: Blue Safe Room (west), Boss Antechamber (north end), Cave Antechamber (south end).
  - Level 2: Red Lair (monster spawn) and Blue Cavern.
- **Heavy boss door**: a closed wood and iron door at the north end. The door is its own object (`BossDoor`, hinge marker `BossDoor_Hinge`) so it can be animated open later.
- **Boss arena** (behind the door): about 90 × 86 m and 64 m tall. The tunnel opens onto a high ledge, with climb-back ledges on the wall below it. There are 4 huge climbable pillars, rubble, and red crystals on the ceiling.
  - **Boss-only escape pens** (NW, NE, W) sit behind floor-to-ceiling iron bars with 0.5 m gaps, so the boss can go in but players can't. Each pen has a `BossRetreat_*` marker.
  - `BossArena_BossOnlyBlockers` (pink, see-through) is an invisible wall: turn its renderer off in Unity, put it on a layer that collides with players but not the boss, and do the same with `BossArena_BossOnlyBars`.
- **Giant crystal cave** (south end): about 90 × 86 m and 68 m tall, with crystals on the floor, walls and ceiling.
  - 4 giant climbable crystals (Blue, Red, Green, Purple), 30 m tall with flat tops. Each has a `BossSummon_<Color>` marker on top, ready for the summon trigger.
  - A pedestal in the centre with a picture of each crystal, each one angled towards its crystal.

## Unity import (Quest)
1. Put the FBX and the `Textures` folder in `Assets/Maps/SnowmanMap/`.
2. FBX settings: Generate Colliders ON (everything is climbable), Import Lights ON, then extract the materials.
3. Pixel textures (StoneWall, MineRock, Granite, Dirt, Wood, all crystals): Filter **Point**. Photo textures: Bilinear. Use ASTC 6x6 and Wrap Repeat for both.
4. Materials: `M_Glass` → Transparent, alpha about 0.25. Crystals, fire, lamps, screen and pictures → turn Emission on.
5. Mark the map Static and bake the lighting. There are 22 lights from the FBX: bake them and keep only 1 or 2 realtime lights on Quest.
6. The whole map is about 63k triangles, which is fine for Quest 2.

## Markers
`PlayerSpawn` (lobby), `Lobby_Computer`, `Lobby_ToMines`, `Exit_Balcony`, `Patrol_L1_*`/`Patrol_L2_*`, `ClimbHole_*`, `SafeZone_*`, `MonsterSpawn_*`, `BossDoor_Hinge`, `BossSpawn_Arena`, `BossRetreat_NW/NE/W`, `BossSummon_Blue/Red/Green/Purple`, `CrystalCave_Pedestal`.
