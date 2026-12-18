// Snowman Imprection - Build Game Scene: the Survival map's look and extras
//   * new textures + materials for the mines, caves and the snowy forest (SurvivalTextures), the lobby keeps its own
//   * light and fog per area (SurvivalAtmosphere) and the moonlight it controls
//   * a pine forest: more trees on the snow (made in code, with trunk + crown colliders, so you can climb them)
//   * more Slushcrawlers in the forest
//   * spider webs in the corners and on the ceilings of the mines (more in the deep levels and the spider nests)
//   * FloorRescue on the player (gets you out if you get stuck under the floor)
// Called from BuildNow (SnowmanSceneBuilder.cs) for the Survival scene only.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using SnowmanImprection.Monsters;
using SnowmanImprection.World;
using UnityEditor;
using UnityEngine;

namespace SnowmanImprection.EditorTools
{
    public static partial class SnowmanSceneBuilder
    {
        const string SurvivalMeshDir = OutDir + "/SurvivalMeshes";
        static Material webMaterial;

        /// Tile size (metres per UV unit) the map's Blender script used for each original texture.
        static readonly Dictionary<string, float> MapTile = new()
        {
            { "M_MineCeiling", 5f }, { "M_StoneWall", 4f }, { "M_Granite", 4f }, { "M_Dirt", 4f }, { "M_Wood", 3f },
            { "M_FrostGrass", 10f }, { "M_SnowGrass", 6f }, { "M_CliffRock", 10f },
        };

