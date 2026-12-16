# ShardBorn notes for the game

Files (in the ShardBorn sample): `ShardBorn_PCVR.glb`, `ShardBorn_Quest.glb`, `ShardBorn_Sword_PCVR.glb`,
`ShardBorn_Sword_Quest.glb`, `ShardBorn_SummonFX.glb`. Unity imports .glb through glTFast (installed with the package).

- Height: 10.5 m to the horn tips. Leave import scale at 1.
- Animations include `Run`, `RunUnarmed`, `DrawSword`, `SheatheSword`, `Summon`. Animations play in place, so move him from script.
- Run speed: move him at about 21.4 m/s during the run so his feet don't slide.
- Sword follows the bone `weaponR`. Trail markers: `trailBase`, `trailTip`.
- `DrawSword`: attach `weaponR` to his hand at 0.50 s. `SheatheSword`: attach it to `sheathSocket` at 0.82 s.

## Summon (10 s, start the character and `ShardBorn_SummonFX` together)

| Time | Trigger |
|---|---|
| 3.3 s | Show him and play the explosion |
| 3.9 s | Core ignites |
| 6.42 s | Visor turns on |
| 6.96 s | Move the sword to his hand |
| 7.75 s | Sword slam |

VR tips: no camera shake (use controller vibration and a deep sound at 3.3 s and 7.75 s), play a sound from the sigil so
players turn towards it, start players at least 17 m away, and add a flash warning / reduced-flash option.
