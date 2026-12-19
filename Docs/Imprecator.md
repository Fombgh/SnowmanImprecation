# Imprecator notes for the game

The god of this universe: a towering black figure in a white cloak and a tall white top hat, with a pin of a little
black bowler hat on his chest. Files (in the Imprecator sample): `Imprecator_PCVR.glb` (74,825 triangles, 4.9 MB) and
`Imprecator_Quest.glb` (27,628 triangles, 1.8 MB). Unity imports .glb through glTFast (installed with the package).
Source and rebuild steps: `SourceArt/Imprecator/`.

- Height: 15.75 m to the top of the hat, 1.5x ShardBorn (10.5 m); Singularity is about 9.5 m. Leave import scale at 1.
  The halo's eye floats a little above the hat.
- One skinned mesh, 57 bones, 13 materials. Two textures: the cloak (2048x1024 PC, 1024x512 Quest) and its lining
  (1024x512 / 512x256, used as emission).
- Build: heavy and muscular like Singularity and ShardBorn (human proportions, thick arms and legs, clawed hands).
- Cloak: wrapped around him. A shoulder mantle with a high collar covers his shoulders and upper arms, and under it a
  robe wraps closed round his body, the left flap over the right, opening into a slit below the knees so he can walk.
- Look: black body, two pinprick eyes of light, long white upper fangs hanging
  over a shorter lower row, a tall white top hat tilted to his right, a halo of light with sun
  rays and an all-seeing eye, and a cloak whose inside is a night sky full of stars and open eyes. His sigil (a top hat
  over an eye in a ring of rays) is on the back of the mantle, and a band of little top hats and eyes runs round the hem.
- White outline like the drawings: `Imprecator_Outline` is an inverted shell around the body and hands. It needs
  backface culling ON (glTFast does this, the material is single-sided). Don't make it double-sided or he turns white.
- `Imprecator_Cloak` and `Imprecator_Lining` are the two sides of the cloak, both single-sided.
- Emissive materials (eyes, halo, pin ring, lining) are what make him readable in the dark. Bloom helps a lot on PC.

## Bones worth knowing

| Bone | Use |
|---|---|
| `Head`, `Hand_L`, `Hand_R` | For MonsterRig (Be the Monster) |
| `Index2_R` etc. | Finger tips; the claws follow the second bone of each finger (`Index`, `Middle`, `Ring`, `Pinky`, `Thumb`) |
| `Jaw` | Carries the lower jaw and its teeth (the long upper fangs are on `Head`) |
| `Hat` | Carries the hat (HatTip lifts it). Child of `Head` |
| `Halo` | Carries the halo. Child of `Chest`, so it doesn't swing with the head |
| `CloakBack1-3`, `CloakSide1-2_L/R`, `CloakFront1-2_L/R` | The robe below the waist (children of `Hips`); the front flaps follow his legs in Walk. The mantle follows `Chest` and partly the upper arms, so it lifts when he raises his arms |

## Clips (30 fps, all play in place)

| Clip | Length | Loop | Notes |
|---|---|---|---|
| `Idle` | 4 s | yes | Breathing, slow head tilt, jaw and fingers flexing, cloak and halo sway |
| `Walk` | 2.4 s | yes | Slow, heavy stride. Move him at about 4.4 m/s so his feet don't slide |
| `Judgement` | 3.6 s | no | Raises his right hand high (0.9 s), then points down at the judged (1.6 s to 2.6 s), jaw open |
| `HatTip` | 2.4 s | no | Tips his hat with his right hand; the hat is lifted from 1.0 s to 1.45 s |
| `RestPose` | 2 frames | no | Bind pose |
