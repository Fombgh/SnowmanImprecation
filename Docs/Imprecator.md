# Imprecator notes for the game

The god of this universe: a towering armored figure with a burning skull for a head, in a torn white cloak and a tall
white top hat, with a pin of a little black bowler hat on his chest. Files (in the Imprecator sample):
`Imprecator_PCVR.glb` (257,662 triangles, 13.1 MB) and `Imprecator_Quest.glb` (60,622 triangles, 3.5 MB). The Quest
version is heavy for one character; if it costs too much frame time, put a lower LOD on it in Unity. Unity imports .glb through glTFast (installed with the package).
Source and rebuild steps: `SourceArt/Imprecator/`.

- Height: 15.75 m to the top of the hat, 1.5x ShardBorn (10.5 m); Singularity is about 9.5 m. Leave import scale at 1.
  The halo's eye floats a little above the hat.
- One skinned mesh, 64 bones, 15 materials. Three textures: the cloak (2048x1024 PC, 1024x512 Quest), its lining
  (1024x512 / 512x256, used as emission) and a small flame gradient. Skull, teeth and armor colours are vertex colours.
- Build: heavy and muscular like Singularity and ShardBorn (human proportions, thick arms and legs, clawed hands).
- Cloak: wrapped around him. A shoulder mantle with a high collar covers his shoulders and upper arms, and under it a
  robe wraps closed round his body, the left flap over the right, opening into a slit below the knees so he can walk.
- Look: black body, a tall white top hat tilted to his right, a halo of light with sun
  rays and an all-seeing eye, and a cloak whose inside is a night sky full of stars and open eyes. His sigil (a top hat
  over an eye in a ring of rays) is on the back of the mantle, and a band of little top hats and eyes runs round the hem.
- Head: a realistic skull (charred, aged bone) with glowing cracks (`Imprecator_Embers`), fire-points for eyes, and
  flames bursting out from under the hat brim (`Imprecator_Flames`, alpha-blended, double-sided, emissive).
- Armor: blackened spiked plate (`Imprecator_Armor`, metallic) on the forearms, hands, shoulders, chest and shins, plus a
  heavy chain across the chest that moves with the cloak.
- `Imprecator_Cloak` and `Imprecator_Lining` are the two sides of the cloak, both single-sided.
- Emissive materials (eyes, halo, pin ring, lining) are what make him readable in the dark. Bloom helps a lot on PC.

## Bones worth knowing

| Bone | Use |
|---|---|
| `Head`, `Hand_L`, `Hand_R` | For MonsterRig (Be the Monster) |
| `Index2_R` etc. | Finger tips; the claws follow the second bone of each finger (`Index`, `Middle`, `Ring`, `Pinky`, `Thumb`) |
| `Jaw` | Carries the lower jaw and its teeth (the upper teeth are on `Head`) |
| `Hat` | Carries the hat (HatTip lifts it). Child of `Head` |
| `Flame0-7` | Children of `Head`, in a ring round the skull. Every clip flickers them so the fire moves |
| `Halo` | Carries the halo. Child of `Chest`, so it doesn't swing with the head |
| `CloakBack1-3`, `CloakSide1-2_L/R`, `CloakFront1-2_L/R` | The robe below the waist (children of `Hips`); the front flaps follow his legs in Walk. The mantle follows `Chest` and partly the upper arms, so it lifts when he raises his arms |

## Clips (30 fps, all play in place)

| Clip | Length | Loop | Notes |
|---|---|---|---|
| `Idle` | 4 s | yes | Hunched and heaving, slow head tilt, jaw working, fists clenching |
| `Walk` | 2.4 s | yes | Heavy, stomping stride. Move him at about 4.4 m/s so his feet don't slide |
| `Judgement` | 3.6 s | no | Raises his right hand high (0.9 s), then points down at the judged (1.6 s to 2.6 s), jaw open |
| `HatTip` | 2.4 s | no | Tips his hat with his right hand; the hat is lifted from 1.0 s to 1.45 s |
| `RestPose` | 2 frames | no | Bind pose |
