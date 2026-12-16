# Snowman Imprection

VR horror game for Quest 2, 3, 3S and Steam Frame. Gorilla-style arm locomotion; explore, fight or run from monsters.

## What's in this repo

| Folder | What it is |
|---|---|
| `Packages/com.snowmanimprection.game` | **The Unity package.** Scripts, map, monsters. This is what Unity installs. |
| `Server/lobby-server.js` | Lobby server for multiplayer. Runs on a small Linux server or your PC, not in Unity. |
| `SourceArt/` | Blender files, map generator script and preview renders. Not needed in Unity. |
| `Docs/` | Notes: `Multiplayer.md`, `Map.md`, `ShardBorn.md`, `Hoarclaw.md`. |

## Install in Unity (2022.3 or newer)

1. Install [Git](https://git-scm.com/downloads) on your PC and restart Unity Hub (Unity uses it to download the package).
2. In Unity: **Window > Package Manager > + > Add package from git URL...** and paste:

   ```
   https://github.com/Fombgh/SnowmanImprecation.git?path=/Packages/com.snowmanimprection.game
   ```

3. Unity installs the package and glTFast (needed for the `.glb` monsters).
4. In Package Manager, select **Snowman Imprection > Samples** and click **Import** on:
   - **Snowman Map**: map v5. Import settings (colliders, Point filtering, ASTC) are applied automatically.
   - **ShardBorn**: ShardBorn, his sword and the summon effects.
   - **Hoarclaw**: the ice monster that moves on its arms.
   - **Singularity**: sets itself up after import. If it doesn't, run **Tools > Singularity > Set Up**.

The samples are copied into `Assets/Samples/Snowman Imprection/...`, so you can edit them freely.

**If the repository is private**, Unity needs to be signed in to GitHub through Git. The easiest way is to install
[GitHub Desktop](https://desktop.github.com/) and sign in once, or make the repository public in its Settings.

## Quick start: one-click game scene

After installing, run **Tools > Snowman Imprection > Build Game Scene**. It imports any missing samples, then makes
`Assets/Scenes/SnowmanImprection.unity` with:

- the Snowman Map (colliders on), night sky, fog and moonlight
- the VR player at the lobby spawn: head camera + controllers, arm locomotion, the snowman with mittens
- multiplayer + proximity voice (`Network` object, `NetSettings` asset, remote snowman prefab)
- the lobby computer by the desk: poke the keys with your mittens to type a room code, JOIN, QUICK, LEAVE, MIC and volumes
  (it quick-joins a public room when the game starts)
- ShardBorn and Singularity standing at their spawn markers (models only, no AI yet)

Then, once per project: tick **OpenXR** in **Project Settings > XR Plug-in Management** (PC / Steam Frame tab, and Android
for Quest), and put your lobby server's address in the NetSettings asset (**Server Host**). If Singularity is missing
from the scene, run **Tools > Singularity > Set Up** and build the scene again.

### Updating

When something changes here, open Package Manager, select Snowman Imprection and click **Update**
(or delete the `com.snowmanimprection.game` entry from `Packages/packages-lock.json` to force a re-download).
Samples are copies, so re-import a sample to get its new version (this overwrites changes you made to that copy).

## Player rig (arm locomotion)

You need an XR plugin first: **Project Settings > XR Plug-in Management**, tick **OpenXR** (PC VR / Steam Frame)
and **Oculus** or **OpenXR** for Android (Quest).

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
