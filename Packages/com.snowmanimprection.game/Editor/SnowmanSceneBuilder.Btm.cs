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
            player.AddComponent<BtmPinger>();

            // ---- round, roster, atmosphere
            var game = new GameObject("Be the Monster");
            var round = game.AddComponent<BtmRound>();
            round.lobbySpawns = lobbySpawns;
            var fontPath = Find("DejaVuSansMono-Bold", "Font");
            round.font = fontPath != null ? AssetDatabase.LoadAssetAtPath<Font>(fontPath) : LobbyComputer.DefaultFont();
            round.goreMaterial = BtmMat("Gore_Base", new Color(0.42f, 0.02f, 0.02f), null, Vector2.one, 0.85f);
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
                         "Unlit/Texture", "Particles/Standard Unlit", "Sprites/Default", "UI/Default", "Universal Render Pipeline/Lit", "Standard",
                         "Universal Render Pipeline/Particles/Lit", "Legacy Shaders/Particles/Alpha Blended", "SnowmanImprection/BtmParticle" })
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
        /// A 40 x 34 m hall, 10 m high. Middle: the voting tower (map vote, then mode vote). North: the computer
        /// desk (no shop here). West: the monster tube. East: the break area (tables, chairs, sofas, vending
        /// machines). South-west: the game corner (a hoop and balls, a can pyramid to knock down). South-east:
        /// the SURVIVAL pedestal. You spawn in a ring around the tower.
        static Transform BuildBtmLobby(out Vector3 spawnPos, out Quaternion spawnYaw, out Transform[] spawns)
        {
            RenderSettings.ambientLight = new Color(0.16f, 0.1f, 0.11f);
            var room = new GameObject("Lobby").transform;
            const float hx = 20f, hz = 17f, height = 10f, wall = 0.5f;
            var floorMat = BtmMat("Lobby_Floor_Metal", new Color(0.5f, 0.5f, 0.52f), BtmTexture("BTM_MetalPlate"), new Vector2(10, 9), 0.35f, 0.6f);
            var wallMat = BtmMat("Lobby_Wall_Concrete", new Color(0.55f, 0.53f, 0.52f), BtmTexture("BTM_Concrete"), new Vector2(8, 2));
            var ceilMat = BtmMat("Lobby_Ceiling", new Color(0.22f, 0.22f, 0.24f), BtmTexture("BTM_Panel"), new Vector2(8, 7));
            var stripe = BtmMat("Lobby_Hazard", Color.white, BtmTexture("BTM_Hazard"), new Vector2(16, 1));
            // thick floor: nothing falls through it
            Block(room, "Metal Floor", new Vector3(0, -1f, 0), new Vector3(hx * 2 + wall * 2, 2f, hz * 2 + wall * 2), floorMat);
            Block(room, "Ceiling", new Vector3(0, height + wall / 2, 0), new Vector3(hx * 2 + wall * 2, wall, hz * 2 + wall * 2), ceilMat);
            Block(room, "Concrete Wall N", new Vector3(0, height / 2, hz + wall / 2), new Vector3(hx * 2 + wall * 2, height, wall), wallMat);
            Block(room, "Concrete Wall S", new Vector3(0, height / 2, -hz - wall / 2), new Vector3(hx * 2 + wall * 2, height, wall), wallMat);
            Block(room, "Concrete Wall E", new Vector3(hx + wall / 2, height / 2, 0), new Vector3(wall, height, hz * 2), wallMat);
            Block(room, "Concrete Wall W", new Vector3(-hx - wall / 2, height / 2, 0), new Vector3(wall, height, hz * 2), wallMat);
            foreach (var (pos, size) in new[] {
                         (new Vector3(0, 0.4f, hz - 0.02f), new Vector3(hx * 2, 0.8f, 0.06f)), (new Vector3(0, 0.4f, -hz + 0.02f), new Vector3(hx * 2, 0.8f, 0.06f)),
                         (new Vector3(hx - 0.02f, 0.4f, 0), new Vector3(0.06f, 0.8f, hz * 2)), (new Vector3(-hx + 0.02f, 0.4f, 0), new Vector3(0.06f, 0.8f, hz * 2)) })
                Object.DestroyImmediate(Block(room, "Hazard Stripe", pos, size, stripe).GetComponent<Collider>());
            var panel = UnlitMaterial("BTM_LightPanel", new Color(0.85f, 0.92f, 1f));
            for (int i = -2; i <= 2; i++)
                for (int j = -1; j <= 1; j++)
                    Object.DestroyImmediate(Block(room, "Light Panel", new Vector3(i * 7.5f, height - 0.05f, j * 9f), new Vector3(3.5f, 0.1f, 0.8f), panel).GetComponent<Collider>());
            BtmLight(room, "Lobby Light W", new Vector3(-11, 8.5f, 0), new Color(1f, 0.88f, 0.82f), 6f, 26f);
            BtmLight(room, "Lobby Light E", new Vector3(11, 8.5f, 0), new Color(1f, 0.88f, 0.82f), 6f, 26f);
            BtmLight(room, "Lobby Light S", new Vector3(0, 8.5f, -10), new Color(1f, 0.65f, 0.6f), 5f, 20f);
            BtmLight(room, "Lobby Light N", new Vector3(0, 8.5f, 9), new Color(0.75f, 0.85f, 1f), 5f, 20f);

            // ---- computer desk against the north wall (same size as the main lobby's: 10 x 4 m, 1.25 m high)
            var deskMat = LitMaterial("ModeRoom_Desk", new Color(0.5f, 0.36f, 0.25f), "T_Wood", new Vector2(3, 1));
            Block(room, "Desk", new Vector3(0, 1.175f, 15f), new Vector3(10f, 0.15f, 4f), deskMat);
            foreach (var x in new[] { -4.7f, 4.7f })
                foreach (var z in new[] { 13.3f, 16.7f })
                    Block(room, "Desk_Leg", new Vector3(x, 0.55f, z), new Vector3(0.3f, 1.1f, 0.3f), deskMat);
            Label(room, "Lobby Title", "BE THE MONSTER", new Vector3(0, 7.6f, hz - 0.1f), 1.1f, MonsterRed).transform.localRotation = Quaternion.identity;
            var sub = Label(room, "Lobby Subtitle", "one of you hunts. the rest survive.", new Vector3(0, 6.5f, hz - 0.1f), 0.38f, new Color(1f, 0.8f, 0.75f));
            sub.transform.localRotation = Quaternion.identity;

            BtmLobbyProps(room, hx, hz);
            foreach (var t in room.GetComponentsInChildren<Transform>(true))
                if (!t.GetComponent<Rigidbody>() && !t.GetComponentInParent<Rigidbody>())
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, (StaticEditorFlags)~0);

            // ---- spawns: a ring around the voting tower, facing it
            var hubPos = new Vector3(0, 0, 1f);
            spawnPos = hubPos + new Vector3(0, 0.6f, -6.5f);
            spawnYaw = Quaternion.LookRotation(Vector3.forward);
            var list = new List<Transform>();
            for (int i = 0; i < 10; i++)
            {
                var t = new GameObject("LobbySpawn " + i).transform;
                t.SetParent(room, false);
                float a = -Mathf.PI / 2f + i * Mathf.PI * 2f / 10f;
                var p = hubPos + new Vector3(Mathf.Cos(a) * 6.5f, 0.6f, Mathf.Sin(a) * 6.5f);
                t.localPosition = p;
                t.localRotation = Quaternion.LookRotation(new Vector3(hubPos.x - p.x, 0, hubPos.z - p.z));
                list.Add(t);
            }
            spawns = list.ToArray();

            // ---- the lobby computer (Snowman OS); no shop box in Be the Monster (no pickaxes in a round)
            var marker = new GameObject("Computer_Marker").transform;
            marker.position = new Vector3(0, 1.25f + 1.15f, 13f + 2.4f);
            BuildComputer(marker, spawnPos, withShop: false);
            Object.DestroyImmediate(marker.gameObject);

            // ---- the voting tower in the middle (it draws itself when the game starts); solid
            var hub = new GameObject("Vote Tower").transform;
            hub.SetParent(room, false);
            hub.localPosition = hubPos;
            var vote = hub.gameObject.AddComponent<BtmVoteHub>();
            var hubCol = hub.gameObject.AddComponent<BoxCollider>();
            hubCol.center = new Vector3(0, (vote.height + 0.6f) * 0.5f, 0);
            hubCol.size = new Vector3(vote.width + 0.1f, vote.height + 0.6f, vote.width + 0.1f);
            Block(room, "Vote Tower Plinth", hubPos + new Vector3(0, 0.05f, 0), new Vector3(vote.width + 1.6f, 0.1f, vote.width + 1.6f),
                BtmMat("Lobby_Stage", new Color(0.18f, 0.06f, 0.05f), null, Vector2.one));

            // ---- the monster tube by the west wall, panel towards the room
            var tube = new GameObject("Monster Tube").transform;
            tube.SetParent(room, false);
            tube.SetLocalPositionAndRotation(new Vector3(-hx + 4f, 0, 2f), Quaternion.LookRotation(Vector3.right));
            tube.gameObject.AddComponent<BtmMonsterSelector>();
            Label(room, "Tube Sign", "PICK YOUR MONSTER", new Vector3(-hx + 0.1f, 6.6f, 2f), 0.5f, MonsterRed).transform.localRotation = Quaternion.Euler(0, -90f, 0);

            // SURVIVAL pedestal by the south wall, east side: back to the main game
            var snowman = SnowmanPlayerSetup.FindModelQuiet();
            BuildPedestal("SURVIVAL", GameMode.Survival, MainSceneName, snowman, 1.7f, new Vector3(9f, 0, -13f), Vector3.forward, SurvivalBlue);
            return room;
        }

        /// Things to do while you wait: a break area with tables, chairs, sofas and vending machines, a game corner
        /// with a hoop and balls you can grab and throw, and a can pyramid to knock down. The balls and cans are
        /// ordinary physics objects on your own headset (they are toys, not part of the round).
        static void BtmLobbyProps(Transform room, float hx, float hz)
        {
            var wood = BtmMat("Lobby_TableTop", new Color(0.55f, 0.4f, 0.28f), BtmTexture("BTM_Wood"), new Vector2(2, 2), 0.35f);
            var steel = BtmMat("Lobby_Steel", new Color(0.32f, 0.33f, 0.36f), BtmTexture("BTM_MetalPlate"), Vector2.one, 0.5f, 0.8f);
            var seat = BtmMat("Lobby_Seat", new Color(0.45f, 0.08f, 0.07f), BtmTexture("BTM_Fabric"), Vector2.one, 0.1f);
            var sofa = BtmMat("Lobby_Sofa", new Color(0.16f, 0.17f, 0.2f), BtmTexture("BTM_Fabric"), new Vector2(3, 1), 0.1f);
            var rug = BtmMat("Lobby_Rug", new Color(0.3f, 0.07f, 0.06f), BtmTexture("BTM_Fabric"), new Vector2(4, 3), 0.05f);
            var props = new GameObject("Lobby Props").transform;
            props.SetParent(room, false);

            // ---- break area (east): three round tables, four chairs each, on a rug
            Object.DestroyImmediate(Block(props, "Rug", new Vector3(13.5f, 0.01f, 3f), new Vector3(10f, 0.02f, 14f), rug).GetComponent<Collider>());
            foreach (var c in new[] { new Vector3(11.5f, 0, -1.5f), new Vector3(15.5f, 0, 3f), new Vector3(11.5f, 0, 7.5f) })
            {
                Solid(PrimitiveType.Cylinder, props, "Table Top", c + new Vector3(0, 0.95f, 0), new Vector3(1.6f, 0.04f, 1.6f), wood);
                Solid(PrimitiveType.Cylinder, props, "Table Leg", c + new Vector3(0, 0.47f, 0), new Vector3(0.14f, 0.47f, 0.14f), steel);
                Solid(PrimitiveType.Cylinder, props, "Table Foot", c + new Vector3(0, 0.03f, 0), new Vector3(0.8f, 0.03f, 0.8f), steel);
                for (int k = 0; k < 4; k++)
                {
                    float a = k * Mathf.PI / 2f + 0.4f;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    BtmChair(props, c + dir * 1.35f, Quaternion.LookRotation(-dir), seat, steel);
                }
                // a mug and a plate on each table (grab them)
                BtmToy(PrimitiveType.Cylinder, props, "Mug", c + new Vector3(0.3f, 1.03f, 0.1f), new Vector3(0.09f, 0.06f, 0.09f), BtmMat("Lobby_Mug", new Color(0.85f, 0.85f, 0.8f), null, Vector2.one, 0.6f), 0.3f);
            }
            // sofas against the east wall, a low table between them
            foreach (var z in new[] { -3f, 9f })
            {
                Solid(PrimitiveType.Cube, props, "Sofa Seat", new Vector3(hx - 1.1f, 0.25f, z), new Vector3(1.4f, 0.5f, 3.6f), sofa);
                Solid(PrimitiveType.Cube, props, "Sofa Back", new Vector3(hx - 0.5f, 0.75f, z), new Vector3(0.3f, 1.0f, 3.6f), sofa);
                Solid(PrimitiveType.Cube, props, "Sofa Arm", new Vector3(hx - 1.1f, 0.5f, z - 1.9f), new Vector3(1.4f, 0.5f, 0.25f), sofa);
                Solid(PrimitiveType.Cube, props, "Sofa Arm", new Vector3(hx - 1.1f, 0.5f, z + 1.9f), new Vector3(1.4f, 0.5f, 0.25f), sofa);
            }
            // vending machines along the north-east wall, glowing fronts
            for (int i = 0; i < 3; i++)
            {
                var p = new Vector3(hx - 0.7f - 0.01f, 1.1f, 13f + i * 1.25f - 1.2f);
                Solid(PrimitiveType.Cube, props, "Vending Machine", p, new Vector3(1.0f, 2.2f, 1.1f), steel);
                var glow = BtmGlow("Lobby_Vending_" + i, i == 1 ? new Color(0.3f, 0.7f, 1f) : new Color(1f, 0.25f, 0.2f));
                Deco(PrimitiveType.Quad, props, "Vending Front", p + new Vector3(-0.51f, 0.2f, 0), new Vector3(0.9f, 1.4f, 1f), glow, Quaternion.Euler(0, 90f, 0));
            }
            BtmLight(props, "Break Area Light", new Vector3(13.5f, 3.2f, 3f), new Color(1f, 0.82f, 0.6f), 4f, 12f);

            // ---- game corner (south-west): a hoop on the south wall and a rack of balls
            var hoopZ = -hz + 0.3f;
            Solid(PrimitiveType.Cube, props, "Backboard", new Vector3(-10f, 3.6f, hoopZ), new Vector3(1.8f, 1.1f, 0.08f), BtmMat("Lobby_Backboard", new Color(0.9f, 0.9f, 0.92f), null, Vector2.one, 0.6f));
            var rim = BtmMat("Lobby_Rim", new Color(1f, 0.35f, 0.1f), null, Vector2.one, 0.5f, 0.8f);
            for (int k = 0; k < 12; k++)
            {
                float a = k * Mathf.PI * 2f / 12f;
                var p = new Vector3(-10f + Mathf.Cos(a) * 0.32f, 3.1f, hoopZ + 0.42f + Mathf.Sin(a) * 0.32f);
                Solid(PrimitiveType.Cube, props, "Rim", p, new Vector3(0.18f, 0.03f, 0.03f), rim, Quaternion.Euler(0, -a * Mathf.Rad2Deg + 90f, 0));
            }
            Solid(PrimitiveType.Cube, props, "Ball Rack", new Vector3(-13.5f, 0.45f, -14.5f), new Vector3(2.4f, 0.9f, 0.8f), steel);
            var ballMat = BtmMat("Lobby_Ball", new Color(0.95f, 0.45f, 0.12f), null, Vector2.one, 0.3f);
            for (int k = 0; k < 4; k++)
                BtmToy(PrimitiveType.Sphere, props, "Ball", new Vector3(-14.4f + k * 0.6f, 1.12f, -14.5f), Vector3.one * 0.24f, ballMat, 0.5f, bounce: 0.75f);
            Label(props, "Hoop Sign", "GRAB A BALL. SINK IT.", new Vector3(-10f, 4.6f, -hz + 0.05f), 0.28f, new Color(1f, 0.7f, 0.4f)).transform.localRotation = Quaternion.identity;
            BtmLight(props, "Hoop Light", new Vector3(-10f, 5f, -13f), new Color(1f, 0.75f, 0.55f), 3f, 9f);

            // ---- can pyramid on a table: knock it down with a ball
            Solid(PrimitiveType.Cube, props, "Can Table", new Vector3(-4f, 0.5f, -14.6f), new Vector3(2.4f, 1.0f, 1.0f), wood);
            var canMat = BtmMat("Lobby_Can", new Color(0.75f, 0.1f, 0.1f), null, Vector2.one, 0.7f, 0.9f);
            for (int row = 0; row < 4; row++)
                for (int k = 0; k < 4 - row; k++)
                    BtmToy(PrimitiveType.Cylinder, props, "Can", new Vector3(-4f + (k - (3 - row) * 0.5f) * 0.16f, 1.07f + row * 0.15f, -14.6f), new Vector3(0.14f, 0.07f, 0.14f), canMat, 0.12f);
            Label(props, "Can Sign", "KNOCK 'EM DOWN", new Vector3(-4f, 2.6f, -hz + 0.05f), 0.26f, new Color(1f, 0.7f, 0.4f)).transform.localRotation = Quaternion.identity;

            // ---- benches around the voting tower
            for (int k = 0; k < 4; k++)
            {
                float a = k * Mathf.PI / 2f + Mathf.PI / 4f;
                var p = new Vector3(Mathf.Cos(a) * 5.2f, 0.25f, 1f + Mathf.Sin(a) * 5.2f);
                var rot = Quaternion.LookRotation(new Vector3(-Mathf.Cos(a), 0, -Mathf.Sin(a))) * Quaternion.Euler(0, 90f, 0);
                Solid(PrimitiveType.Cube, props, "Bench", p, new Vector3(2.2f, 0.12f, 0.5f), wood, rot);
                Solid(PrimitiveType.Cube, props, "Bench Leg", p + rot * new Vector3(-0.9f, -0.13f, 0), new Vector3(0.1f, 0.26f, 0.45f), steel, rot);
                Solid(PrimitiveType.Cube, props, "Bench Leg", p + rot * new Vector3(0.9f, -0.13f, 0), new Vector3(0.1f, 0.26f, 0.45f), steel, rot);
            }

            // ---- crates to climb in the north-west corner
            var crate = BtmMat("Lobby_Crate", new Color(0.5f, 0.42f, 0.3f), BtmTexture("BTM_Crate"), Vector2.one, 0.2f);
            Solid(PrimitiveType.Cube, props, "Crate", new Vector3(-17.5f, 0.75f, 14.5f), Vector3.one * 1.5f, crate);
            Solid(PrimitiveType.Cube, props, "Crate", new Vector3(-15.8f, 0.6f, 14.8f), Vector3.one * 1.2f, crate, Quaternion.Euler(0, 20f, 0));
            Solid(PrimitiveType.Cube, props, "Crate", new Vector3(-17.4f, 2.1f, 14.4f), Vector3.one * 1.2f, crate, Quaternion.Euler(0, -12f, 0));
        }

        static void BtmChair(Transform parent, Vector3 pos, Quaternion rot, Material seat, Material steel)
        {
            Solid(PrimitiveType.Cube, parent, "Chair Seat", pos + new Vector3(0, 0.48f, 0), new Vector3(0.5f, 0.07f, 0.5f), seat, rot);
            Solid(PrimitiveType.Cube, parent, "Chair Back", pos + rot * new Vector3(0, 0.78f, -0.23f), new Vector3(0.5f, 0.55f, 0.06f), seat, rot);
            foreach (var (x, z) in new[] { (-0.21f, -0.21f), (0.21f, -0.21f), (-0.21f, 0.21f), (0.21f, 0.21f) })
                Deco(PrimitiveType.Cube, parent, "Chair Leg", pos + rot * new Vector3(x, 0.22f, z), new Vector3(0.04f, 0.45f, 0.04f), steel, rot);
        }

        /// A small physics object you can grab (Grabbable) and throw.
        static GameObject BtmToy(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, float mass, float bounce = 0.2f)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (type == PrimitiveType.Cylinder)
            {   // the primitive cylinder's collider is a capsule: use a box so cans stand and stack
                Object.DestroyImmediate(go.GetComponent<Collider>());
                var box = go.AddComponent<BoxCollider>();
                box.size = new Vector3(1f, 2f, 1f);
            }
            var col = go.GetComponent<Collider>();
            col.sharedMaterial = new PhysicMaterial(name + " Bounce") { bounciness = bounce, dynamicFriction = 0.5f, staticFriction = 0.6f, bounceCombine = PhysicMaterialCombine.Maximum };
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.sleepThreshold = 0.05f;
            var g = go.AddComponent<Grabbable>();
            g.holdRotation = Vector3.zero;
            g.grabRadius = Mathf.Max(0.18f, scale.x * 0.8f);
            return go;
        }

        // ------------------------------------------------------------------ the monsters
        // No canned animations: MonsterRig drives each model's bones from your head and hands every frame.
        static MonsterDefinition HoarclawDefinition()
        {
            var d = new MonsterDefinition
            {
                key = "hoarclaw",
                displayName = "HOARCLAW",
                movement = MonsterMovement.GorillaArms,
                description = "A hulking frost beast that hauls itself along with its massive arms. Push off the ground and walls like a gorilla, but harder, faster and further. Climbs anything. Its arms are your arms.",
                accent = new Color(0.45f, 0.8f, 1f),
                rig = MonsterRigKind.ArmWalker,
                eyeHeightScale = 1.2f,
                eyeBone = "head", headBone = "head", neckBone = "neck", spineBone = "chest", hipsBone = "pelvis",
                upperArmL = "upperL", foreArmL = "foreL", handL = "handL",
                upperArmR = "upperR", foreArmR = "foreR", handR = "handR",
                legCount = 0,
                gripBonesL = "thumb,index,middle,ring,pinky", gripBonesR = "thumb,index,middle,ring,pinky",
                hideLocally = "iceFloat",
                localCollapseBones = "neck,head,chest,clav,iceFloat,headSpin",
                localHideMeshes = "IceHead,Skull,Eyes",
                swayBones = "tail",
                spinBone = "headSpin",
                clawColor = new Color(0.75f, 0.92f, 1f),
                pincers = false,
                ability = BtmAbility.FrostPatch,
                abilityDescription = "FROST PATCH (A): freezes the ground around you. Survivors on the ice are slowed.",
                jumpBoost = 1.9f, speedBoost = 1.6f, // way faster than a survivor (1, 1)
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
                description = "A giant cave spider that skitters across the ground. Walk with the left stick, turn with the right, jump with X. Hold both triggers to crawl up walls and across ceilings. Its pincers follow your hands and snap shut with your grip.",
                accent = new Color(0.75f, 0.35f, 1f),
                rig = MonsterRigKind.Spider,
                eyeHeightScale = 1.05f,
                eyeBone = "EyeCenter", headBone = "Head", neckBone = "Chest", spineBone = "Spine", hipsBone = "Hips",
                upperArmL = "UpperArm_L", foreArmL = "Forearm_L", handL = "Pincer_L",
                upperArmR = "UpperArm_R", foreArmR = "Forearm_R", handR = "Pincer_R",
                legUpper = "Femur{i}_{s}", legLower = "Tibia{i}_{s}", legFoot = "Tarsus{i}_{s}",
                legCount = 4,
                gripBonesL = "PincerThumb", gripBonesR = "PincerThumb",
                hideLocally = "Palp,Jaw,Fang",
                localCollapseBones = "Head,Chest,EyeCenter,Jaw,Fang,Palp",
                localHideMeshes = "Eyes",
                swayBones = "Abdomen",
                spinBone = "",
                clawColor = new Color(0.35f, 0.2f, 0.3f),
                pincers = true,
                ability = BtmAbility.WebShot,
                abilityDescription = "WEB (A): tap to throw a web ball from your right pincer (a hit takes a heart and knocks the survivor down). Hold to shoot a web rope and swing on it; let go to fly.",
                jumpBoost = 1f,
                moveSpeed = 8f, jumpSpeed = 6.8f, // survivors top out around 7.8 m/s with perfect arm swings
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
                var nrm = BtmNormalFor(tex);
                if (nrm && m.HasProperty("_BumpMap"))
                {
                    m.SetTexture("_BumpMap", nrm);
                    m.SetTextureScale("_BumpMap", tiling);
                    if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 0.8f);
                    m.EnableKeyword("_NORMALMAP");
                }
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
        /// The facility's textures, made in code (512 px, seamless, with colour: rust, stains, grime) plus a
        /// normal map made from the same height, so walls and floors catch the light. Saved once as PNGs under
        /// BtmTextures (the _v2 names replace the old flat 256 px ones).
        static Texture2D BtmTexture(string name)
        {
            var path = BtmTexDir + "/" + name + "_v2.png";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex) return tex;
            const int n = 512;
            int seed = 0; foreach (var ch in name) seed = seed * 31 + ch; seed &= 0xffff;
            // seamless noise: four shifted copies blended across the tile
            float Tile(float u, float v, float freq, int oct, int sd)
            {
                float a = BtmMeshGen.Fbm(u * freq, v * freq, 0.37f, oct, sd), b = BtmMeshGen.Fbm((u - 1f) * freq, v * freq, 0.37f, oct, sd);
                float c = BtmMeshGen.Fbm(u * freq, (v - 1f) * freq, 0.37f, oct, sd), d = BtmMeshGen.Fbm((u - 1f) * freq, (v - 1f) * freq, 0.37f, oct, sd);
                return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v) * 0.5f + 0.5f;
            }
            var col = new Color32[n * n];
            var hgt = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    float big = Tile(u, v, 4f, 4, seed), fine = Tile(u, v, 32f, 2, seed + 7), grime = Tile(u, v, 2f, 3, seed + 13);
                    Color c; float h;
                    switch (name)
                    {
                        case "BTM_MetalPlate":
                        {   // diamond tread plate, seams every quarter, rust creeping in from the seams
                            float du = (u * 32f) % 1f, dv = (v * 32f) % 1f;
                            bool diamond = Mathf.Abs(du - 0.5f) + Mathf.Abs(dv - 0.5f) * 2.2f < 0.3f && ((int)(u * 32f) + (int)(v * 32f)) % 2 == 0;
                            float su = Mathf.Min((u * 4f) % 1f, 1f - (u * 4f) % 1f), sv = Mathf.Min((v * 4f) % 1f, 1f - (v * 4f) % 1f);
                            bool seam = su < 0.006f || sv < 0.006f;
                            float rust = Mathf.Clamp01((grime - 0.58f) * 4f + (0.04f - Mathf.Min(su, sv)) * 6f) * (0.6f + fine * 0.6f);
                            float g = 0.55f + (big - 0.5f) * 0.25f + (fine - 0.5f) * 0.12f + (diamond ? 0.12f : 0f) - (seam ? 0.3f : 0f);
                            c = Color.Lerp(new Color(g, g * 1.01f, g * 1.04f), new Color(0.42f, 0.24f, 0.13f) * (0.7f + fine * 0.5f), rust);
                            h = 0.5f + (diamond ? 0.35f : 0f) - (seam ? 0.45f : 0f) + (fine - 0.5f) * 0.1f;
                            break;
                        }
                        case "BTM_Concrete":
                        {   // poured concrete: blotches, pits, tie holes, a form seam, water stains running down
                            float g = 0.56f + (big - 0.5f) * 0.3f + (fine - 0.5f) * 0.14f;
                            float hu = (u * 2f) % 1f, hv = (v * 2f) % 1f;
                            bool tie = (hu - 0.25f) * (hu - 0.25f) + (hv - 0.25f) * (hv - 0.25f) < 0.0005f;
                            bool seam = v > 0.497f && v < 0.503f;
                            float pits = fine > 0.8f ? (fine - 0.8f) * 3f : 0f;
                            float streak = Mathf.Clamp01((Tile(u, 0.2f, 24f, 2, seed + 3) - 0.62f) * 5f) * (0.4f + v * 0.6f);
                            g -= (tie ? 0.3f : 0f) + (seam ? 0.1f : 0f) + pits * 0.5f + streak * 0.18f;
                            c = new Color(g * 1.02f, g, g * 0.96f) * Mathf.Lerp(1f, 0.82f, Mathf.Clamp01((grime - 0.55f) * 3f));
                            h = 0.5f + (big - 0.5f) * 0.15f - (tie ? 0.4f : 0f) - (seam ? 0.25f : 0f) - pits;
                            break;
                        }
                        case "BTM_Panel":
                        {   // wall/ceiling panels with bolts, grime collecting along the edges
                            float pu = (u * 2f) % 1f, pv = (v * 2f) % 1f;
                            float edgeD = Mathf.Min(Mathf.Min(pu, 1f - pu), Mathf.Min(pv, 1f - pv));
                            bool edge = edgeD < 0.012f;
                            bool bolt = false;
                            foreach (var bu in new[] { 0.06f, 0.94f }) foreach (var bv in new[] { 0.06f, 0.94f })
                                if ((pu - bu) * (pu - bu) + (pv - bv) * (pv - bv) < 0.0004f) bolt = true;
                            float dirt = Mathf.Clamp01(0.08f - edgeD) * 8f * grime;
                            float g = 0.62f + (big - 0.5f) * 0.12f + (fine - 0.5f) * 0.06f - (edge ? 0.3f : 0f) + (bolt ? 0.15f : 0f) - dirt * 0.25f;
                            c = new Color(g * 0.98f, g, g * 1.03f);
                            h = 0.6f - (edge ? 0.5f : 0f) + (bolt ? 0.3f : 0f) + (fine - 0.5f) * 0.05f;
                            break;
                        }
                        case "BTM_Tile":
                        {   // white lab tiles with grout and grime in the grout
                            float tu = (u * 8f) % 1f, tv = (v * 8f) % 1f;
                            bool grout = tu < 0.04f || tv < 0.04f;
                            float tileShade = BtmMeshGen.Noise((int)(u * 8f) * 3.1f, (int)(v * 8f) * 1.7f, 0.5f, seed) * 0.08f;
                            float g = grout ? 0.42f - grime * 0.12f : 0.86f + tileShade + (fine - 0.5f) * 0.05f - Mathf.Clamp01((grime - 0.6f) * 2f) * 0.12f;
                            c = new Color(g, g, g * 1.01f);
                            h = grout ? 0.2f : 0.7f;
                            break;
                        }
                        case "BTM_Hazard":
                        {
                            bool yellow = ((u * 8f + v * 2f) % 1f) < 0.5f;
                            c = yellow ? new Color(0.95f, 0.75f, 0.1f) : new Color(0.08f, 0.08f, 0.08f);
                            float wear = Mathf.Clamp01((fine - 0.7f) * 3f);
                            c = Color.Lerp(c * (0.85f + big * 0.25f), new Color(0.35f, 0.35f, 0.36f), wear);
                            h = 0.5f - wear * 0.2f;
                            break;
                        }
                        case "BTM_Wood":
                        {   // planks with grain
                            float plank = (v * 4f) % 1f;
                            float grain = Mathf.Sin((u * 40f + Tile(u, v, 6f, 2, seed + 5) * 9f) * Mathf.PI) * 0.5f + 0.5f;
                            bool gap = plank < 0.02f;
                            float g = 0.55f + grain * 0.12f + (big - 0.5f) * 0.2f - (gap ? 0.35f : 0f);
                            c = new Color(g * 1.1f, g * 0.88f, g * 0.66f);
                            h = 0.6f + grain * 0.1f - (gap ? 0.5f : 0f);
                            break;
                        }
                        case "BTM_Crate":
                        {   // crate side: frame boards round the edge, a cross brace, planks behind
                            bool frame = u < 0.1f || u > 0.9f || v < 0.1f || v > 0.9f;
                            bool brace = Mathf.Abs(u - v) < 0.06f;
                            float grain = Mathf.Sin((v * 30f + Tile(u, v, 6f, 2, seed + 5) * 8f) * Mathf.PI) * 0.5f + 0.5f;
                            float plank = (u * 5f) % 1f;
                            float g = 0.55f + grain * 0.1f + (big - 0.5f) * 0.2f - (!frame && !brace && plank < 0.03f ? 0.3f : 0f) + (frame || brace ? 0.06f : 0f);
                            c = new Color(g * 1.1f, g * 0.88f, g * 0.64f);
                            h = frame || brace ? 0.8f : 0.45f;
                            break;
                        }
                        case "BTM_Fabric":
                        {   // woven cloth
                            float wu = Mathf.Sin(u * n * 0.5f) * 0.5f + 0.5f, wv = Mathf.Sin(v * n * 0.5f) * 0.5f + 0.5f;
                            float g = 0.62f + (wu * wv - 0.25f) * 0.25f + (big - 0.5f) * 0.15f;
                            c = new Color(g, g, g);
                            h = 0.5f + wu * wv * 0.3f;
                            break;
                        }
                        default:
                        {
                            float g = 0.5f + (big - 0.5f) * 0.3f + (fine - 0.5f) * 0.1f;
                            c = new Color(g, g, g); h = g;
                            break;
                        }
                    }
                    col[y * n + x] = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
                    float hh = Mathf.Clamp01(h);
                    hgt[y * n + x] = new Color(hh, hh, hh, 1f);
                }
            SaveBtmPng(path, col, n, false);
            SaveBtmPng(BtmTexDir + "/" + name + "_v2_N.png", hgt, n, true);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void SaveBtmPng(string path, Color32[] px, int n, bool normalFromHeight)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            t.SetPixels32(px);
            t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 4;
            if (normalFromHeight) MakeNormalImporter(imp);
            imp.SaveAndReimport();
        }

        static void MakeNormalImporter(TextureImporter imp)
        {
            imp.textureType = TextureImporterType.NormalMap;
            imp.convertToNormalmap = true;
            imp.heightmapScale = 0.08f;
            imp.normalmapFilter = TextureImporterNormalFilter.Sobel;
            imp.maxTextureSize = 512;
            imp.wrapMode = TextureWrapMode.Repeat;
        }

        /// A normal map for a texture: ours come with one (_N); for the sample textures (rock, wood, grass) a
        /// copy of the texture is imported as a normal map made from its brightness.
        static Texture2D BtmNormalFor(Texture2D tex)
        {
            if (!tex) return null;
            var src = AssetDatabase.GetAssetPath(tex);
            if (string.IsNullOrEmpty(src)) return null;
            string dst = src.StartsWith(BtmTexDir) ? src.Substring(0, src.Length - 4) + "_N.png" : BtmTexDir + "/" + tex.name + "_SampleN" + Path.GetExtension(src);
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
            if (nrm || src.StartsWith(BtmTexDir)) return nrm;
            Directory.CreateDirectory(BtmTexDir);
            if (!AssetDatabase.CopyAsset(src, dst)) return null;
            var imp = AssetImporter.GetAtPath(dst) as TextureImporter;
            if (!imp) return null;
            MakeNormalImporter(imp);
            imp.heightmapScale = 0.05f;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
        }
    }
}
