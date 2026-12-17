// Snowman Imprection - Build Game Scene, part 2: game modes
//   * the BE THE MONSTER pedestal in the lobby (ShardBorn figure floating above it, JOIN button)
//   * the Be the Monster scene: a closed box room with a lobby computer (Snowman OS + shop box) and
//     a SURVIVAL pedestal (snowman figure) that takes you back to the main game
// Going through a pedestal keeps your room code: you're moved to the room with that code in the
// other mode, so you only play with people in the same mode (SnowmanNetwork.SetMode).
// The monster gameplay itself isn't built yet: the scene is the room, computer and way back.

using System.IO;
using System.Linq;
using SnowmanImprection.Lobby;
using SnowmanImprection.Net;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SnowmanImprection.EditorTools
{
    public static partial class SnowmanSceneBuilder
    {
        const string MonsterScenePath = "Assets/Scenes/SnowmanImprection_BeTheMonster.unity";
        static string MonsterSceneName => Path.GetFileNameWithoutExtension(MonsterScenePath);
        static string MainSceneName => Path.GetFileNameWithoutExtension(ScenePath);

        static readonly Color MonsterRed = new Color(1f, 0.18f, 0.12f);
        static readonly Color SurvivalBlue = new Color(0.35f, 0.75f, 1f);

        // ------------------------------------------------------------------ lobby pedestal
        /// BE THE MONSTER pedestal on the lobby floor, about 15 m out from the computer screen (the open
        /// floor south of the computer corner), facing the lobby spawn.
        static void BuildLobbyPedestal(Transform compMarker, Vector3 spawnPos)
        {
            Vector3 floorPos;
            if (compMarker)
            {
                var facing = ScreenNormal(compMarker) ?? Vector3.ProjectOnPlane(spawnPos - compMarker.position, Vector3.up).normalized;
                facing.y = 0; facing.Normalize();
                floorPos = compMarker.position + facing * 15f;
                floorPos.y = compMarker.position.y - 1.15f - 1.25f; // marker is 1.15 m above the desk, the desk 1.25 m above the floor
            }
            else floorPos = spawnPos + new Vector3(6f, -1f, 0f);

            var toSpawn = Vector3.ProjectOnPlane(spawnPos - floorPos, Vector3.up);
            if (toSpawn.sqrMagnitude < 0.01f) toSpawn = Vector3.back;
            var shardborn = Find("ShardBorn_Quest", null);
            BuildPedestal("BE THE MONSTER", GameMode.BeTheMonster, MonsterSceneName,
                shardborn != null ? AssetDatabase.LoadAssetAtPath<GameObject>(shardborn) : null, 2.6f,
                floorPos, toSpawn.normalized, MonsterRed);
        }

        // ------------------------------------------------------------------ the Be the Monster scene
        static void BuildMonsterScene(int playerLayer)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---- dim red light: the monsters' side
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.16f, 0.1f, 0.11f);
            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            UseRealtimeLighting();
            AddPointLight("Room Light", new Vector3(0, 6.6f, 0), new Color(1f, 0.62f, 0.5f), 6f, 30f);
            AddPointLight("Computer Light", new Vector3(0, 5f, 6.5f), new Color(0.6f, 0.8f, 1f), 3f, 12f);

            // ---- the box: 24 x 24 m, 8 m high (the snowman is about 1.9 m)
            const float half = 12f, height = 8f, wall = 0.5f;
            var room = new GameObject("Monster Room").transform;
            var floorMat = LitMaterial("ModeRoom_Floor", new Color(0.55f, 0.45f, 0.4f), "T_Wood", new Vector2(8, 8));
            var wallMat = LitMaterial("ModeRoom_Wall", new Color(0.6f, 0.5f, 0.52f), "T_StoneWall", new Vector2(6, 2));
            var ceilMat = LitMaterial("ModeRoom_Ceiling", new Color(0.25f, 0.2f, 0.22f), "T_MineRock", new Vector2(6, 6));
            Block(room, "Floor", new Vector3(0, -wall / 2, 0), new Vector3(half * 2 + wall * 2, wall, half * 2 + wall * 2), floorMat);
            Block(room, "Ceiling", new Vector3(0, height + wall / 2, 0), new Vector3(half * 2 + wall * 2, wall, half * 2 + wall * 2), ceilMat);
            Block(room, "Wall_North", new Vector3(0, height / 2, half + wall / 2), new Vector3(half * 2 + wall * 2, height, wall), wallMat);
            Block(room, "Wall_South", new Vector3(0, height / 2, -half - wall / 2), new Vector3(half * 2 + wall * 2, height, wall), wallMat);
            Block(room, "Wall_East", new Vector3(half + wall / 2, height / 2, 0), new Vector3(wall, height, half * 2), wallMat);
            Block(room, "Wall_West", new Vector3(-half - wall / 2, height / 2, 0), new Vector3(wall, height, half * 2), wallMat);

            // ---- computer desk against the north wall (same size as the lobby's: 10 x 4 m, 1.25 m high)
            var deskMat = LitMaterial("ModeRoom_Desk", new Color(0.5f, 0.36f, 0.25f), "T_Wood", new Vector2(3, 1));
            Block(room, "Desk", new Vector3(0, 1.175f, 10f), new Vector3(10f, 0.15f, 4f), deskMat);
            foreach (var x in new[] { -4.7f, 4.7f })
                foreach (var z in new[] { 8.3f, 11.7f })
                    Block(room, "Desk_Leg", new Vector3(x, 0.55f, z), new Vector3(0.3f, 1.1f, 0.3f), deskMat);
            foreach (var t in room.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, (StaticEditorFlags)~0);

            // ---- player in the middle, looking at the computer
            var spawnPos = new Vector3(0, 0.6f, -2f);
            var spawnYaw = Quaternion.LookRotation(Vector3.forward);
            var spawnMarker = new GameObject("PlayerSpawn").transform;
            spawnMarker.SetPositionAndRotation(spawnPos, spawnYaw);
            BuildPlayerAndNetwork(spawnPos, spawnYaw, playerLayer);
            new GameObject("Game Mode").AddComponent<GameModeScene>().mode = GameMode.BeTheMonster;

            // ---- the lobby computer (Snowman OS) and its shop box, like in the lobby. The marker stands
            // where the map's monitor would be: 1.15 m above the desk top, 2.4 m behind the desk's front edge.
            var marker = new GameObject("Computer_Marker").transform;
            marker.position = new Vector3(0, 1.25f + 1.15f, 8f + 2.4f);
            BuildComputer(marker, spawnPos);

            // ---- SURVIVAL pedestal by the south wall, facing the room: back to the main game
            var snowman = SnowmanPlayerSetup.FindModelQuiet();
            BuildPedestal("SURVIVAL", GameMode.Survival, MainSceneName, snowman, 1.7f,
                new Vector3(0, 0, -9f), Vector3.forward, SurvivalBlue);

            SaveGeneratedMaterials(scene);
            Directory.CreateDirectory(Path.GetDirectoryName(MonsterScenePath));
            EditorSceneManager.SaveScene(scene, MonsterScenePath);
        }

        // ------------------------------------------------------------------ the pedestal
        /// A stone pedestal (2.6 m wide, 1.1 m high) with a sign on the front: the title, and a JOIN
        /// button under it. The model floats above it, slowly turning, lit in the accent colour.
        /// facing = direction from the pedestal towards the players (the sign's side).
        static ModePedestal BuildPedestal(string title, GameMode mode, string sceneName, GameObject figureAsset,
            float figureHeight, Vector3 floorPos, Vector3 facing, Color accent)
        {
            string id = mode.ToString();
            var root = new GameObject("Pedestal " + title).transform;
            root.SetPositionAndRotation(floorPos, Quaternion.LookRotation(facing, Vector3.up)); // local +z = towards the players

            var stone = LitMaterial("Pedestal_Stone", new Color(0.42f, 0.42f, 0.46f), "T_Granite", new Vector2(2, 1));
            var dark = UnlitMaterial("Pedestal_Sign_" + id, new Color(0.02f, 0.02f, 0.03f));
            var glow = UnlitMaterial("Pedestal_Glow_" + id, accent);
            var buttonMat = UnlitMaterial("Pedestal_Button_" + id, Color.Lerp(accent, Color.black, 0.25f));

            Block(root, "Base", new Vector3(0, 0.55f, 0), new Vector3(2.6f, 1.1f, 1.4f), stone);
            Block(root, "Top", new Vector3(0, 1.16f, 0), new Vector3(2.8f, 0.12f, 1.6f), stone);
            Block(root, "Foot", new Vector3(0, 0.06f, 0), new Vector3(2.9f, 0.12f, 1.7f), stone);
            // sign on the front face: dark panel with a glowing frame
            var sign = Block(root, "Sign", new Vector3(0, 0.6f, 0.71f), new Vector3(2.35f, 0.9f, 0.02f), dark);
            Object.DestroyImmediate(sign.GetComponent<Collider>());
            foreach (var (pos, size) in new[] {
                         (new Vector3(0, 1.06f, 0.715f), new Vector3(2.45f, 0.04f, 0.02f)), (new Vector3(0, 0.14f, 0.715f), new Vector3(2.45f, 0.04f, 0.02f)),
                         (new Vector3(-1.2f, 0.6f, 0.715f), new Vector3(0.04f, 0.96f, 0.02f)), (new Vector3(1.2f, 0.6f, 0.715f), new Vector3(0.04f, 0.96f, 0.02f)) })
                Object.DestroyImmediate(Block(root, "Sign_Frame", pos, size, glow).GetComponent<Collider>());
            Label(root, "Title", title, new Vector3(0, 0.82f, 0.725f), 0.19f, accent);

            // JOIN button: sticks out of the sign; poke it (its trigger reaches further out than the button)
            var button = new GameObject("JoinButton").transform;
            button.SetParent(root, false);
            button.localPosition = new Vector3(0, 0.4f, 0.72f);
            button.localRotation = Quaternion.Euler(90f, 0f, 0f); // local up = out of the sign, towards the player
            var cap = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cap.name = "Button_Cap";
            Object.DestroyImmediate(cap.GetComponent<Collider>());
            cap.transform.SetParent(button, false);
            cap.transform.localPosition = new Vector3(0, 0.06f, 0);
            cap.transform.localScale = new Vector3(1.0f, 0.12f, 0.26f); // x wide, y sticks out, z tall
            cap.GetComponent<Renderer>().sharedMaterial = buttonMat;
            var trigger = button.gameObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0, 0.12f, 0);
            trigger.size = new Vector3(1.0f, 0.24f, 0.28f);
            button.gameObject.layer = 2; // Ignore Raycast: hands don't climb on it
            var join = Label(button, "Label", "JOIN", Vector3.zero, 0.15f, Color.white);
            join.transform.position = button.position + root.forward * 0.125f;
            join.transform.rotation = Quaternion.LookRotation(-root.forward, Vector3.up);

            // the figure floating above, on a glowing ring, lit in the accent colour
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Glow_Ring";
            Object.DestroyImmediate(ring.GetComponent<Collider>());
            ring.transform.SetParent(root, false);
            ring.transform.localPosition = new Vector3(0, 1.23f, 0);
            ring.transform.localScale = new Vector3(1.3f, 0.01f, 1.3f);
            ring.GetComponent<Renderer>().sharedMaterial = glow;
            var light = new GameObject("Figure_Light").AddComponent<Light>();
            light.transform.SetParent(root, false);
            light.transform.localPosition = new Vector3(0, 1.6f + figureHeight * 0.5f, 1.4f);
            light.type = LightType.Point; light.color = accent; light.intensity = 3f; light.range = figureHeight + 4f;
            light.shadows = LightShadows.None;

            var figure = new GameObject("Figure").transform;
            figure.SetParent(root, false);
            figure.localPosition = new Vector3(0, 1.55f, 0);
            if (figureAsset) PlaceFigure(figure, figureAsset, figureHeight, root.forward);
            else Debug.LogWarning("[Snowman] No model for the " + title + " pedestal (import the samples).");

            var p = root.gameObject.AddComponent<ModePedestal>();
            p.mode = mode;
            p.sceneName = sceneName;
            p.figure = figure;
            p.buttonLabel = join;
            button.gameObject.AddComponent<PedestalButton>().pedestal = p;
            return p;
        }

        /// The model, shrunk to `height`, standing on `parent` (centred), facing the players. No colliders.
        static void PlaceFigure(Transform parent, GameObject asset, float height, Vector3 towardsPlayers)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = asset.name + " (figure)";
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) { t.gameObject.layer = 2; GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0); }
            var anim = go.GetComponentInChildren<Animation>();
            if (anim && anim.GetClip("Idle")) { anim.clip = anim.GetClip("Idle"); anim.playAutomatically = true; }
            else
            {   // .glb monsters: glTFast's clips only play through MonsterClipPlayer (see AddSlushcrawler)
                var clips = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(asset)).OfType<AnimationClip>()
                    .Where(c => !c.name.StartsWith("__preview__")).ToArray();
                if (clips.Length > 0)
                {
                    var cp = go.AddComponent<SnowmanImprection.Monsters.MonsterClipPlayer>();
                    cp.clips = clips;
                    cp.startClip = clips.Any(c => c.name == "Idle") ? "Idle" : clips[0].name;
                }
            }

            var t0 = go.transform;
            var keepRot = t0.localRotation; // the importer's axis fix
            t0.SetPositionAndRotation(Vector3.zero, keepRot);
            var b = FigureBounds(go);
            float s = b.size.y > 0.01f ? height / b.size.y : 1f;
            t0.localScale = t0.localScale * s;
            t0.SetParent(parent, false);
            // models face +Z in Unity (glTF import): turn to the players. The snowman has a NoseTip bone,
            // which says exactly where its front is.
            t0.localRotation = Quaternion.Inverse(parent.rotation) * Quaternion.LookRotation(towardsPlayers, Vector3.up) * keepRot;
            var nose = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.Contains("NoseTip"));
            if (nose)
            {
                var front = Vector3.ProjectOnPlane(nose.position - FigureBounds(go).center, Vector3.up);
                if (front.sqrMagnitude > 1e-6f)
                    t0.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(front, towardsPlayers, Vector3.up), Vector3.up) * t0.rotation;
            }
            b = FigureBounds(go);
            t0.position += new Vector3(parent.position.x - b.center.x, parent.position.y - b.min.y, parent.position.z - b.center.z);
        }

        static Bounds FigureBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs.Skip(1)) b.Encapsulate(r.bounds);
            return b;
        }

        // ------------------------------------------------------------------ small helpers
        static GameObject Block(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        static TextMesh Label(Transform parent, string name, string text, Vector3 localPos, float letterHeight, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0, 180f, 0); // readable from the parent's +z side
            var t = go.AddComponent<TextMesh>();
            var fontPath = Find("DejaVuSansMono-Bold", "Font");
            var font = fontPath != null ? AssetDatabase.LoadAssetAtPath<Font>(fontPath) : LobbyComputer.DefaultFont();
            t.font = font;
            t.fontSize = 64;
            t.characterSize = letterHeight / (64 * 0.1f);
            t.anchor = TextAnchor.MiddleCenter;
            t.alignment = TextAlignment.Center;
            t.color = c;
            t.text = text;
            var mr = go.GetComponent<MeshRenderer>();
            if (font) mr.sharedMaterial = font.material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return t;
        }

        static void AddPointLight(string name, Vector3 pos, Color c, float intensity, float range)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.position = pos;
            l.type = LightType.Point; l.color = c;
            l.intensity = Mathf.Min(intensity, 20f); // Anthony's rule: never above 20
            l.range = range;
            l.shadows = LightShadows.None;
        }

        /// Lit material (URP Lit or Standard) with one of the map's textures when it's there.
        /// Saved by SaveGeneratedMaterials under its name, so names must be unique.
        static Material LitMaterial(string name, Color c, string texture, Vector2 tiling)
        {
            Shader sh = null;
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null) sh = Shader.Find("Universal Render Pipeline/Lit");
            if (!sh) sh = Shader.Find("Standard");
            var m = new Material(sh) { name = name };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            var texPath = Find(texture, "Texture2D");
            if (texPath != null)
            {
                m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                m.mainTextureScale = tiling;
            }
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.1f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.1f);
            return m;
        }

        static Material UnlitMaterial(string name, Color c)
        {
            var m = Unlit(c);
            m.name = name;
            return m;
        }
    }
}
