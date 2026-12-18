// Snowman Imprection - Build Game Scene: Be the Monster map 2, FOREST
// A night forest, 200 x 200 m (small enough that the monster finds people), far more open than the Foundation:
//   * rolling ground with a big hill (north-east), a raised rocky plateau (west), a stream ravine,
//     steep cliffs all round the edge (and invisible walls behind them)
//   * a few hundred pines and dead trees in dense stands, with clearings and three trails between them
//   * boulders, fallen logs, bushes to hide in, three rock shelters (small caves) to duck into
//   * SURVIVOR CAMP in the south-west (tents, a campfire): every survivor starts here, together
//   * THE DEN in the far north-east corner, about 190 m away: the monster starts here
// Spawns are the "Survivor Spawn" / "Monster Spawn" objects under the map: move them to change where
// people start (BtmMap.survivorSpawns / monsterSpawns).
// Trees have two LODs and only trunks collide (you can climb them). Everything else is static.

using System.Collections.Generic;
using SnowmanImprection.BeTheMonster;
using UnityEngine;

namespace SnowmanImprection.EditorTools
{
    public static partial class SnowmanSceneBuilder
    {
        const float ForestHalf = 100f;
        /// The layout below was drawn for a 360 m forest; FS shrinks it to 200 m (heights shrink with it so slopes stay the same).
        const float FS = 0.55f;
        static Vector2 FV(float x, float z) => new Vector2(x * FS, z * FS);
        static readonly Vector2 ForestCamp = FV(-120f, -120f);
        static readonly Vector2 ForestDen = FV(125f, 130f);

        // clearings: centre, radius
        static readonly (Vector2 c, float r)[] ForestClearings =
        {
            (ForestCamp, 18f), (ForestDen, 16f), (FV(0f, 0f), 16f), (FV(-40f, 95f), 10f),
            (FV(95f, -65f), 11f), (FV(-95f, 40f), 9f),
        };

        // trails (polylines)
        static readonly Vector2[][] ForestTrails =
        {
            new[] { ForestCamp, FV(-70f, -60f), FV(-20f, -25f), Vector2.zero, FV(50f, 50f), FV(90f, 100f), ForestDen },
            new[] { Vector2.zero, FV(-50f, 20f), FV(-95f, 40f), FV(-40f, 95f) },
            new[] { Vector2.zero, FV(45f, -30f), FV(95f, -65f) },
        };

        static readonly Vector2[] ForestStream = { FV(-175f, 75f), FV(-120f, 80f), FV(-60f, 55f), FV(-25f, 30f), FV(20f, 0f), FV(60f, -20f), FV(120f, -10f), FV(175f, 10f) };

        static readonly Vector2[] ForestShelters = { FV(-60f, -25f), FV(75f, 15f), FV(-110f, 70f) };

