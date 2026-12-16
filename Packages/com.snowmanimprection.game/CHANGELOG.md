# Changelog

## 0.4.0 - 2026-12-16
- Snowman player model with mitten hands and stick arms (sample "Snowman Player").
- `SnowmanAvatar` + `MittenInput`: grip closes the mitten; thumbs on X/A (Quest) and D-pad down/A (Steam Frame).
- Mitten pose syncs over the network (`NetPlayer.avatar`, 4 extra bytes on the pose message; older builds ignore them).
- Setup menu: Tools > Snowman Imprection > Add Snowman To Selected Player / Create Remote Snowman Prefab.
- Now depends on the Input System (com.unity.inputsystem 1.7.0).

## 0.3.0 - 2026-12-16
- Snowman Map v5 (mines entrance moved to the cliff wall).

## 0.2.0 - 2026-12-16
- Snowman Map v4. ShardBorn faster run (21.4 m/s). Targets Unity 2022.3.

## 0.1.0 - 2026-12-16
- First package: arm locomotion, multiplayer + voice chat, Snowman Map v3, ShardBorn (run fix), Singularity.
