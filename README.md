# Snowman Imprection

VR horror game for Quest 2, 3, 3S and Steam Frame. Gorilla-style arm locomotion; explore, fight or run from monsters.

## What's in this repo

| Folder | What it is |
|---|---|
| `Packages/com.snowmanimprection.game` | **The Unity package.** Scripts, map, monsters. This is what Unity installs. |
| `Server/lobby-server.js` | Lobby server for multiplayer. Runs on a small Linux server or your PC, not in Unity. |
| `SourceArt/` | Blender files, map generator script and preview renders. Not needed in Unity. |
| `Docs/` | Notes: `Multiplayer.md`, `Map.md`, `ShardBorn.md`, `Hoarclaw.md`, `Imprecator.md`. |

## Install in Unity (2022.3 or newer)

1. Install [Git](https://git-scm.com/downloads) on your PC and restart Unity Hub (Unity uses it to download the package).
2. In Unity: **Window > Package Manager > + > Add package from git URL...** and paste:

   ```
   https://github.com/Fombgh/SnowmanImprecation.git?path=/Packages/com.snowmanimprection.game
   ```

3. Unity installs the package, glTFast (needed for the `.glb` monsters), the Input System, XR Plug-in Management and OpenXR.
4. In Package Manager, select **Snowman Imprection > Samples** and click **Import** on:
   - **Snowman Map**: map v5. Import settings (colliders, Point filtering, ASTC) are applied automatically.
   - **ShardBorn**: ShardBorn, his sword and the summon effects.
   - **Hoarclaw**: the ice monster that moves on its arms.
   - **Imprecator**: the god of this universe (model and animations).
   - **Singularity**: sets itself up after import. If it doesn't, run **Tools > Singularity > Set Up**.

The samples are copied into `Assets/Samples/Snowman Imprection/...`, so you can edit them freely.

**If the repository is private**, Unity needs to be signed in to GitHub through Git. The easiest way is to install
[GitHub Desktop](https://desktop.github.com/) and sign in once, or make the repository public in its Settings.

## Quick start: one-click game scene, then press Play

After installing, run **Tools > Snowman Imprection > Build Game Scene**. It sets up the project, imports any missing
samples, then makes `Assets/Scenes/SnowmanImprection.unity`. Press **Play** and it runs, nothing else to set up.

Project setup (also on its own as **Tools > Snowman Imprection > Set Up Project For VR**; it only changes what's
missing and logs each change):

- Input System on (Active Input Handling = Both). If it was off, Unity asks to restart once.
- XR Plug-in Management: **OpenXR** for PC (Quest Link / Air Link / Steam Link, SteamVR, Steam Frame) and Android
  (Quest 2, 3, 3S), started with the game. If you already picked another plug-in (e.g. Oculus) it is kept.
- OpenXR controller profiles: Oculus Touch, Meta Quest Touch Pro / Plus, Valve Index, HTC Vive, Khronos Simple, plus
  Steam Frame if Valve's OpenXR package is installed. **Meta Quest Support** on Android.
- Layers **Player**, **Monster** and **BossOnly** (BossOnly blocks players but not monsters).
- Android for Quest: IL2CPP, ARM64, minimum API 29, internet permission.

The scene:

- the Snowman Map with colliders on every surface (climbable), see-through glass, glowing crystals/lamps/fire/screen,
  night sky, fog, moonlight and realtime lights (no baking needed to play)
- the VR player at the lobby spawn facing the computer: head camera + controllers, arm locomotion, PlayerSize 1.8,
  the snowman with mittens (grip = fingers, X/A = thumbs)
- multiplayer + proximity voice (`Network` object, `NetSettings` asset, remote snowman prefab)
- the lobby computer running Snowman OS (room codes, name, colour, microphone, players, credits)
- ShardBorn and Singularity at their spawn markers (models only, no AI yet), on the Monster layer
- the boss-pen bars and invisible walls on the BossOnly layer
- summon pads on top of the 4 giant crystals (stub: they log and fire an event; no boss spawn yet)

It also builds `Assets/Scenes/SnowmanImprection_BeTheMonster.unity`, the **Be the Monster** mode (join it from the
BE THE MONSTER pedestal in the lobby): a waiting lobby with a voting tower (map, then mode: Regular, Shapeshifter,
Infection), the monster tube and things to do while you wait, and three maps (Foundation, Forest, Cave). One player
is picked to be the monster (Hoarclaw: arm movement and a frost patch, Broodpincer: joystick and a web shot) and
hunts the rest. See [Docs/BeTheMonster.md](Docs/BeTheMonster.md).

**No headset?** Press Play anyway: after a second the keyboard and mouse take over. Click the Game view, mouse looks,
**WASD** walks (Shift runs, Space jumps), **left / right mouse** push the left / right mitten forward (poke computer
keys, grab walls and pull), mouse wheel changes reach, **G** makes fists, **Esc** frees the mouse.

**No lobby server?** When NetSettings' Server Host is `127.0.0.1` and nothing is listening, the game hosts the lobby
itself (`LocalLobbyHost`), so room codes and quick join work on this PC. For other headsets run `Server/lobby-server.js`
and put its address in the NetSettings asset.

Not done yet (never asked for beyond placement): monster AI, boss summoning, opening the heavy boss door. If
Singularity is missing from the scene, run **Tools > Singularity > Set Up** and build the scene again.

### Test on Steam Frame (Play mode in Unity)

1. On the PC: install **Steam** and **SteamVR**. Turn on the Steam Frame, connect it to the PC with Steam Link,
   and wait until SteamVR shows the headset and both controllers.
2. In Unity, run **Tools > Snowman Imprection > Build Game Scene**. Say **Install** when it offers Valve's OpenXR
   Utilities (Steam Frame buttons), and **Restart now** if it asks (only the first time).
3. After the restart, run **Build Game Scene** once more, then open `Assets/Scenes/SnowmanImprection.unity`.
4. Put the headset on and press **Play**. You start in the lobby facing the computer.
   - Grip = close the mitten, D-pad down = left thumb, A = right thumb (X / A if Valve's package isn't installed).
   - Put a hand on the floor or a wall and pull to move; let go mid-swing to jump.
   - Poke the computer keys with your mittens; Up / Down change tabs.
5. Nothing in the headset? Check **Tools > Snowman Imprection > Play Mode Headset** is on **Steam Frame (SteamVR)**,
   and that SteamVR was running before you pressed Play.

### Updating

- Easiest: **Tools > Snowman Imprection > Update Snowman Imprection** (from 0.13.1 on).
- Or: **Window > Package Manager > + > Add package from git URL...** and paste the install URL again. Unity downloads
  the newest version. (The Update button doesn't always notice new commits on a git package.)
- Check what you have with **Tools > Snowman Imprection > About (version)**.
- Then run **Build Game Scene** again. It imports this version's samples (map, snowman, monsters) next to your old
  copies and uses the new ones.

## Player rig (arm locomotion)

Build Game Scene does all of this for you. To build a rig by hand you need an XR plugin first
(**Tools > Snowman Imprection > Set Up Project For VR**, or tick **OpenXR** in **Project Settings > XR Plug-in Management**).

1. Make an empty object `Player` on a new layer called **Player**. Add a **Rigidbody** and **ArmLocomotion**.
2. Put an **XR Origin** (from XR Interaction Toolkit) or your own camera + two tracked controllers under `Player`.
   Tracking origin: **Floor**.
3. On ArmLocomotion, drag in the head camera and both controllers. For hand models, put them **outside** the
   controllers (directly under `Player`) and drag them into Left/Right Hand Visual.
4. **Climbable Layers**: everything except **Player**.
5. Tweak `Jump Multiplier` / `Max Jump Speed` to taste.

Put your hands on anything with a collider and pull; let go mid-swing to launch.

## Snowman player and mittens

1. **Package Manager > Snowman Imprection > Samples > Snowman Player > Import**.
2. If Unity asks to enable the new Input System, say **Yes** (or set **Project Settings > Player > Active Input Handling** to **Both**).
3. Select your `Player` (the one with ArmLocomotion) and run **Tools > Snowman Imprection > Add Snowman To Selected Player**.
   It adds the snowman with `SnowmanAvatar` + `MittenInput`, wires the head and hand visuals, and links `NetPlayer` if there is one.
4. Multiplayer: **Tools > Snowman Imprection > Create Remote Snowman Prefab**, then drag `Assets/SnowmanImprection/RemoteSnowman.prefab`
   into SnowmanNetwork's **Remote Player Prefab**. On your local `NetPlayer`, use the hand visuals as Left/Right Hand.

Controls (all built in, no Input Actions asset needed):

| | Quest 2 / 3 / 3S | Steam Frame |
|---|---|---|
| Close mitten (fingers) | Grip (analog) | Grip (analog) |
| Close left thumb | X | D-pad down |
| Close right thumb | A | A |

For Steam Frame's own controller layout install Valve's OpenXR Utilities
(`https://github.com/ValveSoftware/Unity.git?path=com.valvesoftware.openxr.utils`) and add **Steam Frame Controller**
to OpenXR's Enabled Interaction Profiles. Without it the Frame pretends to be Touch controllers and the Quest bindings apply.
Your own head is hidden (shadow only) so the hat and carrot don't block your view.
If the mittens sit oddly in your hands, tweak **Hand Position Offset / Hand Rotation Offset** on SnowmanAvatar.

## Multiplayer

See `Docs/Multiplayer.md`. The scripts are already in the package, so skip its "copy Scripts" step.
Create the settings with **Assets > Create > Snowman > Net Settings**, add `SnowmanNetwork` + `VoiceChat`
to a `Network` object, and add `NetPlayer` (Local) to the `Player` rig.

Run the lobby server with `node Server/lobby-server.js` (Node 18+, TCP 7777 / UDP 7778).

## Status

Nothing here has been run on a headset yet. The runtime scripts compile against the Unity 2021.3 API (unchanged in 2022.3);
the editor script and the samples have not been opened in Unity. Send any red Console error back to Claude.

## Credits

- Movement: [Gorilla Locomotion](https://github.com/Another-Axiom/GorillaLocomotion) by Another Axiom (MIT licence).
