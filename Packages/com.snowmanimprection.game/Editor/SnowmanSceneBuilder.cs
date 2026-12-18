// Snowman Imprection - Tools > Snowman Imprection > Build Game Scene
// Makes a ready-to-play scene with everything in the package, so you can press Play straight after:
//   * project setup (Set Up Project For VR): Input System on, OpenXR + controller profiles for
//     PC and Quest, layers, Android settings
//   * imports any samples that aren't imported yet (map, snowman player, ShardBorn, Singularity)
//   * the Snowman Map with colliders, a night sky, fog and moonlight
//   * the VR player at the lobby spawn: head camera + controllers (Input System tracking),
//     ArmLocomotion, the snowman with mittens, and hand spheres that press keys
//   * multiplayer: SnowmanNetwork + VoiceChat + NetSettings asset + the remote snowman prefab
//   * the lobby computer on the lobby desk, running Snowman OS (poke the keys with your mittens:
//     room codes, name, colour, microphone, players, credits)
//   * ShardBorn and Singularity standing at their spawn markers (no AI yet). Touching one hurts
//     (DamageDealer), so you can test health, the jumpscare and the respawn
//   * a head flashlight (HeadFlashlight + FlashlightInput: B on Quest, Y on Steam Frame), synced
//   * player health (PlayerStats) and death (PlayerDeath: jumpscare, back to the lobby spawn)
//   * boss-pen bars and invisible walls on the BossOnly layer (block players, not monsters)
//   * summon pads on the 4 giant crystals (stub: logs + an event, no boss spawn yet)
//   * no headset? desktop test controls take over (mouse + WASD), see DesktopTestControls
//   * no lobby server? the game hosts one itself on 127.0.0.1 (LocalLobbyHost)
//   * a BE THE MONSTER pedestal in the lobby, and the Be the Monster scene (see SnowmanSceneBuilder.Modes.cs)
//   * a mirror on the lobby wall right of the computer: see yourself (SnowmanSceneBuilder.Mirror.cs, LobbyMirror)
// Saved to Assets/Scenes/SnowmanImprection.unity and Assets/Scenes/SnowmanImprection_BeTheMonster.unity,
// both added to Build Settings.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using SnowmanImprection.Combat;
using SnowmanImprection.Lobby;
using SnowmanImprection.Locomotion;
using SnowmanImprection.Net;
using SnowmanImprection.Player;
using SnowmanImprection.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

namespace SnowmanImprection.EditorTools
{
    public static partial class SnowmanSceneBuilder
    {
        const string ScenePath = "Assets/Scenes/SnowmanImprection.unity";
        const string OutDir = "Assets/SnowmanImprection";
        const string PendingKey = "SnowmanImprection.BuildScenePending";

        [MenuItem("Tools/Snowman Imprection/Build Game Scene", priority = 0)]
        static void Build()
        {
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Build Game Scene",
                    ScenePath + " already exists. Replace it with a fresh one?", "Replace", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            if (ImportMissingSamples())
            {
                // Samples bring scripts/assets that need importing (and maybe a recompile) first.
                SessionState.SetBool(PendingKey, true);
                EditorApplication.delayCall += Continue;
                return;
            }
            BuildNow();
        }

        [InitializeOnLoadMethod]
        static void ResumeAfterReload()
        {
            if (SessionState.GetBool(PendingKey, false)) EditorApplication.delayCall += Continue;
        }

