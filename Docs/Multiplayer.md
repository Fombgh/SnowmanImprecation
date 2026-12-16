# Snowman Imprection multiplayer

Your own multiplayer, no Photon. The game "server" is split across every headset in the room.
A tiny lobby server only matches players by room code and relays packets when two routers
won't link directly. Cross-play: Quest 2, 3, 3S (Android) with Steam Frame and PC VR.

## How the split works

Each headset gets a weight from its device, then scaled by its internet:

| Device | Base share |
|---|---|
| PC VR | 33 |
| Steam Frame | 24 |
| Quest 3 | 19 |
| Quest 3S | 15 |
| Quest 2 | 10 |

* Weight = base x upload speed factor (0.25x to 2x, 4 Mbps = 1x) x ping factor (0.5x to 1.5x, 60 ms = 1x).
* Share = your weight / everyone's weights, so it changes with who is in the room.
* Every shared object (monster, door, trap) is handed to one headset by weighted rendezvous hashing.
  Every headset works out the same answer by itself, and when someone joins or leaves only the
  objects that have to move do move. Tested with 100,000 objects: 32.7 / 23.7 / 18.8 / 14.9 / 9.9 %.
* Every player always runs their own body and hands, so movement never waits on the network.
* Weights are re-checked every 5 seconds and shared when they change by more than 10%.

## Files

| File | What it does |
|---|---|
| `Server/lobby-server.js` | Lobby: room codes, 20 player cap, address exchange, relay, upload test. Node 18+, no packages. |
| `Scripts/SnowmanNetwork.cs` | Main component. Connects, joins rooms, spawns other players, splits the world. |
| `Scripts/PeerCapability.cs` | Device detection and weights. |
| `Scripts/AuthorityBalancer.cs` | Decides which headset runs each shared object. |
| `Scripts/PeerMesh.cs` | Direct UDP links between headsets, relay fallback, reliable messages, ping. |
| `Scripts/LobbyClient.cs` | Talks to the lobby server. |
| `Scripts/NetPlayer.cs` | Syncs body, head, hands (local sends, remote plays back smoothly). |
| `Scripts/NetEntity.cs` | Put on monsters and other shared objects. |
| `Scripts/VoiceChat.cs` | Proximity voice with mic on/off, mic volume, voice volume, noise gate, per-player mute. |
| `Scripts/GameComputerAPI.cs` | One place for the in-game computer to call: type codes, join, mic toggle, volumes, player list. |
| `Scripts/RoomCodes.cs` | Code rules: 3 to 10 letters/numbers, not case sensitive. |
| `Scripts/NetBuffer.cs`, `NetSettings.cs` | Packet read/write, settings asset. |
| `Plugins/Concentus/` | Opus voice codec (pure C#, BSD licence). Copy into `Assets/Plugins/`. |

## Unity setup

1. Copy `Scripts/` to `Assets/Scripts/Net/` and `Plugins/Concentus/` to `Assets/Plugins/Concentus/`.
2. Assets > Create > Snowman > Net Settings. Set `serverHost` to your lobby server address.
3. In the first scene, make an empty `Network` object with `SnowmanNetwork` (drag in the settings)
   and `VoiceChat`.
4. On your player rig (the arm movement rig), add `NetPlayer` set to **Local** and drag in the rig
   root, head camera, left hand and right hand.
5. Make a remote player prefab: body, head and two hand meshes, `NetPlayer` set to **Remote**,
   an `AudioSource` on the head (drag into Voice Source), optional name `TextMesh` and muted icon.
   Drag the prefab into `SnowmanNetwork > Remote Player Prefab`.
6. On each monster add `NetEntity`. Drag its AI scripts / NavMeshAgent into **Owner Only Behaviours**.
   For health etc. implement `INetEntityState`; for player hits call `SendEventToOwner` and handle
   `INetEntityEvents.OnNetEvent`.
7. Player Settings, Android: Internet Access = Require. The mic permission is requested at runtime.
8. Build Android for Quest and Windows/Linux for PC VR / Steam Frame. Same code, same lobby, they play together.

Mic only runs while in a room. Settings save between sessions.

## Running the lobby server

See [Server/README.md](../Server/README.md) for hosting it for real (Docker or systemd, firewall,
bans, reports). For local testing, run `node Server/lobby-server.js` on your PC and leave
`serverHost` at 127.0.0.1 (or the PC's LAN IP for a headset on the same Wi-Fi).

## Release features

* **Editor vs release server**: `NetSettings.serverHost` is used in the editor, `releaseServerHost`
  (your public server) in builds on headsets.
* **Auto-reconnect**: if Wi-Fi drops, the server restarts or the headset wakes from sleep, the game
  reconnects (2 s, doubling up to 60 s) and goes back into the same room. Only one warning is logged
  while no server can be reached.
* **Forced updates**: raise `NetSettings.buildNumber` with each release. Set `MIN_BUILD` on the server
  and older builds show "UPDATE THE GAME" on the computer instead of joining.
* **Block and report** (lobby computer, Players tab): Option 2 blocks a player (hidden and silent for
  you, saved for future sessions, monsters they run still work). Option 3 starts a report, more
  presses change the reason, Enter sends it to `reports.jsonl` on the server.
* **Filters**: the server swaps rude names for SNOWMAN1234 and refuses rude room codes. Add your own
  words in `data/words.txt`.
* **Bans**: add a player's id (from `reports.jsonl`) or IP to `data/bans.json`. Picked up within 30 s,
  and anyone banned who is online is kicked.
* **Abuse protection**: hello required first, message rate limits, connection limit per IP, join and
  report rate limits, relay bandwidth cap, and bad floats (NaN or huge values) in player or monster
  packets are dropped.

## Bandwidth (20 players, worst case)

* Body + hands: about 86 bytes x 20 per second x 19 players = about 33 KB/s up.
* Voice while talking: about 24 kbps x 19 = about 460 kbps up.
* Monsters: only the ones your headset owns.

Fine for home Wi-Fi on a Quest 2.

## Known limits and what is not tested yet

* Compiles against Unity 2021.3 APIs (checked here). It has not yet been run on real headsets.
* The lobby server has automated tests (`cd Server && npm test`): rooms, cap, relay, quick join,
  filters, bans, old builds, reports, flood limits, upload test.
* Other players in your room can see your IP address (headsets link directly). The privacy policy
  template says so.
* Some home or mobile networks block direct links. Those pairs go through the relay
  (capped at 96 KB/s per player) so it still works, just via your server.
* Steam Frame detection is a best guess. If it reads wrong, use `overrideHeadset` in Net Settings.
* Because headsets run the world, a modded client could cheat. Fine for co-op horror, but worth
  knowing before adding competitive features.
* Reliable messages arrive once but not always in order.
