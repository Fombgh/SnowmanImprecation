# Broodpincer notes for the game

Spider monster: eight giant armored spider legs under a muscular humanoid torso, a spider head with eight glowing eyes,
and long thin arms ending in pincers.

Files (in the Broodpincer sample): `Broodpincer_PCVR.glb` (17,308 triangles) and `Broodpincer_Quest.glb` (8,420 triangles).
Unity imports .glb through glTFast (installed with the package).

- Size: about 5.2 m tall, 6.4 m leg span. Leave import scale at 1. The original snowman is 1.75 m tall.
- 55 bones, 3 skinned meshes (`Body`, `Bristles`, `Eyes`), one material each.
- Animations play in place, so move him from script.

| Clip | Length | Use |
|---|---|---|
| `Idle` | 4 s loop | Breathing, head twitches, pincer clicks |
| `Walk` | 1.5 s loop | Move him at about 1.6 m/s so his feet don't slide |
| `Skitter` | 0.6 s loop | Chase. Move him at about 6.3 m/s |
| `PincerStrike` | 1.9 s | Left pincer snaps shut at 0.53 s, right at 1.17 s |
| `RearUp` | 3.1 s | Threat pose; front legs slam down at 2.42 s |
| `Pounce` | 2.1 s | Leaves the ground at 0.62 s, lands at 1.24 s. The height is in the clip, add only the forward move |
| `WebSpit` | 2 s | Web leaves the mouth from 0.68 s to 1.25 s |
| `Jumpscare` | 1.4 s | Plays in your face when he kills you. The head stays put; `BroodpincerJumpscare` flies the model at the camera |
| `RestPose` | still | Bind pose |

Handy bones: `Pincer_L` / `Pincer_R` and `PincerThumb_L` / `PincerThumb_R` for hits and grabs, `Jaw_L` / `Jaw_R`
(web comes from between them), `Head` for looking at the player, `Tarsus1_L` to `Tarsus4_R` for footsteps.

The web strands, dust and venom drips on the preview page are not in the files; they need to be made in Unity.
## In the game

Build Game Scene places one at each `SpiderSpawn_Deep<n>` marker with `BroodpincerAI`, `BroodpincerAttack`
(100 damage per pincer strike) and `BroodpincerJumpscare`. When he kills you the view goes pure black, he lunges out of
the dark at your face playing `Jumpscare` (aimed at the `EyeCenter` bone, lit from below) and the jumpscare sound plays,
then you respawn. Face distance, start distance, shake and light are editable on the component.
