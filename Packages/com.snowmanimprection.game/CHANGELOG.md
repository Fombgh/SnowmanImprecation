# Changelog

## 0.7.0 - 2026-12-16
- **Release-ready multiplayer.**
  - Auto-reconnect: after a Wi-Fi drop, a server restart or the headset waking from sleep, the game reconnects (2 s, doubling up to 60 s) and goes back into the same room. Only one warning while no server can be reached.
  - `NetSettings.releaseServerHost` (used by builds on headsets; the editor keeps `serverHost`) and `NetSettings.buildNumber` (the server can turn away old builds with `MIN_BUILD`).
  - Block and report: `SnowmanNetwork.SetBlocked` / `ReportPlayer`, `GameComputerAPI.BlockPlayer` / `ReportPlayer`. Blocked players are hidden and silent, saved between sessions by their stable player id.
  - Network floats are checked: NaN, infinity or huge values from a broken or modded client drop the message.
  - The lobby connection counts as lost after 20 s of silence (catches dead Wi-Fi where TCP reports nothing).
- **Snowman OS**: Players tab: 1-9 pick, 0 next page, Option 1 mute, Option 2 block, Option 3 report (press again for another reason, Enter sends). Status bar and Room tab show "UPDATE THE GAME", "BANNED", "RECONNECTING..." or "CAN'T REACH THE SERVER".
- **Lobby server** (`Server/`): hello required first, message and join rate limits, connections per IP cap, name and room code word filter (+ `data/words.txt`), bans (`data/bans.json`, re-read every 30 s), reports (`data/reports.jsonl`), `MIN_BUILD`, stable public player ids, fullest-room-first quick join, per-minute stats log, clean shutdown (players reconnect). Dockerfile, docker-compose, systemd unit, `npm test` (8 tests).
- Docs: `Server/README.md` (hosting), `Docs/Release.md` (release checklist incl. Meta reporting + privacy policy), `Docs/PrivacyPolicy.md` (template).
- Protocol stays 1 and old messages still work; new hello fields (`uid`, `build`) and the `report` message are optional for other servers.

## 0.6.0 - 2026-12-16
- **Lobby computer model** (sample "Lobby Computer"): a wooden computer with mitten-sized keys (0.195 m, 0.23 m apart, sized for the 1.8x snowman), a 3.2 x 1.8 m screen and speakers. Keys: 0-9, A-Z, Backspace, Up, Down, Option 1/2/3 and Enter. Build Game Scene puts it on the lobby desk in front of the map's old monitor.
- **Snowman OS** (`SnowmanOS`, `OSKey`): the computer's screen. Up/Down change tab:
  - Room: type a code, Enter joins it. Option 1 quick join, Option 2 leave, Option 3 random code. Shows your room, players in it, how many people are online and a reminder that Option 1 joins a random public lobby.
  - Name: type a name (up to 12), Enter saves it.
  - Color: Option 1/2/3 pick red/green/blue, 0-9 set the amount, Enter saves, with a little snowman preview. The snow becomes that colour, the mittens a darker shade of it, and the hat the opposite colour (black snowman = white hat, blue snowman = dark red hat). White (9/9/9, the default) is the classic look. Sent to everyone in the room.
  - Microphone: Option 1 mic on/off, Option 2 mic volume, Option 3 voice volume, plus a live mic level meter.
  - Players: everyone in your room with their headset, colour and mic. 1-9 pick a player, Option 1 mutes them, Option 2/3 change page.
  - Credits.
  A status bar (online, room, mic), a footer that says what the keys do on each tab, and short messages like "NAME SAVED!".
- Multiplayer: player colour (`SnowmanNetwork.SetPlayerColor`, new `PlayerLook` message, saved between sessions; older builds ignore it). `GameComputerAPI.PlayerColor`, `OnlineCount`, `Status`.
- Lobby server: the room list reply now carries `online` (everyone connected). Restart the server with the new `Server/lobby-server.js` to get the online count; without it the line is just hidden.
- Run Build Game Scene again to get the new computer. The old primitive keyboard (`LobbyComputer`) is only used if the sample is missing.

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