        static float DistToPolyline(Vector2 p, Vector2[] line)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < line.Length; i++)
            {
                var a = line[i]; var b = line[i + 1];
                var ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, (p - (a + ab * t)).magnitude);
            }
            return best;
        }

        static float ForestRawHeight(float x, float z)
        {
            float sd = DistToPolyline(new Vector2(x, z), ForestStream) / FS;
            x /= FS; z /= FS; // the original 360 m layout
            float h = BtmMeshGen.Fbm(x / 90f, z / 90f, 0.3f, 3, 11) * 9f + BtmMeshGen.Fbm(x / 28f, z / 28f, 1.7f, 2, 12) * 2.2f;
            h += 20f * Mathf.Exp(-((x - 60f) * (x - 60f) + (z - 55f) * (z - 55f)) / (2f * 50f * 50f)); // the hill
            float pd = new Vector2(x + 95f, z - 40f).magnitude;
            h += 11f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(34f, 58f, pd)));          // the plateau
            h -= 5f * Mathf.Exp(-sd * sd / (2f * 7f * 7f));                                         // the ravine
            float e = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            if (e > 150f) h += (e - 150f) * (e - 150f) * 0.06f;                                       // edge cliffs
            return h * FS;
        }

        static float ForestHeight(float x, float z)
        {
            float h = ForestRawHeight(x, z);
            var p = new Vector2(x, z);
            foreach (var (c, r) in ForestClearings)
            {   // clearings are flattened (the camp and the den most)
                float d = (p - c).magnitude;
                if (d > r + 14f) continue;
                float k = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(r * 0.6f, r + 14f, d));
                h = Mathf.Lerp(h, ForestRawHeight(c.x, c.y), k);
            }
            return h;
        }

        static void BuildForest(Vector3 origin)
        {
            var map = NewMap(1, "FOREST",
                "A huge night forest. Dense pines, rocky hills and a stream ravine. Survivors start together at the camp; the monster starts in its den on the far side.",
                new Color(0.4f, 0.9f, 0.45f), origin);
            var root = map.transform;
            var ground = new GameObject("Ground").transform; ground.SetParent(root, false);
            var trees = new GameObject("Trees").transform; trees.SetParent(root, false);
            var props = new GameObject("Props").transform; props.SetParent(root, false);
            var lights = new GameObject("Lights").transform; lights.SetParent(root, false);
            var rnd = new System.Random(4242);
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            Vector3 G(float x, float z) => new Vector3(x, ForestHeight(x, z), z);

            // ---- ground: 4 x 4 chunks
            var grass = BtmMatSample("Forest_Ground", new Color(0.42f, 0.48f, 0.4f), "T_FrostGrass", Vector2.one);
            const int chunks = 4, cells = 40;
            float cw = ForestHalf * 2f / chunks;
            for (int cz = 0; cz < chunks; cz++)
                for (int cx = 0; cx < chunks; cx++)
                {
                    var d = BtmMeshGen.Terrain(-ForestHalf + cx * cw, -ForestHalf + cz * cw, cw, cw, cells, cells, ForestHeight, 6f);
                    var mesh = BtmMesh(d, "Forest_Ground_" + cx + "_" + cz);
                    MeshObject(ground, "Forest Floor " + cx + "_" + cz, mesh, new[] { grass }, Vector3.zero, Quaternion.identity, Vector3.one, true);
                }
            // invisible walls behind the edge cliffs
            foreach (var (pos, size) in new[] {
                         (new Vector3(0, 40, ForestHalf - 4f), new Vector3(ForestHalf * 2, 120, 2)), (new Vector3(0, 40, -ForestHalf + 4f), new Vector3(ForestHalf * 2, 120, 2)),
                         (new Vector3(ForestHalf - 4f, 40, 0), new Vector3(2, 120, ForestHalf * 2)), (new Vector3(-ForestHalf + 4f, 40, 0), new Vector3(2, 120, ForestHalf * 2)) })
            {
                var w = new GameObject("Boundary Rock Wall");
                w.transform.SetParent(root, false);
                w.transform.localPosition = pos;
                w.AddComponent<BoxCollider>().size = size;
            }

            // ---- tree meshes: 3 pines (each with a far LOD) and 2 dead trees
            var bark = BtmMatSample("Forest_Bark", new Color(0.36f, 0.28f, 0.22f), "T_Wood", Vector2.one);
            var needles = BtmMat("Forest_Needles", new Color(0.12f, 0.24f, 0.17f), null, Vector2.one, 0.05f);
            var deadBark = BtmMatSample("Forest_DeadBark", new Color(0.3f, 0.27f, 0.25f), "T_Wood", Vector2.one);
            float[] pineH = { 14f, 19f, 25f };
            var pine0 = new Mesh[3]; var pine1 = new Mesh[3];
            for (int i = 0; i < 3; i++)
            {
                pine0[i] = BtmMesh(BtmMeshGen.Pine(pineH[i], 10 + i, false), "Forest_Pine" + i + "_LOD0");
                pine1[i] = BtmMesh(BtmMeshGen.Pine(pineH[i], 10 + i, true), "Forest_Pine" + i + "_LOD1");
            }
            var dead = new[] { BtmMesh(BtmMeshGen.DeadTree(12f, 3), "Forest_DeadTree0"), BtmMesh(BtmMeshGen.DeadTree(16f, 7), "Forest_DeadTree1") };

            bool Open(Vector2 p, float pad)
            {
                foreach (var (c, r) in ForestClearings) if ((p - c).magnitude < r + pad) return true;
                foreach (var t in ForestTrails) if (DistToPolyline(p, t) < 4f + pad * 0.3f) return true;
                foreach (var s in ForestShelters) if ((p - s).magnitude < 14f + pad) return true;
                if (DistToPolyline(p, ForestStream) < 5f) return true;
                return false;
            }

            int treeCount = 0;
            const float spacing = 7.5f;
            for (float z = -ForestHalf + 8f; z < ForestHalf - 8f; z += spacing)
                for (float x = -ForestHalf + 8f; x < ForestHalf - 8f; x += spacing)
                {
                    var p = new Vector2(x + R(-3f, 3f), z + R(-3f, 3f));
                    float dense = BtmMeshGen.Noise(p.x / 45f, p.y / 45f, 3.3f, 21);
                    if (dense < 0.38f || rnd.NextDouble() > 0.35f + dense * 0.6f) continue;
                    if (Open(p, 3f)) continue;
                    var pos = G(p.x, p.y);
                    float scale = R(0.8f, 1.25f);
                    var rot = Quaternion.Euler(0, R(0, 360), 0);
                    var tree = new GameObject("Tree Bark " + treeCount++).transform;
                    tree.SetParent(trees, false);
                    tree.localPosition = pos;
                    tree.localRotation = rot;
                    tree.localScale = Vector3.one * scale;
                    float trunkR, trunkH;
                    if (rnd.NextDouble() < 0.1)
                    {   // dead tree
                        int k = rnd.Next(2);
                        MeshObject(tree, "Dead Tree", dead[k], new[] { deadBark }, Vector3.zero, Quaternion.identity, Vector3.one, false);
                        trunkR = (k == 0 ? 12f : 16f) * 0.035f; trunkH = k == 0 ? 12f : 16f;
                    }
                    else
                    {
                        int k = rnd.Next(3);
                        var l0 = MeshObject(tree, "Pine LOD0", pine0[k], new[] { bark, needles }, Vector3.zero, Quaternion.identity, Vector3.one, false);
                        var l1 = MeshObject(tree, "Pine LOD1", pine1[k], new[] { bark, needles }, Vector3.zero, Quaternion.identity, Vector3.one, false);
                        var lod = tree.gameObject.AddComponent<LODGroup>();
                        lod.SetLODs(new[]
                        {
                            new LOD(0.12f, new Renderer[] { l0.GetComponent<Renderer>() }),
                            new LOD(0.012f, new Renderer[] { l1.GetComponent<Renderer>() }),
                        });
                        lod.RecalculateBounds();
                        trunkR = pineH[k] * 0.028f; trunkH = pineH[k] * 0.75f;
                    }
                    var cap = tree.gameObject.AddComponent<CapsuleCollider>();
                    cap.radius = trunkR * 1.15f;
                    cap.height = trunkH;
                    cap.center = new Vector3(0, trunkH / 2f - 0.5f, 0);
                }

            // ---- rocks, bushes, logs
            var rockMat = BtmMatSample("Forest_Rock", new Color(0.55f, 0.55f, 0.58f), "T_CliffRock", Vector2.one);
            var mossMat = BtmMatSample("Forest_MossRock", new Color(0.4f, 0.48f, 0.38f), "T_Granite", Vector2.one);
            var bushMat = BtmMat("Forest_Bush", new Color(0.1f, 0.2f, 0.13f), null, Vector2.one, 0.05f);
            var logMat = BtmMatSample("Forest_Log", new Color(0.4f, 0.31f, 0.24f), "T_Wood", Vector2.one);
            var rocks = new Mesh[6];
            for (int i = 0; i < rocks.Length; i++) rocks[i] = BtmMesh(BtmMeshGen.Rock(1f, new Vector3(1f, R(0.55f, 0.9f), R(0.8f, 1.2f)), 100 + i), "Forest_Rock" + i);
            var bushMesh = BtmMesh(BtmMeshGen.Rock(1f, new Vector3(1f, 0.7f, 1f), 300, 1, 0.4f), "Forest_Bush");
            var logMesh = BtmMesh(BtmMeshGen.Log(9f, 0.6f, 5), "Forest_Log");

            GameObject Rock(Vector2 p, float size, float sink, Material m, string name = "Rock")
            {
                var g = G(p.x, p.y);
                return MeshObject(props, name, rocks[rnd.Next(rocks.Length)], new[] { m }, g + Vector3.down * size * sink,
                    Quaternion.Euler(R(-12, 12), R(0, 360), R(-12, 12)), Vector3.one * size, true);
            }

            for (int i = 0; i < 45; i++)
            {
                var p = new Vector2(R(-90, 90), R(-90, 90));
                if (Open(p, 0f) && rnd.NextDouble() < 0.8) continue;
                Rock(p, R(1.2f, 5.5f), 0.3f, rnd.NextDouble() < 0.5 ? rockMat : mossMat);
            }
            // the plateau's rocky rim and big boulders on the hill: climbing spots
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI * 2f / 12f;
                var p = FV(-95f, 40f) + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * R(38f, 46f) * FS;
                Rock(p, R(4f, 7f), 0.35f, rockMat, "Plateau Rock");
            }
            for (int i = 0; i < 10; i++)
            {
                var p = FV(60f, 55f) + new Vector2(R(-20, 20), R(-20, 20));
                if (Open(p, 0f)) continue;
                Rock(p, R(5f, 9f), 0.4f, mossMat, "Hill Boulder");
            }
            for (int i = 0; i < 150; i++)
            {
                var p = new Vector2(R(-92, 92), R(-92, 92));
                if (Open(p, -2f)) continue;
                float s = R(1.2f, 2.4f);
                var g = G(p.x, p.y);
                MeshObject(props, "Bush", bushMesh, new[] { bushMat }, g + Vector3.up * s * 0.3f, Quaternion.Euler(0, R(0, 360), 0), new Vector3(s * R(1f, 1.6f), s, s * R(1f, 1.5f)), false);
            }
            for (int i = 0; i < 22; i++)
            {
                var p = new Vector2(R(-88, 88), R(-88, 88));
                if (Open(p, 2f)) continue;
                var g = G(p.x, p.y);
                var rot = Quaternion.Euler(0, R(0, 180), R(-6, 6));
                var log = MeshObject(props, "Wood Log", logMesh, new[] { logMat }, g + Vector3.up * 0.35f, rot, Vector3.one * R(0.8f, 1.3f), false);
                var col = log.AddComponent<CapsuleCollider>();
                col.direction = 0; col.radius = 0.6f; col.height = 9f;
            }

            // ---- three rock shelters: a ring of boulders with a gap, a flat rock roof
            foreach (var s in ForestShelters)
            {
                var c = G(s.x, s.y);
                float gapAngle = R(0, Mathf.PI * 2f);
                for (int i = 0; i < 8; i++)
                {
                    float a = gapAngle + 0.7f + i * (Mathf.PI * 2f - 1.4f) / 7f;
                    var p = new Vector2(s.x + Mathf.Cos(a) * 8f, s.y + Mathf.Sin(a) * 8f);
                    var g = G(p.x, p.y);
                    MeshObject(props, "Shelter Rock", rocks[i % rocks.Length], new[] { rockMat }, new Vector3(g.x, Mathf.Min(g.y, c.y) + 1f, g.z),
                        Quaternion.Euler(0, R(0, 360), 0), new Vector3(4.5f, 5.5f, 4.5f), true);
                }
                MeshObject(props, "Shelter Roof Rock", rocks[0], new[] { mossMat }, c + Vector3.up * 8.5f, Quaternion.Euler(0, R(0, 360), 0), new Vector3(11f, 2.2f, 11f), true);
            }

            // ---- the stream: dark water strips along the ravine
            var water = BtmGlass("Forest_Water", new Color(0.08f, 0.16f, 0.2f), 0.75f);
            for (int i = 0; i + 1 < ForestStream.Length; i++)
            {
                var a = ForestStream[i]; var b = ForestStream[i + 1];
                for (int k = 0; k < 4; k++)
                {
                    var p0 = Vector2.Lerp(a, b, k / 4f); var p1 = Vector2.Lerp(a, b, (k + 1) / 4f);
                    var mid = (p0 + p1) / 2f;
                    float y = Mathf.Min(ForestHeight(p0.x, p0.y), ForestHeight(p1.x, p1.y), ForestHeight(mid.x, mid.y)) + 0.35f;
                    var dir = p1 - p0;
                    Deco(PrimitiveType.Cube, props, "Stream Water", new Vector3(mid.x, y, mid.y), new Vector3(4.5f, 0.05f, dir.magnitude + 1.5f), water,
                        Quaternion.LookRotation(new Vector3(dir.x, 0, dir.y)));
                }
            }

            // ---- SURVIVOR CAMP: tents round a campfire
            var campC = G(ForestCamp.x, ForestCamp.y);
            var tentMat = BtmMat("Forest_Tent", new Color(0.55f, 0.4f, 0.22f), null, Vector2.one, 0.1f);
            var tentData = new MeshData(); BtmMeshGen.Cone(tentData, 0, Vector3.zero, 0f, 4.2f, 3.6f, 4, 77, 0f);
            var tentMesh = BtmMesh(tentData, "Forest_Tent");
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f + 0.4f;
                var p = new Vector2(ForestCamp.x + Mathf.Cos(a) * 13f, ForestCamp.y + Mathf.Sin(a) * 13f);
                var tent = MeshObject(props, "Tent", tentMesh, new[] { tentMat }, G(p.x, p.y), Quaternion.Euler(0, R(0, 90), 0), Vector3.one, false);
                var col = tent.AddComponent<BoxCollider>(); col.center = new Vector3(0, 1.2f, 0); col.size = new Vector3(4f, 2.4f, 4f);
            }
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.PI * 2f / 9f;
                MeshObject(props, "Fire Ring Rock", rocks[i % rocks.Length], new[] { rockMat }, campC + new Vector3(Mathf.Cos(a) * 1.6f, 0.15f, Mathf.Sin(a) * 1.6f), Quaternion.Euler(0, R(0, 360), 0), Vector3.one * 0.5f, false);
            }
            MeshObject(props, "Wood Log", logMesh, new[] { logMat }, campC + new Vector3(0, 0.3f, 0), Quaternion.Euler(0, 30, 0), new Vector3(0.2f, 0.4f, 0.4f), false);
            MeshObject(props, "Wood Log", logMesh, new[] { logMat }, campC + new Vector3(0, 0.3f, 0), Quaternion.Euler(0, 110, 0), new Vector3(0.2f, 0.4f, 0.4f), false);
            Deco(PrimitiveType.Sphere, props, "Campfire Embers", campC + Vector3.up * 0.4f, new Vector3(1.4f, 0.6f, 1.4f), BtmGlow("Forest_Embers", new Color(1f, 0.45f, 0.1f)));
            BtmLight(lights, "Campfire Light", campC + Vector3.up * 1.6f, new Color(1f, 0.55f, 0.2f), 5f, 30f);
            foreach (var a in new[] { 0f, 2.1f, 4.2f })
            {   // seats round the fire
                var p = campC + new Vector3(Mathf.Cos(a) * 5.5f, 0.35f, Mathf.Sin(a) * 5.5f);
                MeshObject(props, "Wood Log", logMesh, new[] { logMat }, p, Quaternion.Euler(0, -a * Mathf.Rad2Deg + 90f, 0), new Vector3(0.35f, 0.6f, 0.6f), false)
                    .AddComponent<CapsuleCollider>().direction = 0;
            }
            var sp = new List<Transform>();
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI * 2f / 10f;
                var p = new Vector2(ForestCamp.x + Mathf.Cos(a) * 8f, ForestCamp.y + Mathf.Sin(a) * 8f);
                sp.Add(BtmSpawn(root, "Survivor Spawn " + i, G(p.x, p.y) + Vector3.up * 0.8f, campC - G(p.x, p.y)));
            }
            map.survivorSpawns = sp.ToArray();

            // ---- THE DEN: a rock hollow with bones and a red glow, far from the camp
            var denC = G(ForestDen.x, ForestDen.y);
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.PI * 2f / 9f + 0.3f;
                if (i == 4) continue; // the way out, towards the trail
                var p = new Vector2(ForestDen.x + Mathf.Cos(a) * 15f, ForestDen.y + Mathf.Sin(a) * 15f);
                Rock(p, R(5f, 7.5f), 0.3f, rockMat, "Den Rock");
            }
            var bone = BtmMat("Forest_Bone", new Color(0.8f, 0.78f, 0.7f), null, Vector2.one, 0.2f);
            for (int i = 0; i < 14; i++)
                Deco(PrimitiveType.Capsule, props, "Bone", denC + new Vector3(R(-8, 8), 0.15f, R(-8, 8)), new Vector3(0.25f, R(0.4f, 0.9f), 0.25f), bone, Quaternion.Euler(90, R(0, 360), 0));
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                var g = G(ForestDen.x + Mathf.Cos(a) * 10f, ForestDen.y + Mathf.Sin(a) * 10f);
                var t = MeshObject(props, "Dead Tree", dead[i % 2], new[] { deadBark }, g, Quaternion.Euler(0, R(0, 360), 0), Vector3.one * R(0.8f, 1.1f), false);
                var cap = t.AddComponent<CapsuleCollider>(); cap.radius = 0.5f; cap.height = 12f; cap.center = new Vector3(0, 6f, 0);
            }
            BtmLight(lights, "Den Glow", denC + Vector3.up * 3f, new Color(1f, 0.12f, 0.06f), 4f, 26f);
            map.monsterSpawns = new[] { BtmSpawn(root, "Monster Spawn", denC + Vector3.up * 0.8f, campC - denC) };

            // ---- a few landmark lights so the forest isn't pitch black away from the camp
            var lantern = BtmGlow("Forest_Lantern", new Color(1f, 0.8f, 0.4f));
            foreach (var p in new[] { FV(0f, 0f), FV(-40f, 95f), FV(95f, -65f), FV(-95f, 40f) })
            {
                var g = G(p.x, p.y);
                BtmBlock(props, "Wood Post", g + Vector3.up * 1.8f, new Vector3(0.3f, 3.6f, 0.3f), logMat);
                Deco(PrimitiveType.Cube, props, "Lantern", g + new Vector3(0, 3.4f, 0.3f), new Vector3(0.35f, 0.5f, 0.35f), lantern);
                BtmLight(lights, "Lantern Light", g + new Vector3(0, 3.4f, 0.6f), new Color(1f, 0.75f, 0.4f), 3f, 22f);
            }
            BtmSign(props, "Camp Sign", "CAMP", campC + new Vector3(0, 4.5f, 18f), Quaternion.LookRotation(Vector3.forward), 0.8f, new Color(1f, 0.85f, 0.6f));

            var prev = new GameObject("Preview Point").transform;
            prev.SetParent(root, false);
            prev.localPosition = G(-12f, -24f) + Vector3.up * 12f;
            prev.LookAt(root.TransformPoint(G(16f, 22f) + Vector3.up * 5f));
            map.previewPoint = prev;

            // lanterns along the main trail, so you can follow it from the camp to the den
            var trail = ForestTrails[0];
            for (int i = 1; i + 1 < trail.Length; i++)
            {
                var p = Vector2.Lerp(trail[i], trail[i + 1], 0.5f) + new Vector2(3f, 0f);
                var g = G(p.x, p.y);
                BtmBlock(props, "Trail Post", g + Vector3.up * 1.2f, new Vector3(0.22f, 2.4f, 0.22f), logMat);
                Deco(PrimitiveType.Cube, props, "Trail Lantern", g + new Vector3(0, 2.4f, 0), new Vector3(0.28f, 0.38f, 0.28f), lantern);
                BtmLight(lights, "Trail Lantern Light", g + new Vector3(0, 2.6f, 0), new Color(1f, 0.72f, 0.38f), 2f, 14f);
            }

            // moonlight: a cool directional light, only on while the forest is the map (BtmAtmosphere)
            var moon = new GameObject("Moonlight").AddComponent<Light>();
            moon.transform.SetParent(lights, false);
            moon.transform.localRotation = Quaternion.Euler(38f, -35f, 0f);
            moon.type = LightType.Directional;
            moon.color = new Color(0.55f, 0.66f, 0.95f);
            moon.intensity = 0.4f;
            moon.shadows = LightShadows.None;
            moon.enabled = false;
            map.sun = moon;

            map.ambientSky = new Color(0.17f, 0.2f, 0.29f);
            map.ambientLight = new Color(0.12f, 0.14f, 0.18f);
            map.ambientGround = new Color(0.05f, 0.065f, 0.05f);
            map.fog = true; map.fogColor = new Color(0.06f, 0.075f, 0.1f); map.fogDensity = 0.014f;
            map.viewDistance = 130f;
            map.ambienceLoop = "Forest_AmbienceFallback"; map.ambienceVolume = 0.55f;
            map.randomSoundSets = new[] { "Forest_Bird", "Forest_Branch" }; map.randomSoundGap = new Vector2(4f, 11f);
            FinishMap(map, AudioReverbPreset.Forest);
        }
    }
}
