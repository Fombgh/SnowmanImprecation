# Snowman Imprection (Unity package)

Everything for the game that lives inside Unity. See the README at the root of the repository
for how to install it and set up a scene.

| Folder | What's in it |
|---|---|
| `Runtime/Player` | `SnowmanAvatar` poses the snowman (head, body, mittens, stick arms); `MittenInput` reads grip and thumb buttons; `DesktopTestControls` lets you play without a headset (mouse + WASD). |
| `Runtime/Combat` | `PlayerStats` (one player's health, deaths, alive/dead, synced in multiplayer), `DamageDealer` (put on a monster or trap: damage per hit, time between hits, knockback, one-hit kill), `PlayerDeath` (jumpscare, then back to spawn with full health), `HealthUpgrade` (pickup that raises max health for good). |
| `Runtime/Lobby` | The lobby computer: keys you poke with your mittens (room codes, join, mic). |
| `Runtime/Locomotion` | `ArmLocomotion`: gorilla-style movement by pushing off the world with your hands. |
| `Runtime/Networking` | Own multiplayer (no Photon): room codes, headset-shared authority, proximity voice. `LocalLobbyHost` hosts the lobby in-game when no server runs. |
| `Runtime/World` | `BossSummonPad`: stub trigger on top of each giant crystal (boss summon not built yet). |
| `Runtime/Plugins/Concentus` | Opus voice codec (pure C#, BSD licence). |
| `Editor` | **Build Game Scene** (the main scene and the Be the Monster scene), **Set Up Project For VR** (OpenXR, Input System, layers, Android), snowman setup menus, and the map's Quest import settings. |
| `Samples~/SnowmanPlayer` | Snowman player model with mittens (rigged FBX). |
| `Samples~/SnowmanMap` | Map v6 FBX + textures. |
| `Samples~/ShardBorn` | ShardBorn, sword and summon effects (.glb). |
| `Samples~/Hoarclaw` | Hoarclaw, the ice monster that moves on its arms (.glb). |
| `Samples~/Singularity` | Singularity, ready-made with materials, Animator and prefabs. |
| `Samples~/Broodpincer` | Broodpincer, the spider monster (.glb). |
| `Samples~/Imprecator` | Imprecator, the god of this universe (.glb). |

Import the samples from **Window > Package Manager > Snowman Imprection > Samples**.
