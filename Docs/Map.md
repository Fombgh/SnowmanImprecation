# Snowman Imprection – Map v6

## Files
- `SnowmanMap_v6.blend`: Blender 5.0 file with the textures packed inside.
- `SnowmanMap_v6.fbx`: Unity-ready export with meshes, marker empties and lights.
- `Textures/`: all textures (`T_*.png`), including the new green and purple crystals and the 4 crystal pictures.
- `previews/`: renders. `build_map_v6.py` is the generator script. `old_v2/`, `old_v3/` and `old_v4/` hold earlier versions.

## Layout
- **Lobby** (the box on top of the tower) is where players spawn. It has wood-panelled walls, windows with glass on 3 sides, a fireplace with the Lord Imprecator portrait, couches and a rug, a computer desk in the NE corner (the screen shows the headset icon), bookshelves, tables, hanging lamps and crates. Players climb up the shaft from the ground and come in through the railing opening in the floor. The east door leads to the balcony and the scaffold down to the ground. The lobby has no hole to the mines any more.
- **Mines entrance**: a timber-framed hole cut into the east cliff wall at ground level (marker `Mines_Entrance`), with lanterns and rocks round it. Players walk in from the snowfield. The tunnels, the arena and the cave all sit behind that wall, outside the snowfield.
- **The Drop** (new in v6): the mines entrance hallway opens into a 49 x 56 m cavern, 22 m tall, with a pit under a winch frame. The tunnel on its east side leads up to the upper mines below.
- **Deep levels 1 to 3** (new in v6): jump down the pit to deep level 1, find the next pit on each level (L1 north-east, L2 north-west) to drop further. Each drop is about 22 m, with a ladder beside it to climb back up.
  - Each level has 16 rooms (20 x 20 m, 14 m tall) and 12 m wide, 9 m tall tunnels with loops, so the Broodpincer spider (5.2 m tall, 6.4 m leg span) fits everywhere and players can run circles round it.
  - Dead-end rooms are Ore Pockets, spider Nests (web strands), Collapsed rooms, Flooded rooms and an abandoned Camp with a fire.
  - **Ore spawns**: 237 `OreSpawn_L<level>_<room>_<n>` markers on the room walls, each on a dark rock bump. Deeper levels have more. Spawn ores at these in a future update.
  - Spawns: `SpiderSpawn_Deep1`, `SpiderSpawn_Deep2`, `SpiderSpawn_Deep3` (one Broodpincer per deep level, none on the upper mines), `MonsterSpawn_Mines_A_Deep1` (Hoarclaw), `DeepSpawn_L3`.
- **The Mines** are a branching network of square rock tunnels, like your screenshot, starting at the entrance in the cliff wall.
  - There are 26 junction rooms and 30 tunnels on 2 layers. The tunnels ramp up and down between junctions (up to about 14°), and 2 ladder shafts connect the lower layer to the upper loop.
  - Every tunnel has mine-cart rails, sleepers and timber frames. The whole network sits on a slab of bedrock.
  - The dead-end rooms are side rooms: Blue Grotto (safe zone), Red Grotto (monster spawn), Storage, Mine Cart and Collapsed.
  - Every junction can be reached from the entrance. I checked this with a script.
- **Heavy boss door**: a closed wood and iron door in the tunnel at the north end. The door is its own object (`BossDoor`, hinge marker `BossDoor_Hinge`) so it can be animated open later.
- **Boss arena** (behind the door): about 74 × 78 m and 64 m tall, inside a rock spire. The tunnel opens onto a high ledge, with climb-back ledges on the wall below it. There are 4 huge climbable pillars, rubble, and red crystals on the ceiling.
  - **Boss-only escape pens** (NW, NE, W) sit behind floor-to-ceiling iron bars with 0.5 m gaps, so the boss can go in but players can't. Each pen has a `BossRetreat_*` marker.
  - `BossArena_BossOnlyBlockers` (pink, see-through) is an invisible wall: turn its renderer off in Unity, put it on a layer that collides with players but not the boss, and do the same with `BossArena_BossOnlyBars`.
- **Giant crystal cave** (south end): about 74 × 78 m and 70 m tall, inside a rock spire. The tunnel opens onto a high ledge with climb-back ledges below it, with crystals on the floor, walls and ceiling.
  - 4 giant climbable crystals (Blue, Red, Green, Purple), 30 m tall with flat tops. Each has a `BossSummon_<Color>` marker on top, ready for the summon trigger.
  - A pedestal in the centre with a picture of each crystal, each one angled towards its crystal.

## Unity import (Quest)
1. Put the FBX and the `Textures` folder in `Assets/Maps/SnowmanMap/`.
2. FBX settings: Generate Colliders ON (everything is climbable), Import Lights ON, then extract the materials.
3. Pixel textures (StoneWall, MineRock, Granite, Dirt, Wood, all crystals): Filter **Point**. Photo textures: Bilinear. Use ASTC 6x6 and Wrap Repeat for both.
4. Materials: `M_Glass` → Transparent, alpha about 0.25. Crystals, fire, lamps, screen and pictures → turn Emission on.
5. Mark the map Static and bake the lighting. There are 27 lights from the FBX: bake them and keep only 1 or 2 realtime lights on Quest.
6. The whole map is about 89k triangles, which is fine for Quest 2.

## Markers
`PlayerSpawn` (lobby), `Lobby_Computer`, `Mines_Entrance`, `Exit_Balcony`, `Patrol_*` (one per junction), `ClimbShaft_*`, `SafeZone_*`, `MonsterSpawn_*`, `BossDoor_Hinge`, `BossSpawn_Arena`, `BossRetreat_NW/NE/W`, `BossSummon_Blue/Red/Green/Purple`, `CrystalCave_Pedestal`.
