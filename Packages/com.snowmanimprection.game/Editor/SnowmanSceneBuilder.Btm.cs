// Snowman Imprection - Build Game Scene, part 3: the Be the Monster scene
// One scene holds the waiting lobby and all three maps, far apart (a round teleports everyone to the
// voted map and back), so nothing loads mid-game and late joiners already have every map:
//   * Lobby (around 0,0,0): the Snowman OS computer, the SURVIVAL pedestal back to the main game, and the
//     three Be the Monster boards: the main menu (PLAY = ready, players, round status), the monster
//     selector and the map vote. The round (BtmRound) and the monster roster live on "Be the Monster".
//   * Foundation (1000, 0, 0): SnowmanSceneBuilder.BtmFoundation.cs
//   * Forest (0, 0, 1000):     SnowmanSceneBuilder.BtmForest.cs
//   * Cave (-1000, 0, 0):      SnowmanSceneBuilder.BtmCave.cs
// The player gets the Be the Monster parts on top of the normal rig: BtmLocalPlayer (role, teleports,
// knockdowns), MonsterHands (punch / grab / doors as the monster), JoystickLocomotion (Broodpincer),
// BtmInputReader (sticks, A, grips) and BtmHud.
// Generated meshes and textures are saved under Assets/SnowmanImprection/BtmMeshes and /BtmTextures.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using SnowmanImprection.BeTheMonster;
using SnowmanImprection.Lobby;
using SnowmanImprection.Net;
using SnowmanImprection.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SnowmanImprection.EditorTools
{
    public static partial class SnowmanSceneBuilder
    {
        const string BtmMeshDir = OutDir + "/BtmMeshes";
        const string BtmTexDir = OutDir + "/BtmTextures";

        static readonly Vector3 FoundationOrigin = new Vector3(1000f, 0f, 0f);
        static readonly Vector3 ForestOrigin = new Vector3(0f, 0f, 1000f);
        static readonly Vector3 CaveOrigin = new Vector3(-1000f, 0f, 0f);

        static readonly Dictionary<string, Material> btmMats = new();

        // ------------------------------------------------------------------ the scene
        static void BuildMonsterScene(int playerLayer)
        {
            btmMats.Clear();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory(BtmMeshDir);
            Directory.CreateDirectory(BtmTexDir);

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.16f, 0.1f, 0.11f);
            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            UseRealtimeLighting();

            // ---- lobby
            var lobby = BuildBtmLobby(out var spawnPos, out var spawnYaw, out var lobbySpawns);

            // ---- player (the normal rig) + the Be the Monster parts
            var (player, _, _) = BuildPlayerAndNetwork(spawnPos, spawnYaw, playerLayer);
            new GameObject("Game Mode").AddComponent<GameModeScene>().mode = GameMode.BeTheMonster;
            var joy = player.AddComponent<JoystickLocomotion>();
            joy.enabled = false; // BtmLocalPlayer turns it on for a joystick monster
            player.AddComponent<BtmInputReader>();
            player.AddComponent<BtmLocalPlayer>();
            player.AddComponent<MonsterHands>();
            player.AddComponent<BtmHud>();

            // ---- round, roster, atmosphere
            var game = new GameObject("Be the Monster");
            var round = game.AddComponent<BtmRound>();
            round.lobbySpawns = lobbySpawns;
            var fontPath = Find("DejaVuSansMono-Bold", "Font");
            round.font = fontPath != null ? AssetDatabase.LoadAssetAtPath<Font>(fontPath) : LobbyComputer.DefaultFont();
            var roster = game.AddComponent<MonsterRoster>();
            roster.monsters = new[] { HoarclawDefinition(), BroodpincerDefinition() };
            roster.defaultMonster = 0;
            var atmo = game.AddComponent<BtmAtmosphere>();
            atmo.lobbyAmbient = RenderSettings.ambientLight;
            atmo.lobbyBackground = new Color(0.02f, 0.015f, 0.02f);
            atmo.lobbyViewDistance = 150f;

            // ---- maps
            var beacons = new List<Light>();
            BuildFoundation(FoundationOrigin, beacons);
            BuildForest(ForestOrigin);
            BuildCave(CaveOrigin);
            atmo.beacons = beacons.ToArray();

            KeepRuntimeShaders();
            SaveAllBtmMaterials(scene);
            SaveGeneratedMaterials(scene);
            Directory.CreateDirectory(Path.GetDirectoryName(MonsterScenePath));
            EditorSceneManager.SaveScene(scene, MonsterScenePath);
        }

        /// The menus, HUD and effects make materials in code (Shader.Find). A build only ships shaders that
        /// something in it uses, so an inactive object here uses each of them once.
        static void KeepRuntimeShaders()
        {
            var keep = new GameObject("Shader Keep-Alive (runtime materials)");
            keep.SetActive(false);
            int i = 0;
            foreach (var name in new[] { "Universal Render Pipeline/Unlit", "Universal Render Pipeline/Particles/Unlit", "Unlit/Color",
                         "Unlit/Texture", "Particles/Standard Unlit", "Sprites/Default" })
            {
                var sh = Shader.Find(name);
                if (!sh) continue;
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.name = name;
                go.transform.SetParent(keep.transform, false);
                go.GetComponent<Renderer>().sharedMaterial = new Material(sh) { name = "BTM_Keep_" + i++ };
            }
        }

        // ------------------------------------------------------------------ the waiting lobby
        /// A 40 x 34 m hall, 10 m high. North: the computer desk. West wall: the main menu. East wall: the map
        /// vote. South wall: the monster selector and the SURVIVAL pedestal. You spawn in the middle.
        static Transform BuildBtmLobby(out Vector3 spawnPos, out Quaternion spawnYaw, out Transform[] spawns)
        {
            RenderSettings.ambientLight = new Color(0.16f, 0.1f, 0.11f);
            var room = new GameObject("Lobby").transform;
            const float hx = 20f, hz = 17f, height = 10f, wall = 0.5f;
            var floorMat = BtmMat("Lobby_Floor_Metal", new Color(0.5f, 0.5f, 0.52f), BtmTexture("BTM_MetalPlate"), new Vector2(10, 9));
            var wallMat = BtmMat("Lobby_Wall_Concrete", new Color(0.55f, 0.53f, 0.52f), BtmTexture("BTM_Concrete"), new Vector2(8, 2));
            var ceilMat = BtmMat("Lobby_Ceiling", new Color(0.22f, 0.22f, 0.24f), BtmTexture("BTM_Panel"), new Vector2(8, 7));
            var stripe = BtmMat("Lobby_Hazard", Color.white, BtmTexture("BTM_Hazard"), new Vector2(16, 1));
            Block(room, "Metal Floor", new Vector3(0, -wall / 2, 0), new Vector3(hx * 2 + wall * 2, wall, hz * 2 + wall * 2), floorMat);
            Block(room, "Ceiling", new Vector3(0, height + wall / 2, 0), new Vector3(hx * 2 + wall * 2, wall, hz * 2 + wall * 2), ceilMat);
            Block(room, "Concrete Wall N", new Vector3(0, height / 2, hz + wall / 2), new Vector3(hx * 2 + wall * 2, height, wall), wallMat);
            Block(room, "Concrete Wall S", new Vector3(0, height / 2, -hz - wall / 2), new Vector3(hx * 2 + wall * 2, height, wall), wallMat);
            Block(room, "Concrete Wall E", new Vector3(hx + wall / 2, height / 2, 0), new Vector3(wall, height, hz * 2), wallMat);
            Block(room, "Concrete Wall W", new Vector3(-hx - wall / 2, height / 2, 0), new Vector3(wall, height, hz * 2), wallMat);
            // hazard stripes along the bottom of the walls
            foreach (var (pos, size) in new[] {
                         (new Vector3(0, 0.4f, hz - 0.02f), new Vector3(hx * 2, 0.8f, 0.06f)), (new Vector3(0, 0.4f, -hz + 0.02f), new Vector3(hx * 2, 0.8f, 0.06f)),
                         (new Vector3(hx - 0.02f, 0.4f, 0), new Vector3(0.06f, 0.8f, hz * 2)), (new Vector3(-hx + 0.02f, 0.4f, 0), new Vector3(0.06f, 0.8f, hz * 2)) })
                Object.DestroyImmediate(Block(room, "Hazard Stripe", pos, size, stripe).GetComponent<Collider>());
            // ceiling light panels + a few real lights
            var panel = UnlitMaterial("BTM_LightPanel", new Color(0.85f, 0.92f, 1f));
            for (int i = -2; i <= 2; i++)
                for (int j = -1; j <= 1; j++)
                    Object.DestroyImmediate(Block(room, "Light Panel", new Vector3(i * 7.5f, height - 0.05f, j * 9f), new Vector3(3.5f, 0.1f, 0.8f), panel).GetComponent<Collider>());
            BtmLight(room, "Lobby Light W", new Vector3(-11, 8.5f, 0), new Color(1f, 0.85f, 0.8f), 5f, 26f);
            BtmLight(room, "Lobby Light E", new Vector3(11, 8.5f, 0), new Color(1f, 0.85f, 0.8f), 5f, 26f);
            BtmLight(room, "Lobby Light S", new Vector3(0, 8.5f, -10), new Color(1f, 0.6f, 0.55f), 4f, 20f);
            BtmLight(room, "Computer Light", new Vector3(0, 6f, 10.5f), new Color(0.6f, 0.8f, 1f), 3f, 14f);

            // computer desk against the north wall (same size as the main lobby's: 10 x 4 m, 1.25 m high)
            var deskMat = LitMaterial("ModeRoom_Desk", new Color(0.5f, 0.36f, 0.25f), "T_Wood", new Vector2(3, 1));
            Block(room, "Desk", new Vector3(0, 1.175f, 15f), new Vector3(10f, 0.15f, 4f), deskMat);
            foreach (var x in new[] { -4.7f, 4.7f })
                foreach (var z in new[] { 13.3f, 16.7f })
                    Block(room, "Desk_Leg", new Vector3(x, 0.55f, z), new Vector3(0.3f, 1.1f, 0.3f), deskMat);
            Label(room, "Lobby Title", "BE THE MONSTER", new Vector3(0, 7.6f, hz - 0.1f), 1.1f, MonsterRed).transform.localRotation = Quaternion.identity;
            var sub = Label(room, "Lobby Subtitle", "one of you hunts. the rest survive.", new Vector3(0, 6.5f, hz - 0.1f), 0.38f, new Color(1f, 0.8f, 0.75f));
            sub.transform.localRotation = Quaternion.identity;
            foreach (var t in room.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, (StaticEditorFlags)~0);

            spawnPos = new Vector3(0, 0.6f, -3f);
            spawnYaw = Quaternion.LookRotation(Vector3.forward);
            var list = new List<Transform>();
            for (int i = 0; i < 10; i++)
            {
                var t = new GameObject("LobbySpawn " + i).transform;
                t.SetParent(room, false);
                float a = i * Mathf.PI * 2f / 10f;
                t.localPosition = spawnPos + new Vector3(Mathf.Cos(a) * 4f, 0, Mathf.Sin(a) * 3f);
                t.localRotation = spawnYaw;
                list.Add(t);
            }
            spawns = list.ToArray();

            // the lobby computer (Snowman OS) and its shop box: marker 1.15 m above the desk top, 2.4 m behind its front
            var marker = new GameObject("Computer_Marker").transform;
            marker.position = new Vector3(0, 1.25f + 1.15f, 13f + 2.4f);
            BuildComputer(marker, spawnPos);

            // the boards (they draw themselves when the game starts); local +z faces the players
            var main = new GameObject("Main Menu").transform;
            main.SetPositionAndRotation(new Vector3(-hx + 0.4f, 1.3f, -1f), Quaternion.LookRotation(Vector3.right));
            main.gameObject.AddComponent<BtmMainMenu>();
            var maps = new GameObject("Map Selector").transform;
            maps.SetPositionAndRotation(new Vector3(hx - 0.4f, 1.1f, -1f), Quaternion.LookRotation(Vector3.left));
            maps.gameObject.AddComponent<BtmMapSelector>();
            var monsters = new GameObject("Monster Selector").transform;
            monsters.SetPositionAndRotation(new Vector3(-7f, 1.1f, -hz + 0.4f), Quaternion.LookRotation(Vector3.forward));
            monsters.gameObject.AddComponent<BtmMonsterSelector>();
            // a little stage under each board so it reads as a station
            var stage = BtmMat("Lobby_Stage", new Color(0.18f, 0.06f, 0.05f), null, Vector2.one);
            Block(room, "Stage W", new Vector3(-hx + 1.5f, 0.05f, -1f), new Vector3(3f, 0.1f, 8f), stage);
            Block(room, "Stage E", new Vector3(hx - 1.5f, 0.05f, -1f), new Vector3(3f, 0.1f, 8f), stage);
            Block(room, "Stage S", new Vector3(-7f, 0.05f, -hz + 1.5f), new Vector3(8f, 0.1f, 3f), stage);
            BtmLight(room, "Board Light W", new Vector3(-hx + 4f, 4.5f, -1f), new Color(1f, 0.4f, 0.3f), 2.5f, 9f);
            BtmLight(room, "Board Light E", new Vector3(hx - 4f, 4.5f, -1f), new Color(1f, 0.4f, 0.3f), 2.5f, 9f);
            BtmLight(room, "Board Light S", new Vector3(-7f, 4.5f, -hz + 4f), new Color(1f, 0.4f, 0.3f), 2.5f, 9f);

            // SURVIVAL pedestal by the south wall, east side: back to the main game
            var snowman = SnowmanPlayerSetup.FindModelQuiet();
            BuildPedestal("SURVIVAL", GameMode.Survival, MainSceneName, snowman, 1.7f, new Vector3(9f, 0, -13f), Vector3.forward, SurvivalBlue);
            return room;
        }

        // ------------------------------------------------------------------ the monsters
        static MonsterDefinition HoarclawDefinition()
        {
            var d = new MonsterDefinition
            {
                key = "hoarclaw",
                displayName = "HOARCLAW",
                movement = MonsterMovement.GorillaArms,
                description = "A hulking frost beast that hauls itself along with its massive arms. Push off the ground and walls like a gorilla, but harder and further. Climbs anything.",
                accent = new Color(0.45f, 0.8f, 1f),
                heightInSnowmen = 1.7f,
                backOffset = 0.2f,
                idleClip = "Idle", walkClip = "ArmWalk", runClip = "ArmRun", airClip = "Leap",
                attackClip = "ClawSwipe", grabClip = "ClawSwipe", roarClip = "GlacierSlam",
                walkClipSpeed = 1.36f, runClipSpeed = 3.44f,
                clawColor = new Color(0.75f, 0.92f, 1f),
                pincers = false,
                jumpBoost = 1.3f,
                punchSpeed = 2.2f, knockback = 4.5f,
                growlSet = "Hoar_Growl", roar = "Hoar_Roar", stepSet = "Hoar_Step", idleLoop = "Hoar_Loop",
                attackSet = "Btm_Whoosh", grabSound = "Btm_Grab",
            };
            LoadModel(d, "Hoarclaw_Quest");
            return d;
        }

        static MonsterDefinition BroodpincerDefinition()
        {
            var d = new MonsterDefinition
            {
                key = "broodpincer",
                displayName = "BROODPINCER",
                movement = MonsterMovement.Joystick,
                description = "A giant cave spider that skitters across the ground. Walk with the left stick, turn with the right, jump with A. Its pincers snap shut on anything it catches.",
                accent = new Color(0.75f, 0.35f, 1f),
                heightInSnowmen = 1.25f,
                backOffset = 0.45f,
                idleClip = "Idle", walkClip = "Walk", runClip = "Skitter", airClip = "Pounce",
                attackClip = "PincerStrike", grabClip = "Pounce", roarClip = "RearUp",
                walkClipSpeed = 1.6f, runClipSpeed = 6.3f,
                clawColor = new Color(0.35f, 0.2f, 0.3f),
                pincers = true,
                jumpBoost = 1f,
                moveSpeed = 3.1f, jumpSpeed = 3.4f,
                punchSpeed = 2.0f, knockback = 4f,
                growlSet = "Brood_Click", roar = "Brood_Screech", stepSet = "Spider_Step", idleLoop = "Spider_IdleLoop",
                attackSet = "Btm_Whoosh", grabSound = "Btm_Grab",
            };
            LoadModel(d, "Broodpincer_Quest");
            return d;
        }

        static void LoadModel(MonsterDefinition d, string asset)
        {
            var path = Find(asset, null);
            if (path == null) { Debug.LogWarning("[Snowman] " + asset + " not found: " + d.displayName + " will show as claws only (import the samples)."); return; }
            d.model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            d.clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
        }

        // ------------------------------------------------------------------ map helpers
        static BtmMap NewMap(int index, string name, string description, Color accent, Vector3 origin)
        {
            var root = new GameObject("Map " + index + " " + name);
            root.transform.position = origin;
            var map = root.AddComponent<BtmMap>();
            map.index = index; map.displayName = name; map.description = description; map.accent = accent;
            return map;
        }

        static Transform BtmSpawn(Transform parent, string name, Vector3 localPos, Vector3 lookLocal)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            var look = Vector3.ProjectOnPlane(lookLocal, Vector3.up);
            t.rotation = Quaternion.LookRotation(look.sqrMagnitude > 0.001f ? look.normalized : Vector3.forward);
            return t;
        }

        /// Bounds from everything under the map (plus room above and below), statics, and a reverb zone.
        static void FinishMap(BtmMap map, AudioReverbPreset reverb)
        {
            var root = map.transform;
            var rs = root.GetComponentsInChildren<Renderer>(true);
            var b = new Bounds(root.position, Vector3.one);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            b.Expand(new Vector3(4f, 30f, 4f));
            map.bounds = b;

            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, (StaticEditorFlags)~0);
            // moving and interactive things stay dynamic
            foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m is BlastDoor || m is PokeButton))
                foreach (var t in mb.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            foreach (var l in root.GetComponentsInChildren<Light>(true))
                GameObjectUtility.SetStaticEditorFlags(l.gameObject, 0);

            var rz = new GameObject("Reverb").AddComponent<AudioReverbZone>();
            rz.transform.SetParent(root, false);
            rz.transform.position = b.center;
            rz.reverbPreset = reverb;
            rz.minDistance = Mathf.Max(b.extents.x, b.extents.z) * 0.9f;
            rz.maxDistance = Mathf.Max(b.extents.x, b.extents.z) * 1.2f;
        }

        static Light BtmLight(Transform parent, string name, Vector3 localPos, Color c, float intensity, float range)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(parent, false);
            l.transform.localPosition = localPos;
            l.type = LightType.Point; l.color = c;
            l.intensity = Mathf.Min(intensity, 20f); // Anthony's rule: never above 20
            l.range = range;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.Auto;
            return l;
        }

        static Light BtmSpot(Transform parent, string name, Vector3 localPos, Quaternion rot, Color c, float intensity, float range, float angle)
        {
            var l = BtmLight(parent, name, localPos, c, intensity, range);
            l.type = LightType.Spot;
            l.spotAngle = angle;
            l.transform.localRotation = rot;
            return l;
        }

        /// A lit material (cached by name, GPU instancing on). tex may be null.
        static Material BtmMat(string name, Color c, Texture2D tex, Vector2 tiling, float smooth = 0.15f, float metal = 0f)
        {
            if (btmMats.TryGetValue(name, out var cached)) return cached;
            Shader sh = null;
            if (GraphicsSettings.currentRenderPipeline != null) sh = Shader.Find("Universal Render Pipeline/Lit");
            if (!sh) sh = Shader.Find("Standard");
            var m = new Material(sh) { name = name, enableInstancing = true };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (tex)
            {
                m.mainTexture = tex;
                m.mainTextureScale = tiling;
                if (m.HasProperty("_BaseMap")) { m.SetTexture("_BaseMap", tex); m.SetTextureScale("_BaseMap", tiling); }
            }
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            btmMats[name] = m;
            return m;
        }

        /// A lit material with one of the map textures from the samples (T_Granite, T_Dirt...).
        static Material BtmMatSample(string name, Color c, string texture, Vector2 tiling, float smooth = 0.1f)
        {
            var texPath = Find(texture, "Texture2D");
            var tex = texPath != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(texPath) : null;
            return BtmMat(name, c, tex, tiling, smooth);
        }

        /// Unlit colour: lamps, screens, glowing crystals. Cached by name.
        static Material BtmGlow(string name, Color c)
        {
            if (btmMats.TryGetValue(name, out var cached)) return cached;
            var m = UnlitMaterial(name, c);
            m.enableInstancing = true;
            btmMats[name] = m;
            return m;
        }

        static Material BtmGlass(string name, Color c, float alpha)
        {
            if (btmMats.TryGetValue(name, out var cached)) return cached;
            var m = BtmMat(name, c, null, Vector2.one, 0.9f);
            MakeTransparent(m, alpha);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(c.r, c.g, c.b, alpha));
            if (m.HasProperty("_Color")) m.SetColor("_Color", new Color(c.r, c.g, c.b, alpha));
            return m;
        }

        /// A Mesh asset from MeshData (saved under BtmMeshes, reused by name so references stay stable).
        static Mesh BtmMesh(MeshData d, string name)
        {
            var path = BtmMeshDir + "/" + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = !mesh;
            if (isNew) mesh = new Mesh();
            mesh.Clear();
            mesh.name = name;
            mesh.indexFormat = d.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(d.v);
            mesh.SetNormals(d.n);
            mesh.SetUVs(0, d.uv);
            mesh.subMeshCount = d.sub.Count;
            for (int i = 0; i < d.sub.Count; i++) mesh.SetTriangles(d.sub[i], i, false);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(false);
            if (isNew) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static GameObject MeshObject(Transform parent, string name, Mesh mesh, Material[] mats, Vector3 localPos, Quaternion localRot, Vector3 scale, bool collider, bool castShadows = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        /// A primitive without its collider (decoration).
        static GameObject Deco(PrimitiveType type, Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        /// A primitive with its collider (solid, climbable).
        static GameObject Solid(PrimitiveType type, Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat, Quaternion? rot = null)
        {
            var go = Deco(type, parent, name, localPos, scale, mat, rot);
            switch (type)
            {
                case PrimitiveType.Cube: go.AddComponent<BoxCollider>(); break;
                case PrimitiveType.Sphere: go.AddComponent<SphereCollider>(); break;
                default: go.AddComponent<CapsuleCollider>(); break;
            }
            return go;
        }

        /// Text readable from the parent's +z side, at world letter height.
        static TextMesh BtmSign(Transform parent, string name, string text, Vector3 localPos, Quaternion localRot, float letterHeight, Color c)
        {
            var holder = new GameObject(name).transform;
            holder.SetParent(parent, false);
            holder.localPosition = localPos;
            holder.localRotation = localRot;
            var t = Label(holder, "Text", text, Vector3.zero, letterHeight, c);
            return t;
        }

        /// Every material made in code that a renderer uses (all slots, not just the first) is saved.
        static void SaveAllBtmMaterials(Scene scene)
        {
            Directory.CreateDirectory(OutDir + "/Materials");
            var saved = new Dictionary<Material, Material>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.GetComponent<TextMesh>()) continue;
                    var mats = r.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        if (!m || EditorUtility.IsPersistent(m)) continue;
                        if (!saved.TryGetValue(m, out var asset))
                        {
                            var path = OutDir + "/Materials/" + m.name + ".mat";
                            asset = AssetDatabase.LoadAssetAtPath<Material>(path);
                            if (asset) { asset.shader = m.shader; asset.CopyPropertiesFromMaterial(m); asset.enableInstancing = m.enableInstancing; }
                            else { AssetDatabase.CreateAsset(m, path); asset = m; }
                            saved[m] = asset;
                        }
                        mats[i] = asset; changed = true;
                    }
                    if (changed) r.sharedMaterials = mats;
                }
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ generated textures
        /// Small tiling textures made in code (saved as PNGs): metal floor plates, concrete, hazard stripes,
        /// wall panels. Made once; delete the PNG to make it again.
        static Texture2D BtmTexture(string name)
        {
            var path = BtmTexDir + "/" + name + ".png";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex) return tex;
            const int n = 256;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    float g = 0.5f;
                    float noise = BtmMeshGen.Fbm(u * 16f, v * 16f, 0.5f, 4, name.Length) * 0.5f + 0.5f;
                    switch (name)
                    {
                        case "BTM_MetalPlate":
                        {   // diamond tread plate with seams
                            float du = (u * 16f) % 1f, dv = (v * 16f) % 1f;
                            bool diamond = Mathf.Abs(du - 0.5f) + Mathf.Abs(dv - 0.5f) * 2.2f < 0.28f && ((int)(u * 16f) + (int)(v * 16f)) % 2 == 0;
                            bool seam = u < 0.012f || v < 0.012f;
                            g = 0.52f + noise * 0.14f + (diamond ? 0.16f : 0f) - (seam ? 0.3f : 0f);
                            break;
                        }
                        case "BTM_Concrete":
                        {   // poured concrete: blotches, tie holes, a form seam
                            g = 0.5f + (noise - 0.5f) * 0.35f + (BtmMeshGen.Noise(u * 60f, v * 60f, 1f) - 0.5f) * 0.08f;
                            float hu = (u * 2f) % 1f, hv = (v * 2f) % 1f;
                            if ((hu - 0.25f) * (hu - 0.25f) + (hv - 0.25f) * (hv - 0.25f) < 0.0004f) g -= 0.3f;
                            if (v > 0.495f && v < 0.505f) g -= 0.12f;
                            break;
                        }
                        case "BTM_Panel":
                        {   // wall/ceiling panels with bolts
                            float pu = (u * 2f) % 1f, pv = (v * 2f) % 1f;
                            bool edge = pu < 0.03f || pv < 0.03f || pu > 0.97f || pv > 0.97f;
                            bool bolt = (pu - 0.08f) * (pu - 0.08f) + (pv - 0.08f) * (pv - 0.08f) < 0.0006f;
                            g = 0.55f + noise * 0.1f - (edge ? 0.25f : 0f) + (bolt ? 0.2f : 0f);
                            break;
                        }
                        case "BTM_Hazard":
                        {
                            bool yellow = ((u * 8f + v) % 1f) < 0.5f;
                            var c = yellow ? new Color(0.95f, 0.75f, 0.1f) : new Color(0.08f, 0.08f, 0.08f);
                            c *= 0.85f + noise * 0.25f;
                            px[y * n + x] = new Color(c.r, c.g, c.b, 1f);
                            continue;
                        }
                    }
                    px[y * n + x] = new Color(g, g, g, 1f);
                }
            t.SetPixels32(px);
            t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 4;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
