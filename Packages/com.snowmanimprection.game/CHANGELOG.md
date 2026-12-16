# Changelog

## 0.8.0 - 2026-12-16
- New monster sample **Slushcrawler** (`Samples~/Slushcrawler`): the snowman player (new look, scarf and hat band) melted into a crawling zombie with a wide, jagged icicle-fanged grin. Its left arm is torn off (splintered stick stump in a torn, icy socket) and its right mitten holds the severed left arm by the broken end, so the left mitten at the far end reaches far in front of it.
- Exported at in-game size to match the 1.8x player (about 0.8 m high, 2.6 m long including the stolen arm; the glTF root carries the 1.8 scale).
- `Slushcrawler_PCVR.glb` (about 21k triangles) and `Slushcrawler_Quest.glb` (about 6.8k): one skinned mesh, 11 bones, clips Idle (2.4 s loop), Crawl (1 s loop, move it at 0.83 m/s), Attack (1.4 s, the slam lands at 0.57 s), Death (2 s) and Rise (3.5 s, a new zombie forms out of a puddle and rips off its own left arm).
- `Slushcrawler_Infection_PCVR.glb` / `_Quest.glb`: the infection cutscene with the zombie, a player snowman and the new zombie. Clip KillPlayer (3.2 s): hooked with the severed arm, dragged down and bitten. Clip PlayerTurns (6 s): the dead player melts and sinks into the puddle, a new Slushcrawler rises from it with its left arm still on, grabs that arm, wrenches it, rips it out of the socket and swings it round to hold it by the broken end. The Rise clip on the main model does the same rise and rip (3.5 s).
- `SlushcrawlerInfection` component (Runtime/Monsters): plays KillPlayer then PlayerTurns, fires onPlayerKilled / onZombieRisen and can spawn a real Slushcrawler prefab where the new one rose.
- Source: `SourceArt/Slushcrawler` (build script, .blend, preview renders).

## 0.5.2 - 2026-12-16
- Snowman Map v5: the four crystal pictures on the crystal-cave pedestal no longer float. Each one is now set into a stone backing plate that rests on the pedestal top, with a stone strut behind it. Re-import the Snowman Map sample (or run Build Game Scene again) to get it.

## 0.5.1 - 2026-12-16
- Snowman Map v5: closed the gap in the cliff wall next to the mines entrance (the rock around the entrance is now wider, deeper and taller, so it overlaps the cliff blocks on both sides). Same file names, so re-import the Snowman Map sample (or run Build Game Scene again) to get it.

## 0.5.0 - 2026-12-16
- **Tools > Snowman Imprection > Build Game Scene**: one click makes a playable scene with the map, night lighting,
  the VR player (camera + controllers, arm locomotion, snowman with mittens), multiplayer + voice, the lobby computer
  and the monsters at their markers. Imports any missing samples first and adds the scene to Build Settings.
- Lobby computer (`LobbyComputer`, `ComputerKey`, `KeyPresser`): poke keys with your mittens to type a room code,
  JOIN, QUICK join, LEAVE, MIC on/off and mic/voice volume. Quick-joins a public room on start by default.
- `XRFloorOrigin`: asks the headset for floor-level tracking.
- Snowman Map v5 re-exported with lights at 1.5 to 20. Map lights are also scaled on import so the brightest is 20 (they came in at up to 25,000). Right-click the map FBX > Reimport to apply it to an already imported map; Build Game Scene also fixes them in the scene.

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