        static void Continue()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += Continue; return; }
            if (!SessionState.GetBool(PendingKey, false)) return;
            SessionState.EraseBool(PendingKey);
            AssetDatabase.Refresh();
            BuildNow();
        }

        // ------------------------------------------------------------------ samples
        static bool ImportMissingSamples()
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(SnowmanSceneBuilder).Assembly);
            if (info == null) return false;
            bool any = false;
            foreach (var s in UnityEditor.PackageManager.UI.Sample.FindByPackage(info.name, info.version))
            {
                if (s.isImported) continue;
                // Unity refuses to import a sample when an older version's copy of it is in the project,
                // unless told to replace it. Without this flag, updates never brought new models in and
                // the scene kept using the first copy ever imported. The old copy is deleted, just like
                // when you click Update on a sample in the Package Manager window.
                Debug.Log("[Snowman] Importing sample: " + s.displayName + " " + info.version);
                if (s.Import(UnityEditor.PackageManager.UI.Sample.ImportOptions.OverridePreviousImports
                             | UnityEditor.PackageManager.UI.Sample.ImportOptions.HideImportWindow)) any = true;
                else Debug.LogWarning("[Snowman] Could not import sample " + s.displayName + ". Delete Assets/Samples/Snowman Imprection and run Build Game Scene again.");
            }
            if (any) AssetDatabase.Refresh();
            return any;
        }

        static string Find(string namePrefix, string type)
        {
            string filter = namePrefix + (type != null ? " t:" + type : "");
            return AssetDatabase.FindAssets(filter)
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetFileName(p).StartsWith(namePrefix))
                .OrderByDescending(SnowmanSamples.Rank)        // this package version's sample copy first
                .ThenByDescending(p => Path.GetFileName(p))   // then the highest map version
                .FirstOrDefault();
        }

        // ------------------------------------------------------------------ the scene
        static NetPlayer builtRemote;

        static void BuildNow()
        {
            builtRemote = null;
            var snowman = SnowmanPlayerSetup.FindModel();
            if (!snowman) return;

            var setup = SnowmanProjectSetup.Run();
            Directory.CreateDirectory(OutDir);
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            int playerLayer = SnowmanProjectSetup.EnsureLayer(SnowmanProjectSetup.PlayerLayer);
            int monsterLayer = SnowmanProjectSetup.EnsureLayer(SnowmanProjectSetup.MonsterLayer);
            int bossOnlyLayer = SnowmanProjectSetup.EnsureLayer(SnowmanProjectSetup.BossOnlyLayer);
            SnowmanProjectSetup.EnsureLayer(SnowmanProjectSetup.PlayerBodyLayer);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---- night
            var moon = new GameObject("Moonlight").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.62f, 0.72f, 1f);
            moon.intensity = 0.35f;
            moon.shadows = LightShadows.None; // cheap on Quest
            moon.transform.rotation = Quaternion.Euler(35f, -40f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.09f, 0.1f, 0.14f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.035f, 0.045f, 0.07f);
            RenderSettings.fogDensity = 0.006f;
            RenderSettings.skybox = null;
            RenderSettings.sun = moon;
            UseRealtimeLighting();

            // ---- map
            Transform map = null;
            var mapPath = Find("SnowmanMap_v", "Model");
            if (mapPath != null)
            {
                EnsureMapColliders(mapPath);
                var mapGo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(mapPath));
                map = mapGo.transform;
                foreach (var t in mapGo.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, (StaticEditorFlags)~0);
                SnowmanMapImportSettings.ClampLights(mapGo); // in case the map was imported before the light fix
                FixMapMaterials(mapGo, mapPath);
                foreach (var n in new[] { "BossArena_BossOnlyBlockers", "BossArena_BossOnlyBars" })
                {
                    var t = FindDeep(map, n);
                    if (!t) continue;
                    if (n.EndsWith("Blockers")) foreach (var r in t.GetComponentsInChildren<Renderer>()) r.enabled = false;
                    SetLayer(t.gameObject, bossOnlyLayer); // players can't get through, monsters can
                }
            }
            else Debug.LogWarning("[Snowman] Snowman Map sample not found, building the scene without a map.");

            Transform spawn = map ? FindDeep(map, "PlayerSpawn") : null;
            Vector3 spawnPos = spawn ? spawn.position : new Vector3(0, 1, 0);
            Quaternion spawnYaw = Quaternion.identity;
            var compMarker = map ? FindComputerMarker(map) : null;
            if (compMarker)
            {
                var d = Vector3.ProjectOnPlane(compMarker.position - spawnPos, Vector3.up);
                if (d.sqrMagnitude > 0.01f) spawnYaw = Quaternion.LookRotation(d); // start looking at the computer
            }
            if (!map)
            {
                var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
                floor.name = "Floor"; floor.transform.localScale = Vector3.one * 10;
            }

            // ---- player rig, health, multiplayer
            var (player, respawn, settings) = BuildPlayerAndNetwork(spawnPos, spawnYaw, playerLayer);
            new GameObject("Game Mode").AddComponent<GameModeScene>().mode = GameMode.Survival;

            // ---- Survival look: new textures, light + fog per area, the pine forest, webs in the mines,
            //      and FloorRescue on the player (SnowmanSceneBuilder.Survival.cs)
            BuildSurvivalExtras(map, moon, player);

            // ---- lobby computer
            BuildComputer(compMarker, spawnPos);

            // ---- the BE THE MONSTER pedestal (takes you to the Be the Monster scene, same room code)
            BuildLobbyPedestal(compMarker, spawnPos);

            // ---- a real mirror on the lobby wall right of the computer corner (SnowmanSceneBuilder.Mirror.cs)
            BuildLobbyMirror(compMarker, spawnPos);

            // ---- monsters (the Slushcrawler and the Broodpincers have AI; the others are models + hitboxes for now)
            var monsters = new GameObject("Monsters").transform;
            AddHitbox(PlaceMonster(monsters, Find("Singularity_Quest", "Prefab"), map ? FindDeep(map, "BossSpawn_Arena") : null), 40f);
            AddHitbox(PlaceMonster(monsters, Find("ShardBorn_Quest", null), map ? FindFirstStartingWith(map, "MonsterSpawn_") : null), 34f);
            var slushSpawn = map ? (FindDeep(map, "MonsterSpawn_Forest_1") ?? FindDeep(map, "MonsterSpawn_Forest_0")) : null;
            var slush = PlaceMonster(monsters, Find("Slushcrawler_Quest", null), slushSpawn);
            AddSlushcrawler(slush, respawn);
            // An inactive copy that new zombies are cloned from when the Slushcrawler kills someone (infection).
            var slushTemplate = PlaceMonster(monsters, Find("Slushcrawler_Quest", null), slushSpawn);
            if (slushTemplate)
            {
                AddSlushcrawler(slushTemplate, respawn);
                slushTemplate.name = "Slushcrawler (infection template, inactive)";
                slushTemplate.SetActive(false);
                foreach (var sp in new[] { slush, slushTemplate })
                    if (sp && sp.GetComponent<SnowmanImprection.Monsters.SlushcrawlerSpread>() is var spread && spread)
                        spread.zombieTemplate = slushTemplate;
            }
            // 3 more Slushcrawlers down on deep mine level 2 (below The Drop), spread over its rooms
            int deepZombie = 0;
            foreach (var spot in DeepZombieSpots(map, 2, 3))
            {
                var z = PlaceMonster(monsters, Find("Slushcrawler_Quest", null), spot);
                if (!z) continue;
                AddSlushcrawler(z, respawn);
                z.name = "Slushcrawler (Deep 2) " + (++deepZombie);
                var zs = z.GetComponent<SnowmanImprection.Monsters.SlushcrawlerSpread>();
                if (zs) zs.zombieTemplate = slushTemplate;
            }
            // Hoarclaw: model only (no AI or damage yet), in the Mines
            var mineSpawns = map ? map.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("MonsterSpawn_Mines_")).OrderBy(t => t.name).ToList() : new List<Transform>();
            PlaceMonster(monsters, Find("Hoarclaw_Quest", null), mineSpawns.Count > 0 ? mineSpawns[0] : (map ? FindDeep(map, "MonsterSpawn_ShaftBottom") : null));
            // Broodpincer: one spider on each of the 3 deep mine levels (SpiderSpawn_Deep1..3), none on the upper mines
            foreach (var spot in SpiderSpawns(map))
                AddBroodpincer(PlaceMonster(monsters, Find("Broodpincer_Quest", null), spot), spot);
            // A second spider on the deepest level (3), in the room furthest from the landing and the first spider.
            // Its marker is a Patrol_Deep3_* room, so it gets level 3 and never leaves that level.
            var deep3Spider = DeepZombieSpots(map, 3, 1);
            foreach (var spot in deep3Spider)
            {
                var sp = PlaceMonster(monsters, Find("Broodpincer_Quest", null), spot);
                AddBroodpincer(sp, spot);
                if (sp) sp.name = "Broodpincer (Deep 3) 2";
            }
            // 5 Slushcrawlers on the deepest level too, spread out away from the landing and both spiders
            int deep3Zombie = 0;
            foreach (var spot in DeepZombieSpots(map, 3, 5, deep3Spider))
            {
                var z = PlaceMonster(monsters, Find("Slushcrawler_Quest", null), spot);
                if (!z) continue;
                AddSlushcrawler(z, respawn);
                z.name = "Slushcrawler (Deep 3) " + (++deep3Zombie);
                var zs = z.GetComponent<SnowmanImprection.Monsters.SlushcrawlerSpread>();
                if (zs) zs.zombieTemplate = slushTemplate;
            }
            // More zombies in the snowy forest: at the other two forest monster spawns and on open snow far from the tower
            var forestSpots = new List<Transform>();
            foreach (var n in new[] { "MonsterSpawn_Forest_0", "MonsterSpawn_Forest_2" })
            {
                var t = map ? FindDeep(map, n) : null;
                if (t && t != slushSpawn) forestSpots.Add(t);
            }
            forestSpots.AddRange(ForestZombieSpots(map, 3 + 10)); // Anthony (0.32.0): 10 more zombies in the forest
            int forestZombie = 0;
            foreach (var spot in forestSpots)
            {
                var z = PlaceMonster(monsters, Find("Slushcrawler_Quest", null), spot);
                if (!z) continue;
                AddSlushcrawler(z, respawn);
                z.name = "Slushcrawler (Forest) " + (++forestZombie);
                var zs = z.GetComponent<SnowmanImprection.Monsters.SlushcrawlerSpread>();
                if (zs) zs.zombieTemplate = slushTemplate;
            }
            // ---- killed monsters come back at their spawn after a while, once no player is near (MonsterRespawner)
            BuildMonsterRespawner(monsters);
            SetLayer(monsters.gameObject, monsterLayer);

            // ---- ores on the deep mine walls (pickaxe breaks them, they drop ore items and grow back after 5 min)
            BuildOres(map);

            // ---- the NavMesh monsters crawl around on (baked now from the map's colliders)
            BakeMonsterNavMesh();

            // ---- boss summon pads on the giant crystals (stub)
            if (map)
            {
                var pads = new GameObject("Boss Summon Pads (stub)").transform;
                foreach (var t in map.GetComponentsInChildren<Transform>(true))
                {
                    if (!t.name.StartsWith("BossSummon_")) continue;
                    var pad = new GameObject("SummonPad_" + t.name.Substring("BossSummon_".Length));
                    pad.layer = 2; // Ignore Raycast
                    pad.transform.SetParent(pads, false);
                    pad.transform.position = t.position;
                    pad.AddComponent<SphereCollider>();
                    pad.AddComponent<BossSummonPad>().crystal = t.name.Substring("BossSummon_".Length);
                }
            }

            SaveGeneratedMaterials(scene);

            // ---- save + build settings + Android internet
            EditorSceneManager.SaveScene(scene, ScenePath);

            // ---- the Be the Monster scene (its own game mode), then back to the main scene
            BuildMonsterScene(playerLayer);
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            // main scene first (the game starts there), then the other game modes
            var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath && s.path != MonsterScenePath).ToList();
            list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            list.Insert(1, new EditorBuildSettingsScene(MonsterScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
            PlayerSettings.Android.forceInternetPermission = true;

            Selection.activeGameObject = GameObject.Find("Player");
            if (SceneView.lastActiveSceneView) SceneView.lastActiveSceneView.FrameSelected();

            string msg = "Scenes saved to " + ScenePath + " and " + MonsterScenePath + ". Press Play.\n\n" +
                "With a headset: connect it first (Quest Link / Air Link, or SteamVR for Steam Frame).\n" +
                "Without one: click the Game view, mouse looks, WASD walks, left/right mouse push the mittens.\n" +
                "Multiplayer: with no server running the game hosts rooms on this PC. For other headsets run " +
                "Server/lobby-server.js and put its address in " + AssetDatabase.GetAssetPath(settings) + ".";
            if (setup.warnings.Count > 0) msg += "\n\nCheck:\n- " + string.Join("\n- ", setup.warnings);
            if (setup.needsRestart)
            {
                if (EditorUtility.DisplayDialog("Snowman Imprection", msg +
                        "\n\nUnity must restart once to turn on the Input System (the head and hands use it).", "Restart now", "Later"))
                    SnowmanProjectSetup.RestartEditor();
            }
            else EditorUtility.DisplayDialog("Snowman Imprection", msg, "OK");
        }

        // ------------------------------------------------------------------ pieces

        /// The VR player (head, mittens, Gorilla Tag movement, flashlight, health, death) at spawnPos,
        /// and the Network object (multiplayer + voice). Shared by every game mode's scene.
        static (GameObject player, Transform respawn, NetSettings settings) BuildPlayerAndNetwork(Vector3 spawnPos, Quaternion spawnYaw, int playerLayer)
        {
            // ---- player rig
            var player = new GameObject("Player");
            player.layer = playerLayer;
            player.transform.SetPositionAndRotation(spawnPos, spawnYaw);
            var rb = player.AddComponent<Rigidbody>();
            rb.mass = 1f;
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var loco = player.AddComponent<ArmLocomotion>();
            player.AddComponent<XRFloorOrigin>();
            player.AddComponent<DesktopTestControls>(); // only does anything when no headset is running
            var size = player.AddComponent<PlayerSize>();
            player.transform.localScale = Vector3.one * size.size; // preview; PlayerSize applies it in play

            var offset = Child(player.transform, "Camera Offset", playerLayer);
            var camGo = Child(offset, "Main Camera", playerLayer).gameObject;
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.02f; cam.farClipPlane = 900f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.025f, 0.045f);
            camGo.AddComponent<AudioListener>();
            camGo.transform.localPosition = new Vector3(0, 1.6f, 0);
            Track(camGo.AddComponent<TrackedPoseDriver>(), "<XRHMD>/centerEyePosition", "<XRHMD>/centerEyeRotation", "<XRHMD>/trackingState");

            var left = Child(offset, "Left Controller", playerLayer);
            left.localPosition = new Vector3(-0.25f, 1.1f, 0.3f);
            Track(left.gameObject.AddComponent<TrackedPoseDriver>(), "<XRController>{LeftHand}/devicePosition",
                "<XRController>{LeftHand}/deviceRotation", "<XRController>{LeftHand}/trackingState");
            var right = Child(offset, "Right Controller", playerLayer);
            right.localPosition = new Vector3(0.25f, 1.1f, 0.3f);
            Track(right.gameObject.AddComponent<TrackedPoseDriver>(), "<XRController>{RightHand}/devicePosition",
                "<XRController>{RightHand}/deviceRotation", "<XRController>{RightHand}/trackingState");

            loco.head = camGo.transform;
            loco.leftController = left;
            loco.rightController = right;
            loco.climbableLayers = ~(1 << playerLayer);

            var avatar = SnowmanPlayerSetup.AddSnowman(loco);
            foreach (var (t, isLeft) in new[] { (loco.leftHandVisual, true), (loco.rightHandVisual, false) })
            {
                t.gameObject.layer = playerLayer;
                t.position = (isLeft ? left : right).position;
                var kp = t.gameObject.AddComponent<KeyPresser>();
                kp.isLeftHand = isLeft;
                t.GetComponent<SphereCollider>().isTrigger = true;
            }

            // ---- Another Axiom's Gorilla Locomotion (Gorilla Tag movement) does the moving
            loco.climbableLayers = ~((1 << playerLayer) | (1 << 2)); // not yourself, not Ignore Raycast
            AddGorillaLocomotion(player, loco, camGo.transform, playerLayer);

            var localNet = player.AddComponent<NetPlayer>();
            localNet.body = player.transform;
            localNet.head = camGo.transform;
            localNet.leftHand = loco.leftHandVisual;
            localNet.rightHand = loco.rightHandVisual;
            localNet.avatar = avatar;

            // ---- head flashlight: B on Quest, Y on Steam Frame, F with no headset
            var flashlight = camGo.AddComponent<HeadFlashlight>();
            player.AddComponent<FlashlightInput>().flashlight = flashlight;
            localNet.flashlight = flashlight;

            // ---- health + death (jumpscare, then back here)
            var respawn = new GameObject("RespawnPoint").transform;
            respawn.SetPositionAndRotation(spawnPos, spawnYaw);
            player.AddComponent<PlayerStats>();
            var death = player.AddComponent<PlayerDeath>();
            death.spawnPoint = respawn;
            death.defaultScream = AssetDatabase.LoadAssetAtPath<AudioClip>("Packages/com.snowmanimprection.game/Runtime/Resources/SnowmanImprection/JumpscareHit.wav");
            death.sameSoundForEveryJumpscare = true; // every monster's jumpscare plays this sound
            death.disableWhileDead = new Behaviour[] { loco, player.GetComponent<DesktopTestControls>() };

            // ---- multiplayer
            var settings = LoadOrCreateNetSettings();
            // rebuilt (once per Build Game Scene) so other players get the newest snowman
            var remote = builtRemote ? builtRemote : SnowmanPlayerSetup.CreateRemotePrefab(replace: true);
            if (remote && !remote.GetComponent<PlayerStats>())
            {   // prefab from an older Build Game Scene: give it health so other players' hits and health show up
                var path = AssetDatabase.GetAssetPath(remote);
                var root = PrefabUtility.LoadPrefabContents(path);
                root.AddComponent<PlayerStats>();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                PrefabUtility.UnloadPrefabContents(root);
                remote = AssetDatabase.LoadAssetAtPath<NetPlayer>(path);
            }
            builtRemote = remote;
            var netGo = new GameObject("Network");
            var net = netGo.AddComponent<SnowmanNetwork>();
            netGo.AddComponent<VoiceChat>();
            netGo.AddComponent<LocalLobbyHost>(); // no lobby server running? the game hosts one on 127.0.0.1
            var so = new SerializedObject(net);
            so.FindProperty("settings").objectReferenceValue = settings;
            so.FindProperty("remotePlayerPrefab").objectReferenceValue = remote;
            so.ApplyModifiedPropertiesWithoutUndo();
            return (player, respawn, settings);
        }
        static Transform Child(Transform parent, string name, int layer)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.gameObject.layer = layer;
            return t;
        }

        static void Track(TrackedPoseDriver d, string pos, string rot, string state)
        {
            d.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            d.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            d.positionInput = new InputActionProperty(new InputAction("Position", InputActionType.Value, pos, expectedControlType: "Vector3"));
            d.rotationInput = new InputActionProperty(new InputAction("Rotation", InputActionType.Value, rot, expectedControlType: "Quaternion"));
            d.trackingStateInput = new InputActionProperty(new InputAction("Tracking State", InputActionType.Value, state, expectedControlType: "Integer"));
        }

        static NetSettings LoadOrCreateNetSettings()
        {
            var path = Find("NetSettings", "NetSettings");
            if (path == null)
            {
                var guid = AssetDatabase.FindAssets("t:NetSettings").FirstOrDefault();
                if (guid != null) path = AssetDatabase.GUIDToAssetPath(guid);
            }
            if (path != null) return AssetDatabase.LoadAssetAtPath<NetSettings>(path);
            var s = ScriptableObject.CreateInstance<NetSettings>();
            AssetDatabase.CreateAsset(s, OutDir + "/NetSettings.asset");
            return s;
        }

        /// The lobby computer model (Lobby Computer sample) on the map's computer desk, running Snowman OS.
        /// Falls back to the old primitive keyboard if the sample isn't there.
        static void BuildComputer(Transform marker, Vector3 spawnPos, bool withShop = true)
        {
            var path = Find("LobbyComputer", "Model");
            var asset = path != null ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
            if (!asset) { BuildPlaceholderComputer(marker, spawnPos); return; }

            // facing = horizontal direction from the screen towards the player
            Vector3 facing, screenTarget; float deskTop;
            if (marker)
            {
                facing = ScreenNormal(marker) ?? Vector3.ProjectOnPlane(spawnPos - marker.position, Vector3.up).normalized;
                // The map's Lobby_Computer marker sits on its monitor, 1.15 m above the desk top and
                // 2.4 m behind the desk's front edge. Our screen goes 0.75 m in front of it, which puts
                // the keyboard 0.1 m from the desk edge and hides the map's own monitor and keyboard.
                screenTarget = marker.position + facing * 0.75f;
                deskTop = marker.position.y - 1.15f;
            }
            else
            {
                facing = Vector3.back;
                screenTarget = spawnPos + new Vector3(0, 0, 3.5f);
                deskTop = spawnPos.y + 1.25f;
            }
            facing.y = 0; facing.Normalize();

            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            go.name = "Lobby Computer";
            var root = go.transform;
            // Keep the FBX's own root rotation (Unity's axis conversion from Blender). Overwriting it
            // tipped the keyboard over and threw the computer off the desk.
            var importRot = root.localRotation;
            root.SetPositionAndRotation(Vector3.zero, importRot);
            var screen = FindDeep(root, "Screen")?.GetComponent<Renderer>();
            var kbCase = FindDeep(root, "Keyboard_Case")?.GetComponent<Renderer>();
            if (!screen || !kbCase) { Debug.LogWarning("[Snowman] LobbyComputer model is missing Screen or Keyboard_Case."); Object.DestroyImmediate(go); BuildPlaceholderComputer(marker, spawnPos); return; }

            // turn the model so its keyboard side faces the player, then slide it into place
            Vector3 modelFacing = Vector3.ProjectOnPlane(kbCase.bounds.center - screen.bounds.center, Vector3.up).normalized;
            var rot = Quaternion.LookRotation(facing, Vector3.up) * Quaternion.Inverse(Quaternion.LookRotation(modelFacing, Vector3.up));
            Vector3 screenOffset = rot * screen.bounds.center; // model origin = desk top
            root.SetPositionAndRotation(new Vector3(screenTarget.x - screenOffset.x, deskTop, screenTarget.z - screenOffset.z), rot * importRot);

            var os = go.AddComponent<SnowmanOS>();
            os.screen = screen;
            var fontPath = Find("DejaVuSansMono-Bold", "Font");
            if (fontPath != null) os.font = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
            const string matPath = OutDir + "/Materials/SnowmanOS_Unlit.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat) { Directory.CreateDirectory(OutDir + "/Materials"); mat = SnowmanOS.UnlitMaterial(); AssetDatabase.CreateAsset(mat, matPath); }
            os.uiMaterial = mat; // keeps the unlit shader in builds

            MakeComputerSolid(root);
            if (withShop) BuildShopBox(facing, screenTarget, deskTop, os);
        }

        /// Box colliders on the computer's big parts (monitor, speakers, tower...), so it's a solid object you
        /// can lean on and that blocks hands. The keyboard stays as it is: its keys are pressed by touch.
        static void MakeComputerSolid(Transform root)
        {
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var n = r.name;
                if (n.Contains("Key") || n.Contains("key") || n == "Screen" || r.GetComponent<Collider>()) continue;
                var box = r.gameObject.AddComponent<BoxCollider>(); // fits the mesh bounds
                if (box.size.x * box.size.y * box.size.z < 1e-6f) Object.DestroyImmediate(box);
            }
        }

        /// The shop box (Lobby Computer sample), standing on the floor to the LEFT of the computer desk
        /// (as seen by a player facing the screen), door towards the player. The SHOP tab sells from it.
        static void BuildShopBox(Vector3 facing, Vector3 screenPos, float deskTop, SnowmanOS os)
        {
            var path = Find("ShopBox", "Model");
            var asset = path != null ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
            if (!asset) { Debug.LogWarning("[Snowman] ShopBox.fbx not found (Lobby Computer sample). No shop box."); return; }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            go.name = "Shop Box";
            var root = go.transform;
            var importRot = root.localRotation;
            root.SetPositionAndRotation(Vector3.zero, importRot);
            var body = FindDeep(root, "ShopBox_Body")?.GetComponent<Renderer>();
            var door = FindDeep(root, "ShopBox_Door")?.GetComponent<Renderer>();
            if (!body || !door) { Debug.LogWarning("[Snowman] ShopBox model is missing ShopBox_Body or ShopBox_Door."); Object.DestroyImmediate(go); return; }

            // door side towards the player
            Vector3 modelFacing = Vector3.ProjectOnPlane(door.bounds.center - body.bounds.center, Vector3.up).normalized;
            var rot = Quaternion.LookRotation(facing, Vector3.up) * Quaternion.Inverse(Quaternion.LookRotation(modelFacing, Vector3.up));
            // The map desk is 10 m wide with the computer in its middle. Stand the box just past the
            // desk's left end, its front in line with the front of the desk. Floor = desk top - 1.25 m.
            Vector3 playerLeft = Vector3.Cross(Vector3.up, facing).normalized; // facing points at the player, so this is the player's left
            Vector3 centre = rot * body.bounds.center;
            Vector3 target = screenPos + playerLeft * 6.3f + facing * 0.9f;
            root.SetPositionAndRotation(new Vector3(target.x - centre.x, deskTop - 1.25f, target.z - centre.z), rot * importRot);

            // the door moves, so it can't be part of the static (baked) world
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, (StaticEditorFlags)0);

            var shop = go.AddComponent<ShopBox>();
            shop.items = new[]
            {
                new ShopBox.Item { name = "PICKAXE", price = 0, description = "BREAKS ICE AND ROCK", prefab = PickaxePrefab() },
                new ShopBox.Item { name = "TORCH", price = 0, description = "LIGHTS UP THE DARK CAVES", prefab = TorchPrefab() },
            };
            os.shopBox = shop;
            // its own screen with item buttons, so you don't need the computer's SHOP tab
            BuildDispenserScreen(go, facing, os);
        }

        /// Assets/SnowmanImprection/Pickaxe.prefab: the pickaxe model with a Rigidbody and Grabbable.
        static GameObject PickaxePrefab()
        {
            const string prefabPath = OutDir + "/Pickaxe.prefab";
            var path = Find("Pickaxe", "Model");
            var model = path != null ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
            if (!model) return AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = "Pickaxe";
            go.transform.SetPositionAndRotation(Vector3.zero, go.transform.localRotation);
            // the import adds plain mesh colliders; a held, moving pickaxe needs simple solid ones
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            var mf = go.GetComponentInChildren<MeshFilter>();
            if (mf) AddPickaxeColliders(go.transform, mf);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 1.5f; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var g = go.AddComponent<Grabbable>();
            g.grip = FindDeep(go.transform, "Pickaxe_Grip");
            // a weapon: 10 damage per swing that lands on a monster (PickaxeWeapon finds the prong tips itself)
            go.AddComponent<PickaxeWeapon>().damage = 10f;
            // shared with everyone in the room, and can go on your back
            go.AddComponent<SnowmanImprection.Net.NetItem>().kind = "Pickaxe";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            Object.DestroyImmediate(go);
            return prefab;
        }

        /// A capsule along the handle and a box round the head, measured from the mesh so they fit
        /// whatever way and size the FBX came in. The handle is the axis the model sticks out of the
        /// grip unevenly on (0.25 m below, 0.8 m above); the prongs stick out evenly both ways.
        static void AddPickaxeColliders(Transform root, MeshFilter mf)
        {
            var verts = mf.sharedMesh.vertices;
            Vector3 mn = Vector3.one * float.MaxValue, mx = -mn;
            foreach (var v in verts)
            {
                var p = root.InverseTransformPoint(mf.transform.TransformPoint(v));
                mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p);
            }
            int handle = 0; float skew = -1f;
            for (int i = 0; i < 3; i++)
            {
                float k = Mathf.Abs(mx[i] + mn[i]);
                if (k > skew) { skew = k; handle = i; }
            }
            bool up = mx[handle] + mn[handle] > 0;          // which end the head is on
            float lo = up ? mn[handle] : -mx[handle], hi = up ? mx[handle] : -mn[handle];
            float s = (hi - lo) / 1.04f;                     // model is 1.04 m long at scale 1
            Vector3 axis = Vector3.zero; axis[handle] = up ? 1f : -1f;

            var cap = root.gameObject.AddComponent<CapsuleCollider>();
            cap.direction = handle;
            cap.radius = 0.05f * s;
            float c0 = lo, c1 = hi - 0.12f * s;              // handle up to the collar
            cap.height = c1 - c0;
            cap.center = axis * ((c0 + c1) * 0.5f);

            var head = root.gameObject.AddComponent<BoxCollider>();
            Vector3 size = mx - mn; size[handle] = 0.26f * s; // the head: collar + the drooping prongs
            head.size = size;
            Vector3 mid = (mx + mn) * 0.5f; mid[handle] = 0f;
            head.center = mid + axis * (hi - 0.13f * s);
        }

        static void BuildPlaceholderComputer(Transform marker, Vector3 spawnPos)
        {
            Vector3 pos; Vector3 facing; // facing = direction the screen faces (towards the player)
            if (marker)
            {
                pos = marker.position;
                facing = ScreenNormal(marker) ?? Vector3.ProjectOnPlane(spawnPos - pos, Vector3.up).normalized;
            }
            else { pos = spawnPos + new Vector3(0, 1.4f, 3f); facing = Vector3.back; }
            var look = Quaternion.LookRotation(-facing, Vector3.up);

            var root = new GameObject("Lobby Computer").transform;
            root.SetPositionAndRotation(pos, look);

            // screen: dark panel + text, just in front of the map's monitor
            var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
            panel.name = "ScreenPanel";
            Object.DestroyImmediate(panel.GetComponent<Collider>());
            panel.transform.SetParent(root, false);
            panel.transform.localPosition = new Vector3(0, 0, -0.04f);
            panel.transform.localScale = new Vector3(3.15f, 1.8f, 1);
            panel.GetComponent<Renderer>().sharedMaterial = Unlit(new Color(0.01f, 0.02f, 0.035f));

            var text = new GameObject("ScreenText").AddComponent<TextMesh>();
            text.transform.SetParent(root, false);
            text.transform.localPosition = new Vector3(0, 0, -0.06f);
            text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
            text.fontSize = 64; text.characterSize = 0.018f; text.color = new Color(0.6f, 0.95f, 1f);
            text.text = "SNOWMAN IMPRECTION";
            var font = LobbyComputer.DefaultFont();
            if (font) { text.font = font; text.GetComponent<MeshRenderer>().sharedMaterial = font.material; }

            // keyboard on the desk in front of the screen, tilted towards the player
            var kb = new GameObject("Keyboard").transform;
            kb.SetParent(root, false);
            kb.localPosition = new Vector3(0, -1.0f, -1.45f);
            kb.localRotation = Quaternion.Euler(-20f, 0, 0);
            kb.localScale = Vector3.one * 1.8f; // keys sized for the big snowman
            var comp = kb.gameObject.AddComponent<LobbyComputer>();
            comp.screen = text;
            comp.Build();
        }

        /// Where the map's lobby computer is. The FBX has BOTH a desk mesh called "Lobby_Computer" (its
        /// origin is the map origin, outside the lobby) and the marker empty ("Lobby_Computer" or
        /// "Lobby_Computer.001"), so take the one without a mesh, else the computer screen's centre.
        static Transform FindComputerMarker(Transform map)
        {
            foreach (var t in map.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Lobby_Computer") && !t.name.Contains("Screen") && !t.GetComponent<MeshFilter>() && t.childCount == 0)
                    return t;
            foreach (var r in map.GetComponentsInChildren<Renderer>(true))
                if (r.name.Contains("Lobby_ComputerScreen"))
                {
                    var m = new GameObject("Lobby_Computer_Marker").transform;
                    m.SetParent(map, false);
                    m.position = r.bounds.center;
                    return m;
                }
            return null;
        }

        /// Which way the map's computer screen faces, from the screen mesh's normals.
        static Vector3? ScreenNormal(Transform marker)
        {
            var root = marker.root;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.name.Contains("ComputerScreen") || !mf.sharedMesh) continue;
                var normals = mf.sharedMesh.normals;
                if (normals == null || normals.Length == 0) continue;
                Vector3 sum = Vector3.zero;
                foreach (var n in normals) sum += n;
                var w = Vector3.ProjectOnPlane(mf.transform.TransformDirection(sum), Vector3.up);
                if (w.sqrMagnitude > 1e-6f) return w.normalized;
            }
            return null;
        }

        /// The map's spider spawn markers, deep level 1 first. Maps older than 0.15.2 have none: then one spider in the forest.
        /// Spots for zombies on one deep mine level: that level's room markers (Patrol_Deep2_*), picked as far
        /// from where players land (Light_Deep2_Landing / SpiderSpawn_Deep2) and from each other as possible.
        static List<Transform> DeepZombieSpots(Transform map, int level, int count, IEnumerable<Transform> alsoAvoid = null)
        {
            var result = new List<Transform>();
            if (!map) return result;
            string tag = "Deep" + level;
            var rooms = map.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Patrol_" + tag + "_")).OrderBy(t => t.name).ToList();
            if (rooms.Count == 0)
            {
                Debug.LogWarning($"[Snowman] No Patrol_{tag}_* markers in the map: the {count} deep zombies weren't placed.");
                return result;
            }
            var avoid = new List<Vector3>();
            var landing = FindDeep(map, "Light_" + tag + "_Landing") ?? FindDeep(map, "SpiderSpawn_" + tag);
            if (landing) avoid.Add(landing.position);
            var spider = FindDeep(map, "SpiderSpawn_" + tag);
            if (spider && spider != landing) avoid.Add(spider.position);
            if (alsoAvoid != null) foreach (var t in alsoAvoid) if (t) { avoid.Add(t.position); rooms.Remove(t); }
            float Flat(Vector3 a, Vector3 b) { a.y = 0; b.y = 0; return Vector3.Distance(a, b); }
            while (result.Count < count && rooms.Count > 0)
            {
                var best = avoid.Count == 0 ? rooms[0] : rooms.OrderByDescending(r => avoid.Min(a => Flat(a, r.position))).First();
                result.Add(best); rooms.Remove(best); avoid.Add(best.position);
            }
            return result;
        }

        static List<Transform> SpiderSpawns(Transform map)
        {
            var spots = map ? map.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("SpiderSpawn_")).OrderBy(t => t.name).ToList() : new List<Transform>();
            if (spots.Count == 0) spots.Add(map ? FindDeep(map, "MonsterSpawn_Forest_2") : null);
            return spots;
        }

        /// Every monster that can be killed (has MonsterHealth) gets a respawn slot: an inactive copy of it as it
        /// is now (fresh, at its spawn), which MonsterRespawner clones when the monster has been dead a while and
        /// no player is near the spawn. Zombies spawned by infection aren't in the scene yet, so they never respawn.
        static void BuildMonsterRespawner(Transform monsters)
        {
            var live = new List<GameObject>();
            foreach (Transform c in monsters)
                if (c.gameObject.activeSelf && c.GetComponent<SnowmanImprection.Monsters.MonsterHealth>()) live.Add(c.gameObject);
            if (live.Count == 0) return;
            var holder = new GameObject("Monster Respawn Templates (inactive)");
            holder.transform.SetParent(monsters, false);
            holder.SetActive(false); // nothing under here ever wakes up; copies are made from it
            var go = new GameObject("Monster Respawner");
            go.transform.SetParent(monsters, false);
            go.AddComponent<NetEntity>();
            var r = go.AddComponent<SnowmanImprection.Monsters.MonsterRespawner>();
            var slots = new List<SnowmanImprection.Monsters.MonsterRespawner.Slot>();
            foreach (var m in live)
            {
                var copy = Object.Instantiate(m, m.transform.position, m.transform.rotation, holder.transform);
                copy.name = m.name;
                copy.SetActive(false); // so a runtime clone starts asleep and gets its network id before it wakes
                slots.Add(new SnowmanImprection.Monsters.MonsterRespawner.Slot { monster = m, template = copy });
            }
            r.slots = slots.ToArray();
            Debug.Log($"[Snowman] {slots.Count} monsters will respawn when killed.");
        }

        static GameObject PlaceMonster(Transform parent, string assetPath, Transform at)
        {
            if (assetPath == null) return null;
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (!asset) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            if (at) go.transform.SetPositionAndRotation(at.position, Quaternion.Euler(0, at.eulerAngles.y, 0));
            else go.transform.position = new Vector3(parent.childCount * 6f, 0, 20f);
            return go;
        }

        /// Slushcrawler: attacks with its Attack clip when you're in reach (50 damage when the slam lands),
        /// and kills you with a black-background jumpscare. Edit the numbers on SlushcrawlerAttack.
        static void AddSlushcrawler(GameObject monster, Transform lobbySpawn)
        {
            if (!monster) return;
            var dd = monster.AddComponent<DamageDealer>();
            dd.damagePerHit = 50f;
            dd.instantKill = true; // one slam kills
            dd.sourceName = "Slushcrawler";
            var atk = monster.AddComponent<SnowmanImprection.Monsters.SlushcrawlerAttack>();
            atk.damage = 50f;
            atk.oneShot = true;
            atk.dealer = dd;
            var js = monster.AddComponent<SnowmanImprection.Monsters.SlushcrawlerJumpscare>();
            js.scareModel = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(monster)));
            var anim = monster.GetComponentInChildren<Animation>();
            if (anim && anim.GetClip("Idle")) { anim.clip = anim.GetClip("Idle"); anim.playAutomatically = true; }

            // glTFast imports the clips for Mecanim but doesn't save an Animator Controller, so nothing plays
            // through the Animator. MonsterClipPlayer plays the clips directly (Idle, Crawl, Attack, Jumpscare).
            var modelPath = AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(monster));
            var clips = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__")).ToArray();
            if (clips.Length > 0 && !(anim && anim.GetClip("Crawl")))
            {
                var player = monster.AddComponent<SnowmanImprection.Monsters.MonsterClipPlayer>();
                player.clips = clips;
                atk.clipPlayer = player;
            }
            else if (clips.Length == 0) Debug.LogWarning("[Snowman] No animation clips found in " + modelPath + ": the Slushcrawler won't animate.");

            // Chase AI: one headset runs it (NetEntity picks which) and everyone sees the same zombie.
            monster.AddComponent<NetEntity>();
            var agent = monster.AddComponent<UnityEngine.AI.NavMeshAgent>();
            agent.enabled = false; // the AI switches it on once it's standing on the NavMesh (owner headset only)
            agent.radius = 0.5f;
            agent.height = 1.2f;
            var ai = monster.AddComponent<SnowmanImprection.Monsters.SlushcrawlerAI>();
            ai.safeZone = lobbySpawn; // it won't chase you into the lobby, so respawning is safe

            // 20 health (weapons call MonsterHealth.Damage), and killing a player makes a new zombie.
            monster.AddComponent<SnowmanImprection.Monsters.MonsterHealth>().maxHealth = 20f;
            // pickaxe hits: it flinches away from the blow and gets a small dark hole where it was struck
            var react = monster.AddComponent<SnowmanImprection.Monsters.MonsterHitReaction>();
            react.wounds = SnowmanImprection.Monsters.MonsterHitReaction.WoundStyle.DarkHole;
            react.woundSize = 0.06f;
            var spreadC = monster.AddComponent<SnowmanImprection.Monsters.SlushcrawlerSpread>();
            var infectPath = Find("Slushcrawler_Infection_Quest", null);
            if (infectPath != null)
            {
                spreadC.cutscenePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(infectPath);
                spreadC.cutsceneClips = AssetDatabase.LoadAllAssetsAtPath(infectPath).OfType<AnimationClip>()
                    .Where(c => !c.name.StartsWith("__preview__")).ToArray();
            }
            else Debug.LogWarning("[Snowman] Slushcrawler_Infection_Quest not found: kills won't play the infection cutscene.");
        }

        /// Broodpincer: its own AI (BroodpincerAI) crawls over the floor, walls and ceiling of the deep level
        /// it spawned on and never leaves it; it strikes with its pincers for 100 damage (BroodpincerAttack).
        /// The level comes from the spawn marker's name (SpiderSpawn_Deep2 = deep level 2).
        static void AddBroodpincer(GameObject monster, Transform spawn)
        {
            if (!monster) return;
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(monster)));
            var dd = monster.AddComponent<DamageDealer>();
            dd.damagePerHit = 100f;
            dd.sourceName = "Broodpincer";
            dd.onlyWhenArmed = true; // touching its body doesn't hurt, only the pincers do
            dd.armed = false;
            dd.jumpscareModel = modelAsset;
            var atk = monster.AddComponent<SnowmanImprection.Monsters.BroodpincerAttack>();
            atk.damage = 100f;
            atk.dealer = dd;

            // The black-background spider jumpscare, the same as the Slushcrawler's: the view goes black and it
            // lunges at your face playing its Jumpscare clip (through the MonsterClipPlayer added below).
            var js = monster.AddComponent<SnowmanImprection.Monsters.BroodpincerJumpscare>();
            js.scareModel = modelAsset;

            // glTFast saves no Animator Controller: MonsterClipPlayer plays Idle, Walk, Skitter, PincerStrike, Pounce.
            var modelPath = AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(monster));
            var clips = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__")).ToArray();
            var anim = monster.GetComponentInChildren<Animation>();
            if (clips.Length > 0 && !(anim && anim.GetClip("Skitter")))
            {
                var player = monster.AddComponent<SnowmanImprection.Monsters.MonsterClipPlayer>();
                player.clips = clips;
                atk.clipPlayer = player;
            }
            else if (clips.Length == 0) Debug.LogWarning("[Snowman] No animation clips found in " + modelPath + ": the Broodpincer won't animate.");

            monster.AddComponent<NetEntity>();
            var ai = monster.AddComponent<SnowmanImprection.Monsters.BroodpincerAI>();
            ai.level = SpiderLevel(spawn);
            // every now and then it spins a sticky web that slows whoever touches it (and spits them at you in a chase)
            monster.AddComponent<SnowmanImprection.Monsters.BroodpincerWebSpinner>().webMaterial = WebMaterial();

            // 150 health (the pickaxe does 10). No Death clip in the model, so BroodpincerDeath drops it onto its
            // back and curls its legs in. Pickaxe hits make it flinch and leave small bloody holes.
            var hp = monster.AddComponent<SnowmanImprection.Monsters.MonsterHealth>();
            hp.maxHealth = 150f;
            hp.removeAfter = 30f;
            monster.AddComponent<SnowmanImprection.Monsters.BroodpincerDeath>();
            var react = monster.AddComponent<SnowmanImprection.Monsters.MonsterHitReaction>();
            react.wounds = SnowmanImprection.Monsters.MonsterHitReaction.WoundStyle.BloodyHole;
            react.woundSize = 0.07f;
            react.flinchAngle = 18f;
            react.bodyAngle = 6f;
        }

        /// SpiderSpawn_Deep2 -> 2. 0 (= work it out from the nearest room) for any other name.
        static int SpiderLevel(Transform spawn)
        {
            if (!spawn) return 0;
            var m = System.Text.RegularExpressions.Regex.Match(spawn.name, @"Deep(\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }

        /// Bakes the monster NavMesh from the map's colliders and saves it next to the scene.
        internal static void BakeMonsterNavMesh()
        {
            var nav = Object.FindObjectOfType<SnowmanImprection.Monsters.MonsterNavMesh>();
            if (!nav) nav = new GameObject("Monster NavMesh").AddComponent<SnowmanImprection.Monsters.MonsterNavMesh>();
            var data = nav.BuildNow();
            if (!data) { Debug.LogWarning("[Snowman] Could not bake the monster NavMesh; it will be built when you press Play."); return; }
            Directory.CreateDirectory(OutDir);
            const string path = OutDir + "/MonsterNavMesh.asset";
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.AI.NavMeshData>(path)) AssetDatabase.DeleteAsset(path);
            data.name = "MonsterNavMesh";
            AssetDatabase.CreateAsset(data, path);
            nav.data = data;
            EditorUtility.SetDirty(nav);
            Debug.Log($"[Snowman] Baked the monster NavMesh ({data.sourceBounds.size.x:0}x{data.sourceBounds.size.z:0} m) to {path}.");
        }

        [MenuItem("Tools/Snowman Imprection/Bake Monster NavMesh", priority = 2)]
        static void BakeMonsterNavMeshMenu()
        {
            BakeMonsterNavMesh();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }

        /// A trigger box around the monster's body + a DamageDealer, so touching it hurts (edit the numbers on it).
        static void AddHitbox(GameObject monster, float damage)
        {
            if (!monster) return;
            var rends = monster.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) return;
            var b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);
            var box = monster.AddComponent<BoxCollider>();
            box.isTrigger = true;
            var t = monster.transform;
            box.center = t.InverseTransformPoint(b.center);
            var s = t.lossyScale;
            box.size = new Vector3(b.size.x / Mathf.Max(0.0001f, Mathf.Abs(s.x)), b.size.y / Mathf.Max(0.0001f, Mathf.Abs(s.y)),
                b.size.z / Mathf.Max(0.0001f, Mathf.Abs(s.z))) * 0.8f; // a bit inside the outline, so grazing doesn't count
            var dd = monster.AddComponent<DamageDealer>();
            dd.damagePerHit = damage;
        }

        static Material Unlit(Color c)
        {
            Shader sh = null;
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (!sh) sh = Shader.Find("Unlit/Color");
            var m = new Material(sh) { name = "ScreenPanel" };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }

        /// Materials made in code live only in memory; save them so the scene keeps them.
        static void SaveGeneratedMaterials(Scene scene)
        {
            Directory.CreateDirectory(OutDir + "/Materials");
            foreach (var root in scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is not MeshRenderer || r.GetComponent<TextMesh>()) continue;
                    var m = r.sharedMaterial;
                    if (!m || EditorUtility.IsPersistent(m)) continue;
                    var path = OutDir + "/Materials/" + m.name + ".mat";
                    var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (existing) { existing.CopyPropertiesFromMaterial(m); existing.shader = m.shader; r.sharedMaterial = existing; continue; }
                    AssetDatabase.CreateAsset(m, path);
                }
            AssetDatabase.SaveAssets();
        }

        /// GorillaLocomotion.Player with Another Axiom's own default numbers (from their Gorilla Rig prefab).
        /// PlayerSize scales the distances and speeds at runtime.
        static void AddGorillaLocomotion(GameObject player, ArmLocomotion loco, Transform head, int playerLayer)
        {
            var headCol = head.gameObject.AddComponent<SphereCollider>();
            headCol.radius = 0.15f;
            var bodyGo = new GameObject("Body Collider");
            bodyGo.layer = playerLayer;
            bodyGo.transform.SetParent(head, false);
            var bodyCol = bodyGo.AddComponent<CapsuleCollider>();
            bodyCol.radius = 0.15f; bodyCol.height = 0.5f; bodyCol.center = new Vector3(0, -0.4f, 0);

            var rb = player.GetComponent<Rigidbody>();
            rb.useGravity = true;
            rb.constraints = RigidbodyConstraints.FreezeRotation;

            var g = player.AddComponent<GorillaLocomotion.Player>();
            g.headCollider = headCol;
            g.bodyCollider = bodyCol;
            g.leftHandTransform = loco.leftController;
            g.rightHandTransform = loco.rightController;
            g.leftHandFollower = loco.leftHandVisual;   // the mittens stop at walls and floors
            g.rightHandFollower = loco.rightHandVisual;
            g.locomotionEnabledLayers = loco.climbableLayers;
            g.velocityHistorySize = 8;
            g.maxArmLength = 1.5f;
            g.unStickDistance = 1f;
            g.velocityLimit = 0.4f;
            g.maxJumpSpeed = 7.8f;   // was 6.5: survivors run faster (Be the Monster monsters scale on top of this)
            g.jumpMultiplier = 1.25f; // was 1.1
            g.minimumRaycastDistance = 0.05f;
            g.defaultSlideFactor = 0.03f;
            g.defaultPrecision = 0.995f;
        }

        static void SetLayer(GameObject go, int layer)
        {
            if (layer <= 0) return;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        /// Arm locomotion needs a collider on every map surface.
        static void EnsureMapColliders(string mapPath)
        {
            var mi = AssetImporter.GetAtPath(mapPath) as ModelImporter;
            if (!mi || mi.addCollider) return;
            mi.addCollider = true;
            mi.SaveAndReimport();
            Debug.Log("[Snowman] Turned on Generate Colliders for the map so every surface is climbable.");
        }

        /// No light baking: everything is realtime so Play works straight away (bake later for Quest
        /// performance, see the map README). Stops Unity auto-baking a big map in the background.
        static void UseRealtimeLighting()
        {
            const string path = OutDir + "/SnowmanLighting.lighting";
            var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
            if (!ls)
            {
                ls = new LightingSettings { name = "SnowmanLighting", bakedGI = false, realtimeGI = false };
                AssetDatabase.CreateAsset(ls, path);
            }
            Lightmapping.lightingSettings = ls;
        }

        // Map materials from the README: glass see-through, glowing things glow.
        static readonly (string prefix, float strength, bool useTexture)[] Glow =
        {
            ("M_LampGlow", 1.5f, false), ("M_Fire", 1.5f, false), ("M_ComputerScreen", 1f, true),
            ("M_Crystal", 1f, true), ("M_Icon_Crystal", 0.6f, true), ("M_LordImprecator", 0.3f, true),
        };

        static void FixMapMaterials(GameObject map, string mapPath)
        {
            var done = new HashSet<Material>();
            foreach (var r in map.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || !done.Add(m)) continue;
                    var path = AssetDatabase.GetAssetPath(m);
                    if (path == mapPath || !path.EndsWith(".mat")) continue; // embedded in the FBX: read-only
                    bool changed = false;
                    if (m.name.StartsWith("M_Glass")) changed = MakeTransparent(m, 0.25f);
                    else
                        foreach (var g in Glow)
                            if (m.name.StartsWith(g.prefix)) { changed = MakeGlow(m, g.strength, g.useTexture); break; }
                    if (changed) EditorUtility.SetDirty(m);
                }
        }

        static bool MakeGlow(Material m, float strength, bool useTexture)
        {
            if (!m.HasProperty("_EmissionColor") || m.IsKeywordEnabled("_EMISSION")) return false;
            Color baseCol = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            Texture tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
            if (useTexture && tex && m.HasProperty("_EmissionMap"))
            {
                m.SetTexture("_EmissionMap", tex);
                m.SetColor("_EmissionColor", Color.white * strength);
            }
            else m.SetColor("_EmissionColor", baseCol * strength);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return true;
        }

        static bool MakeTransparent(Material m, float alpha)
        {
            if (m.renderQueue >= 3000) return false;
            if (m.HasProperty("_Surface")) // URP Lit
            {
                m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            }
            else if (m.HasProperty("_Mode")) // Built-in Standard: Transparent mode
            {
                m.SetFloat("_Mode", 3);
                m.SetOverrideTag("RenderType", "Transparent");
                m.DisableKeyword("_ALPHATEST_ON"); m.DisableKeyword("_ALPHABLEND_ON"); m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            }
            else return false;
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            foreach (var prop in new[] { "_BaseColor", "_Color" })
                if (m.HasProperty(prop)) { var c = m.GetColor(prop); c.a = alpha; m.SetColor(prop, c); }
            return true;
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            foreach (Transform c in t) { var r = FindDeep(c, n); if (r) return r; }
            return null;
        }

        static Transform FindFirstStartingWith(Transform root, string prefix)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith(prefix)) return t;
            return null;
        }
    }
}
