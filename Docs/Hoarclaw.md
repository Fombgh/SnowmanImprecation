# Hoarclaw notes for the game

A legless ice monster that moves on its arms. Files (in the Hoarclaw sample): `Hoarclaw_PCVR.glb` (18,261 triangles)
and `Hoarclaw_Quest.glb` (7,302 triangles). Unity imports .glb through glTFast (installed with the package).

- Height: about 3 m to the top of the ice ball. Leave import scale at 1.
- 47 bones, 7 skinned meshes (`Body`, `Fur`, `Ice`, `IceArmor`, `IceHead`, `Skull`, `Eyes`), vertex colours, no textures.
- The head is detached: `iceFloat` carries the skull and trails the body, `headSpin` (its child) spins the ice ball around it.
- `IceArmor` is hidden until its `Grow` blend shape goes up. The DeepFreeze clip animates it.
- Claw tips for hit checks: `tip_thumbL` to `tip_pinkyL`, and the same with `R`.

## Clips

All clips play in place, so move him from script.

| Clip | Length | Loop | Notes |
|---|---|---|---|
| `Idle` | 6 s | yes | Standing on his arms |
| `ArmWalk` | 1.3 s | yes | Move at 1.36 m/s so his hands don't slide |
| `ArmRun` | 0.82 s | yes | Move at 3.44 m/s |
| `Leap` | 1.8 s | yes | About 3.2 m per leap. Speed changes through the clip, see below |
| `ClawSwipe` | 2 s | no | Hits at 0.64 s (right) and 1.18 s (left) |
| `GlacierSlam` | 2.9 s | no | Hands land at 1.33 s: spawn the ground spikes here |
| `BlizzardBreath` | 4.4 s | no | Breath on from 1.1 s to 3.4 s, aimed along the `iceFloat` forward direction |
| `DeepFreeze` | 6 s | no | Armour is full at about 2.2 s and shatters at 4.5 s |
| `RestPose` | 1 s | no | Bind pose |

Leap speed in m/s at clip time `t`:

| Time | Speed |
|---|---|
| 0 to 0.3 s | 0.12 |
| 0.3 to 0.6 s (push off) | 0.12 + 4 x ((t - 0.3) / 0.3)^2 |
| 0.6 to 1.3 s (in the air) | 3.9 - 0.9 x (t - 0.6) / 0.7 |
| 1.3 to 1.55 s (landing) | 0.12 + 2.9 x (1 - (t - 1.3) / 0.25)^2 |
| 1.55 to 1.8 s | 0.12 |

## Not in the .glb

The snow, mist, orbiting ice chunks, ground spikes, breath, frost hand prints, creeping frost and glowing cracks are viewer
effects and still need to be made in Unity. The versions to copy from are in `SourceArt/Hoarclaw/viewer/app.js`.

The ice uses glTF transmission (see-through ice). Not checked in Unity yet: make sure the skull is visible inside the ball, and if
it isn't, give `Hoarclaw_IceHead` a transparent material. On Quest a simple transparent material is also cheaper.