        // ------------------------------------------------------------------ textures
        /// Swaps the map's pixel textures for the new detailed ones everywhere except the lobby.
        static void ApplySurvivalTextures(Transform map)
        {
            if (!map) return;
            SurvivalTextures.ForgetCache();
            int swapped = 0;
            foreach (var r in map.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.StartsWith("Lobby")) continue;
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i]) continue;
                    var nm = mats[i].name.Replace(" (Instance)", "");
                    var k = KindFor(nm, r.name);
                    if (k == null || !MapTile.TryGetValue(BaseName(nm), out float tile)) continue;
                    mats[i] = SurvivalTextures.Material(k, tile / k.metres, "_" + BaseName(nm).Substring(2));
                    changed = true;
                }
                if (changed) { r.sharedMaterials = mats; swapped++; }
            }
            Debug.Log($"[Snowman] Survival textures on {swapped} map pieces.");
        }

        static string BaseName(string matName)
        {
            foreach (var k in MapTile.Keys) if (matName.StartsWith(k)) return k;
            return matName;
        }

        static SurvivalTextures.Kind KindFor(string mat, string piece)
        {
            bool tree = piece.StartsWith("Outdoor_Trees");
            if (mat.StartsWith("M_MineCeiling")) return SurvivalTextures.Rock;
            if (mat.StartsWith("M_Dirt")) return SurvivalTextures.MineFloor;
            // mine walls are natural stone and rock; only the built stone (boss door frame, crystal pedestal) is blocks
            if (mat.StartsWith("M_StoneWall"))
                return piece.StartsWith("BossDoor") || piece.StartsWith("CrystalCave_Pedestal") ? SurvivalTextures.StoneBlocks : SurvivalTextures.CaveStone;
            if (mat.StartsWith("M_Granite")) return SurvivalTextures.Granite;
            if (mat.StartsWith("M_Wood")) return tree ? SurvivalTextures.Bark : SurvivalTextures.Timber;
            if (mat.StartsWith("M_FrostGrass")) return SurvivalTextures.Snow;
            if (mat.StartsWith("M_SnowGrass")) return tree ? SurvivalTextures.Needles : SurvivalTextures.Snow;
            if (mat.StartsWith("M_CliffRock")) return piece.StartsWith("BossArena") || piece.StartsWith("Mines") ? SurvivalTextures.Rock : SurvivalTextures.CliffRock;
            return null;
        }

        // ------------------------------------------------------------------ light
        static void BuildSurvivalAtmosphere(Light moon)
        {
            // starting look (the forest); SurvivalAtmosphere blends to each area's look while playing
            moon.intensity = 0.55f;
            moon.color = new Color(0.66f, 0.76f, 1f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.2f, 0.26f, 0.42f);
            RenderSettings.ambientEquatorColor = new Color(0.13f, 0.16f, 0.24f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.22f, 0.27f);
            RenderSettings.fogColor = new Color(0.07f, 0.1f, 0.16f);
            RenderSettings.fogDensity = 0.011f;
            var atmo = new GameObject("Survival Atmosphere").AddComponent<SurvivalAtmosphere>();
            atmo.moon = moon;
            atmo.moonIntensity = 0.55f;
        }

        // ------------------------------------------------------------------ forest
        static Collider TerrainCollider(Transform map)
        {
            var t = map ? FindDeep(map, "Terrain") : null;
            return t ? t.GetComponent<Collider>() : null;
        }

        /// Spots on open snow: on the Terrain itself (not rock, cliffs or trees), not steep, away from the
        /// tower, the mines entrance and each other. 'clearRadius' metres around the spot must be free.
        static List<(Vector3 pos, Vector3 normal)> ForestSpots(Transform map, int count, float spacing, float clearRadius, List<Vector3> avoid, float avoidRadius, int seed)
        {
            var result = new List<(Vector3, Vector3)>();
            var terrain = TerrainCollider(map);
            if (!terrain) { Debug.LogWarning("[Snowman] No Terrain in the map: no forest extras."); return result; }
            Physics.SyncTransforms();
            var b = terrain.bounds;
            var rnd = new System.Random(seed);
            float R(float a, float c) => a + (float)rnd.NextDouble() * (c - a);
            var keepOut = new List<(Vector3 p, float r)>();
            foreach (var n in new[] { "PlayerSpawn", "Mines_Entrance", "Exit_Balcony" })
            {
                var t = FindDeep(map, n);
                if (t) keepOut.Add((t.position, n == "Mines_Entrance" ? 26f : 24f));
            }
            foreach (var t in map.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Shaft_Wall") || t.name.StartsWith("Scaffold"))
                {
                    var rr = t.GetComponent<Renderer>();
                    if (rr) keepOut.Add((rr.bounds.center, Mathf.Max(rr.bounds.extents.x, rr.bounds.extents.z) + 10f));
                }

            for (int tries = 0; tries < count * 60 && result.Count < count; tries++)
            {
                float x = R(b.min.x + 24f, b.max.x - 24f), z = R(b.min.z + 24f, b.max.z - 24f);
                var top = new Vector3(x, b.max.y + 60f, z);
                if (!Physics.Raycast(top, Vector3.down, out var hit, b.size.y + 200f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (hit.collider != terrain || hit.normal.y < 0.82f) continue;
                var p = hit.point;
                bool bad = false;
                foreach (var k in keepOut) if (Flat(k.p - p).magnitude < k.r) { bad = true; break; }
                if (!bad && avoid != null) foreach (var a in avoid) if (Flat(a - p).magnitude < avoidRadius) { bad = true; break; }
                if (!bad) foreach (var (q, _) in result) if (Flat(q - p).magnitude < spacing) { bad = true; break; }
                if (bad) continue;
                // nothing else (rocks, cliffs, old trees, the tower) in the way
                foreach (var c in Physics.OverlapCapsule(p + Vector3.up * (clearRadius + 0.5f), p + Vector3.up * 9f, clearRadius, ~0, QueryTriggerInteraction.Ignore))
                    if (c != terrain) { bad = true; break; }
                if (bad) continue;
                result.Add((p, hit.normal));
            }
            return result;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// More pine trees on the snow, and the map's own trees in the new bark and needles.
        static void BuildForest(Transform map, int count)
        {
            if (!map) return;
            var avoid = map.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("MonsterSpawn_Forest")).Select(t => t.position).ToList();
            var spots = ForestSpots(map, count, 7f, 1.4f, avoid, 5f, 4242);
            if (spots.Count == 0) return;
            Directory.CreateDirectory(SurvivalMeshDir);
            var bark = SurvivalTextures.Material(SurvivalTextures.Bark, 1f, "_Pine");
            var needles = SurvivalTextures.Material(SurvivalTextures.Needles, 1f, "_Pine");
            var snow = SurvivalTextures.Material(SurvivalTextures.Snow, 1f, "_Pine");
            var meshes = new Mesh[3]; var hulls = new Mesh[3];
            for (int v = 0; v < 3; v++)
            {
                meshes[v] = SaveMesh(PineMesh(v), "Pine_" + v);
                hulls[v] = SaveMesh(PineHull(v), "PineHull_" + v);
            }
            var parent = new GameObject("Outdoor_PineForest").transform; // "Outdoor" = forest for the area sounds and light
            parent.SetParent(map, true);
            var rnd = new System.Random(99);
            int i = 0;
            foreach (var (p, n) in spots)
            {
                int v = rnd.Next(3);
                float s = 0.8f + (float)rnd.NextDouble() * 0.55f;
                var go = new GameObject("Outdoor_Pine_" + (i++));
                go.transform.SetParent(parent, false);
                go.transform.position = p - Vector3.up * 0.3f;
                go.transform.rotation = Quaternion.Euler((float)rnd.NextDouble() * 4f - 2f, (float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 4f - 2f);
                go.transform.localScale = Vector3.one * s;
                go.AddComponent<MeshFilter>().sharedMesh = meshes[v];
                go.AddComponent<MeshRenderer>().sharedMaterials = new[] { bark, needles, snow };
                var trunk = go.AddComponent<CapsuleCollider>();
                trunk.radius = 0.45f; trunk.height = 7f; trunk.center = new Vector3(0, 3.5f, 0);
                var crown = go.AddComponent<MeshCollider>();
                crown.sharedMesh = hulls[v];
                crown.convex = true;
                GameObjectUtility.SetStaticEditorFlags(go, (StaticEditorFlags)~0);
            }
            Debug.Log($"[Snowman] Planted {spots.Count} pine trees in the snowy forest.");
        }

        static Mesh SaveMesh(Mesh m, string name)
        {
            string path = SurvivalMeshDir + "/" + name + ".asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            m.name = name;
            if (old) { EditorUtility.CopySerialized(m, old); Object.DestroyImmediate(m); return old; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// A snowy pine: a tapered trunk (bark), 5-6 drooping tiers of jagged needles, each with a snow cap.
        /// Submeshes: 0 bark, 1 needles, 2 snow. UVs in tiles (bark 2 m, needles 4 m, snow 8 m). About 13-17 m tall.
        static Mesh PineMesh(int variant)
        {
            var rnd = new System.Random(500 + variant);
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var subs = new[] { new List<int>(), new List<int>(), new List<int>() };
            float height = 13f + variant * 2f;
            const int sides = 10;

            // a ring of sides+1 points (the last repeats the first, for the texture seam); jag = every other point
            // sticks out (the jagged needle skirt), droop = how far the sticking-out points hang down
            void Ring(float y, float r, float jag, float uScale, float vy, List<Vector3> vs, float droop, int seed)
            {
                for (int i = 0; i <= sides; i++)
                {
                    float a = i / (float)sides * Mathf.PI * 2f;
                    float rr = r * (1f + (i % 2 == 0 ? jag : -jag));
                    vs.Add(new Vector3(Mathf.Cos(a) * rr, y - droop * (i % 2 == 0 ? 1f : 0.4f), Mathf.Sin(a) * rr));
                    uv.Add(new Vector2(i / (float)sides * uScale, vy));
                }
            }
            void Band(int sub, int lo, int hi)
            {
                for (int i = 0; i < sides; i++)
                    subs[sub].AddRange(new[] { lo + i, hi + i, hi + i + 1, lo + i, hi + i + 1, lo + i + 1 });
            }

            // trunk
            int t0 = v.Count; Ring(-0.5f, 0.5f, 0f, 1.5f, 0f, v, 0f, 0);
            int t1 = v.Count; Ring(height * 0.6f, 0.18f, 0f, 1.5f, height * 0.6f / 2f, v, 0f, 0);
            Band(0, t0, t1);

            // tiers, bottom to top
            int tiers = 5 + variant % 2;
            float y = height * 0.18f;
            for (int k = 0; k < tiers; k++)
            {
                float f = k / (float)(tiers - 1);
                float r = Mathf.Lerp(4.2f, 1.1f, f) * R(0.9f, 1.1f);
                float tierH = Mathf.Lerp(4.6f, 2.6f, f);
                float top = y + tierH;
                float droop = Mathf.Lerp(0.9f, 0.3f, f);
                // underside (from the trunk out to the skirt), outer cone (skirt up to the tip) and the snow cap
                int hub = v.Count; Ring(y + 0.4f, 0.25f, 0f, r * 2f / 4f, 0f, v, 0f, k);
                int skirt = v.Count; Ring(y, r, 0.16f, r * 6.28f / 4f, 0f, v, droop, k);
                Band(1, hub, skirt); // the underside, facing down
                int mid = v.Count; Ring(Mathf.Lerp(y, top, 0.45f), r * 0.55f, 0.1f, r * 3.4f / 4f, tierH * 0.45f / 4f, v, droop * 0.3f, k);
                int tip = v.Count; Ring(top, 0.05f, 0f, 0.1f, tierH / 4f, v, 0f, k);
                Band(1, skirt, mid);
                // snow lies on the upper half of each tier
                int s0 = v.Count; Ring(Mathf.Lerp(y, top, 0.45f) + 0.06f, r * 0.57f, 0.1f, r * 3.6f / 8f, 0f, v, droop * 0.3f, k);
                int s1 = v.Count; Ring(top + 0.08f, 0.05f, 0f, 0.1f, tierH * 0.55f / 8f, v, 0f, k);
                Band(2, s0, s1);
                Band(1, mid, tip);
                y += tierH * 0.62f;
            }

            var m = new Mesh();
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.subMeshCount = 3;
            for (int s = 0; s < 3; s++) m.SetTriangles(subs[s], s);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        /// A simple cone round the crown, for climbing and bumping into (convex collider).
        static Mesh PineHull(int variant)
        {
            float height = 13f + variant * 2f;
            var v = new List<Vector3>();
            var tri = new List<int>();
            const int sides = 8;
            float y0 = height * 0.18f - 0.6f;
            for (int i = 0; i < sides; i++)
            {
                float a = i / (float)sides * Mathf.PI * 2f;
                v.Add(new Vector3(Mathf.Cos(a) * 3.6f, y0, Mathf.Sin(a) * 3.6f));
            }
            v.Add(new Vector3(0, height, 0));
            v.Add(new Vector3(0, y0, 0));
            for (int i = 0; i < sides; i++)
            {
                tri.AddRange(new[] { i, sides, (i + 1) % sides });
                tri.AddRange(new[] { i, (i + 1) % sides, sides + 1 });
            }
            var m = new Mesh();
            m.SetVertices(v);
            m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// Spots for more forest zombies: open snow far from the tower and from each other.
        static List<Transform> ForestZombieSpots(Transform map, int count)
        {
            var result = new List<Transform>();
            if (!map) return result;
            var avoid = map.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("MonsterSpawn_Forest")).Select(t => t.position).ToList();
            var spawn = FindDeep(map, "PlayerSpawn");
            var spots = ForestSpots(map, count * 6, 30f, 1f, avoid, 25f, 777);
            if (spots.Count < count) spots = ForestSpots(map, count * 6, 18f, 1f, avoid, 18f, 777); // not enough room 30 m apart
            if (spots.Count < count) Debug.LogWarning($"[Snowman] Only found room for {spots.Count} of {count} forest zombies.");
            // furthest from the tower first, so the area round the tower stays a little safer
            if (spawn) spots = spots.OrderByDescending(s => Flat(s.pos - spawn.position).magnitude).ToList();
            var parent = new GameObject("Forest Zombie Spots").transform;
            foreach (var (p, _) in spots.Take(count))
            {
                var t = new GameObject("ForestZombieSpot_" + result.Count).transform;
                t.SetParent(parent, false);
                t.position = p + Vector3.up * 0.5f;
                t.rotation = Quaternion.Euler(0, result.Count * 97f, 0);
                result.Add(t);
            }
            return result;
        }

        // ------------------------------------------------------------------ webs
        /// The silk material, shared by the decorative webs and the ones the spiders spin.
        static Material WebMaterial()
        {
            if (webMaterial) return webMaterial;
            Directory.CreateDirectory(OutDir + "/Materials");
            const string path = OutDir + "/Materials/Survival_Web.mat";
            Shader sh = null;
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null) sh = Shader.Find("Universal Render Pipeline/Lit");
            if (!sh) sh = Shader.Find("Standard");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = !m;
            if (isNew) m = new Material(sh) { name = "Survival_Web" };
            var c = new Color(0.82f, 0.84f, 0.86f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.6f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.6f);
            if (m.HasProperty("_EmissionColor"))
            {   // a faint sheen so webs show as pale threads in the dark, bright in the flashlight
                m.SetColor("_EmissionColor", new Color(0.09f, 0.095f, 0.1f));
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            m.enableInstancing = true;
            if (isNew) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
            return webMaterial = m;
        }

        /// Webs stretched across the corners and under the ceilings of the mines' rooms: some in every upper
        /// junction, more in the deep levels, lots in the spider nests.
        static void BuildMineWebs(Transform map)
        {
            if (!map) return;
            Physics.SyncTransforms();
            Directory.CreateDirectory(SurvivalMeshDir);
            var meshes = new Mesh[3];
            for (int i = 0; i < 3; i++) meshes[i] = SaveMesh(SpiderWeb.BuildMesh(11 + i * 2, 7 + i, 0.012f, 17 + i * 101), "SpiderWeb_" + i);
            var mat = WebMaterial();
            var parent = new GameObject("Mines_Webs").transform; // "Mines" = mines for the area sounds and light
            var rnd = new System.Random(31337);
            int made = 0;

            foreach (var marker in map.GetComponentsInChildren<Transform>(true))
            {
                string n = marker.name;
                bool deep = n.StartsWith("Patrol_Deep"), nest = n.StartsWith("Nest_Deep");
                bool upper = !deep && n.StartsWith("Patrol_");
                if (!deep && !nest && !upper) continue;
                float chance = nest ? 1f : deep ? 0.65f : 0.45f;
                var from = marker.position + Vector3.up * 2f;
                // the four upper corners of the room
                for (int k = 0; k < 4; k++)
                {
                    if (rnd.NextDouble() > chance) continue;
                    var dir = Quaternion.Euler(-38f - (float)rnd.NextDouble() * 12f, 45f + k * 90f + (float)rnd.NextDouble() * 20f - 10f, 0) * Vector3.forward;
                    if (!MineHit(from, dir, out var hit)) continue;
                    float radius = Mathf.Min(hit.distance * 0.45f, nest ? 3.4f : 2.6f) * (0.75f + (float)rnd.NextDouble() * 0.4f);
                    if (radius < 0.8f) continue;
                    Web(parent, hit.point - dir * radius * 0.35f, -dir, radius, meshes[rnd.Next(3)], mat, made++);
                }
                // flat webs under the ceiling (nests always, deep rooms sometimes)
                int ceiling = nest ? 3 : deep && rnd.NextDouble() < 0.35 ? 1 : 0;
                for (int k = 0; k < ceiling; k++)
                {
                    var off = new Vector3((float)rnd.NextDouble() * 10f - 5f, 0, (float)rnd.NextDouble() * 10f - 5f);
                    if (!MineHit(from + off, Vector3.up, out var hit) || hit.distance > 20f) continue;
                    Web(parent, hit.point - Vector3.up * 0.35f, Vector3.down, 2.2f + (float)rnd.NextDouble() * 1.5f, meshes[rnd.Next(3)], mat, made++);
                }
                // old webs on the floor along the walls of the nests
                if (nest)
                    for (int k = 0; k < 2; k++)
                    {
                        var dir = Quaternion.Euler(0, (float)rnd.NextDouble() * 360f, 0) * Vector3.forward;
                        if (!MineHit(from, dir, out var wall) || wall.distance < 3f) continue;
                        var spot = wall.point - dir * 1.6f;
                        if (!MineHit(spot, Vector3.down, out var floor) || floor.distance > 6f) continue;
                        Web(parent, floor.point + Vector3.up * 0.03f, Vector3.up, 1.6f, meshes[rnd.Next(3)], mat, made++);
                    }
            }
            Debug.Log($"[Snowman] {made} spider webs in the mines.");
        }

        static bool MineHit(Vector3 from, Vector3 dir, out RaycastHit hit)
        {
            if (Physics.Raycast(from, dir, out hit, 30f, ~0, QueryTriggerInteraction.Ignore))
            {
                for (var t = hit.collider.transform; t; t = t.parent) if (t.name.StartsWith("Mines")) return true;
            }
            return false;
        }

        static void Web(Transform parent, Vector3 pos, Vector3 normal, float radius, Mesh mesh, Material mat, int i)
        {
            var go = new GameObject("Mines_Web_" + i);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var tangent = Vector3.ProjectOnPlane(Quaternion.Euler(0, i * 53f, 0) * Vector3.forward, normal);
            if (tangent.sqrMagnitude < 0.001f) tangent = Vector3.ProjectOnPlane(Vector3.right, normal);
            go.transform.rotation = Quaternion.LookRotation(tangent, normal) * Quaternion.Euler(0, i * 29f, 0);
            go.transform.localScale = Vector3.one * radius;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ the torch (a dispenser item)
        /// Assets/SnowmanImprection/Torch.prefab: a burning torch you pick up like the pickaxe; its flame lights the caves.
        static GameObject TorchPrefab()
        {
            const string prefabPath = OutDir + "/Torch.prefab";
            var wood = SurvivalTextures.Material(SurvivalTextures.Timber, 0.6f, "_Torch");
            var cloth = SaveMat(LitColor("Survival_TorchCloth", new Color(0.22f, 0.16f, 0.1f), 0f));
            var flameUnlit = Unlit(new Color(1f, 0.62f, 0.2f)); flameUnlit.name = "Survival_TorchFlame";
            var flameMat = SaveMat(flameUnlit);

            var root = new GameObject("Torch");
            var handle = Part(root.transform, PrimitiveType.Cylinder, "Handle", new Vector3(0, 0.19f, 0), new Vector3(0.06f, 0.31f, 0.06f), wood);
            Part(root.transform, PrimitiveType.Cylinder, "Wrap", new Vector3(0, 0.48f, 0), new Vector3(0.085f, 0.065f, 0.085f), cloth);
            var flame = Part(root.transform, PrimitiveType.Sphere, "Flame", new Vector3(0, 0.62f, 0), new Vector3(0.11f, 0.2f, 0.11f), flameMat);
            flame.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var lightGo = new GameObject("Flame Light");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0, 0.68f, 0);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point; l.range = 11f; l.intensity = 2.2f; l.color = new Color(1f, 0.64f, 0.32f); l.shadows = LightShadows.None;

            var cap = root.AddComponent<CapsuleCollider>();
            cap.radius = 0.045f; cap.height = 0.7f; cap.center = new Vector3(0, 0.23f, 0);
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 0.6f; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var g = root.AddComponent<SnowmanImprection.Lobby.Grabbable>();
            g.holdRotation = new Vector3(20f, 0f, 0f);
            var torch = root.AddComponent<HandTorch>();
            torch.flameLight = l; torch.flame = flame.transform;
            // shared with everyone in the room, and can go on your back
            root.AddComponent<SnowmanImprection.Net.NetItem>().kind = "Torch";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        static GameObject Part(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material m)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = m;
            return go;
        }

        static Material LitColor(string name, Color c, float smooth)
        {
            Shader sh = null;
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null) sh = Shader.Find("Universal Render Pipeline/Lit");
            if (!sh) sh = Shader.Find("Standard");
            var m = new Material(sh) { name = name };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            return m;
        }

        /// Saves a material made in code under its name (replacing the old one's settings), so prefabs can use it.
        static Material SaveMat(Material m)
        {
            Directory.CreateDirectory(OutDir + "/Materials");
            string path = OutDir + "/Materials/" + m.name + ".mat";
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old) { old.shader = m.shader; old.CopyPropertiesFromMaterial(m); EditorUtility.SetDirty(old); Object.DestroyImmediate(m); return old; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // ------------------------------------------------------------------ the shop TV
        /// A TV on a stand to the LEFT of the shop box (as the player sees it), in line with the box's front and
        /// turned a little towards the box: SHOP tab (pick an item, DISPENSE) and SELL tab (open the door, sell).
        static void BuildDispenserScreen(GameObject boxGo, Vector3 facing, SnowmanImprection.Lobby.SnowmanOS os)
        {
            var body = FindDeep(boxGo.transform, "ShopBox_Body")?.GetComponent<Renderer>();
            if (!body) return;
            var b = body.bounds;
            Vector3 playerLeft = Vector3.Cross(Vector3.up, facing).normalized;
            float halfW = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(playerLeft.x), 0, Mathf.Abs(playerLeft.z))));
            float halfD = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(facing.x), 0, Mathf.Abs(facing.z))));
            var go = new GameObject("Shop TV");
            // TV is 2.6 m wide: its centre 1.3 m + a 0.5 m gap past the box's left side, front level with the box's front
            go.transform.position = new Vector3(b.center.x, b.min.y, b.center.z) + facing * (halfD - 0.2f) + playerLeft * (halfW + 1.8f);
            // its front (-Z) faces the player, turned 15 degrees towards the box
            var toPlayer = Quaternion.AngleAxis(15f, Vector3.up) * facing;
            go.transform.rotation = Quaternion.LookRotation(-toPlayer, Vector3.up);
            var screen = go.AddComponent<SnowmanImprection.Lobby.DispenserScreen>();
            screen.box = boxGo.GetComponent<SnowmanImprection.Lobby.ShopBox>();
            screen.bodyMaterial = body.sharedMaterial;
            if (os) { screen.screenMaterial = os.uiMaterial; screen.font = os.font; }
        }

        // ------------------------------------------------------------------ all of it
        static void BuildSurvivalExtras(Transform map, Light moon, GameObject player)
        {
            if (player && !player.GetComponent<FloorRescue>()) player.AddComponent<FloorRescue>();
            if (moon) BuildSurvivalAtmosphere(moon);
            if (!map) return;
            ApplySurvivalTextures(map);
            BuildForest(map, 110);
            BuildMineWebs(map);
        }
    }
}
