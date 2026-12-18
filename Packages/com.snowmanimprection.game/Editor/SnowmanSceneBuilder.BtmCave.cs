// Snowman Imprection - Build Game Scene: Be the Monster map 3, CAVE
// An underground cave system about 180 x 180 m and 80 m deep, carved from a distance field (chambers are
// flattened ellipsoids, tunnels are capsules with flat floors, joined smoothly) and meshed with surface
// nets, so walls are one continuous climbable rock surface:
//   ENTRY CAVERN (survivors start, lanterns) - south-west
//   CRYSTAL HALL (a giant glowing crystal cluster, ledges up the walls) - south
//   THE CHASM (the biggest chamber: a pit with water at the bottom, two natural rock bridges, a ramp out)
//   LAKE GROTTO (an underground lake) - west          FUNGUS GROTTO (raised, glowing mushrooms) - east
//   SPIRE CHAMBER (a huge stalagmite) - north-west    UPPER GALLERY (high up, reached by a long ramp or
//   a steep shaft out of the Chasm)                    THE LAIR (the monster starts here) - north-east
// Tunnels: wide main routes, a narrow shortcut from the Entry straight to the Chasm, a hidden crawlway
// from the Fungus Grotto to the Upper Gallery, two dead ends. Every chamber can be reached by walking
// (ramps for the joystick monster); climbing just makes some routes shorter.

using System.Collections.Generic;
using SnowmanImprection.BeTheMonster;
using UnityEngine;

namespace SnowmanImprection.EditorTools
{
    public static partial class SnowmanSceneBuilder
    {
        static void BuildCave(Vector3 origin)
        {
            var map = NewMap(2, "CAVE",
                "An enormous cave system. Crystal halls, a chasm with rock bridges, an underground lake, narrow shortcuts and hidden crawlways in the dark.",
                new Color(0.45f, 0.6f, 1f), origin);
            var root = map.transform;
            var walls = new GameObject("Rock").transform; walls.SetParent(root, false);
            var props = new GameObject("Props").transform; props.SetParent(root, false);
            var lights = new GameObject("Lights").transform; lights.SetParent(root, false);
            var rnd = new System.Random(777);
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            BtmCaveLayout.Room Room(string n) { foreach (var r in BtmCaveLayout.CaveRooms) if (r.name == n) return r; return BtmCaveLayout.CaveRooms[0]; }
            Vector3 RoomFloor(BtmCaveLayout.Room r, float dx = 0, float dz = 0) => BtmCaveLayout.CaveFloor(r.c.x + dx, r.c.y + dz, r.floor + r.r * 0.4f);

            // ---- the rock: surface nets over the distance field, in chunks
            var rockMat = BtmMatSample("Cave_Rock", new Color(0.42f, 0.4f, 0.42f), "T_MineRock", Vector2.one);
            const float cell = 2.5f;
            var gridOrigin = new Vector3(-94f, -32f, -94f);
            int nx = 76, ny = 35, nz = 76;
            var parts = BtmMeshGen.SurfaceNets(BtmCaveLayout.CaveSdf, gridOrigin, cell, nx, ny, nz, 24, 7f);
            for (int i = 0; i < parts.Count; i++)
                MeshObject(walls, "Cave Rock Wall " + i, BtmMesh(parts[i], "Cave_Rock_" + i), new[] { rockMat }, Vector3.zero, Quaternion.identity, Vector3.one, true);

            // ---- shared meshes
            var coneData = new MeshData(); BtmMeshGen.Cone(coneData, 0, Vector3.zero, 0f, 1f, 1f, 7, 5, 0f);
            var cone = BtmMesh(coneData, "Cave_Cone");
            var crystalData = new MeshData();
            BtmMeshGen.Tube(crystalData, 0, Vector3.zero, 0f, 0.8f, 0.18f, 0.18f, 6, false, 1f, 0f, 1);
            BtmMeshGen.Cone(crystalData, 0, Vector3.zero, 0.8f, 1f, 0.18f, 6, 2, 0f);
            var crystal = BtmMesh(crystalData, "Cave_Crystal");
            var rocks = new Mesh[4];
            for (int i = 0; i < rocks.Length; i++) rocks[i] = BtmMesh(BtmMeshGen.Rock(1f, new Vector3(1f, R(0.6f, 0.9f), 1f), 500 + i), "Cave_Rock_Boulder" + i);
            var stoneMat = BtmMatSample("Cave_Stalagmite", new Color(0.5f, 0.47f, 0.45f), "T_CliffRock", new Vector2(1, 2));
            var blue = BtmGlow("Cave_CrystalBlue", new Color(0.35f, 0.75f, 1f));
            var purple = BtmGlow("Cave_CrystalPurple", new Color(0.75f, 0.4f, 1f));
            var green = BtmGlow("Cave_Fungus", new Color(0.4f, 1f, 0.55f));
            var stem = BtmMat("Cave_FungusStem", new Color(0.6f, 0.62f, 0.55f), null, Vector2.one, 0.2f);
            var water = BtmGlass("Cave_Water", new Color(0.08f, 0.2f, 0.28f), 0.8f);
            var glowworm = BtmGlow("Cave_Glowworm", new Color(0.5f, 0.9f, 1f));

            void Stalagmite(Vector3 floor, float h, float r)
            {
                var g = MeshObject(props, "Stalagmite Rock", cone, new[] { stoneMat }, floor + Vector3.down * 0.5f, Quaternion.Euler(0, R(0, 360), 0), new Vector3(r, h, r), false);
                var c = g.AddComponent<CapsuleCollider>(); c.radius = 0.55f; c.height = 1f; c.center = new Vector3(0, 0.45f, 0);
            }
            void Stalactite(Vector3 ceil, float h, float r)
            {
                var g = MeshObject(props, "Stalactite Rock", cone, new[] { stoneMat }, ceil + Vector3.up * 0.5f, Quaternion.Euler(180, R(0, 360), 0), new Vector3(r, h, r), false);
                var c = g.AddComponent<CapsuleCollider>(); c.radius = 0.5f; c.height = 1f; c.center = new Vector3(0, 0.5f, 0);
            }
            void Crystal(Vector3 at, float size, Material m, Vector3 up)
            {
                var rot = Quaternion.FromToRotation(Vector3.up, (up + new Vector3(R(-0.4f, 0.4f), 0, R(-0.4f, 0.4f))).normalized) * Quaternion.Euler(0, R(0, 360), 0);
                var g = MeshObject(props, "Crystal Rock", crystal, new[] { m }, at - up * size * 0.1f, rot, new Vector3(size, size, size), false);
                if (size > 2f) { var c = g.AddComponent<CapsuleCollider>(); c.radius = 0.2f; c.height = 0.9f; c.center = new Vector3(0, 0.45f, 0); }
            }

            // ---- stalagmites, stalactites, glowworms in every chamber
            foreach (var room in BtmCaveLayout.CaveRooms)
            {
                int n = Mathf.RoundToInt(room.r * 0.45f);
                for (int i = 0; i < n; i++)
                {
                    float a = R(0, Mathf.PI * 2f), rr = R(0.45f, 0.85f) * room.r;
                    float x = room.c.x + Mathf.Cos(a) * rr, z = room.c.y + Mathf.Sin(a) * rr;
                    if (room.name == "CHASM" && new Vector2(x - BtmCaveLayout.CavePit.x, z - BtmCaveLayout.CavePit.z).magnitude < BtmCaveLayout.CavePitR + 4f) continue;
                    var mid = new Vector3(x, room.floor + 3f, z);
                    if (BtmCaveLayout.CaveSdf(mid) > 0f) continue;
                    var f = BtmCaveLayout.CaveHit(mid, Vector3.down, 20f);
                    var c = BtmCaveLayout.CaveHit(mid, Vector3.up, 40f);
                    if (i % 2 == 0) Stalagmite(f, R(2.5f, 7f), R(0.9f, 2f));
                    if (c.y - f.y > 9f) Stalactite(c, R(2f, Mathf.Min(7f, (c.y - f.y) * 0.35f)), R(0.7f, 1.6f));
                    if (i % 3 == 0) Deco(PrimitiveType.Sphere, props, "Glowworm", c + Vector3.down * 0.2f, Vector3.one * 0.25f, glowworm);
                }
            }
            // glowing crystals along the tunnels: they lead the way
            foreach (var t in BtmCaveLayout.CaveTunnels)
                for (int i = 0; i + 1 < t.pts.Length; i++)
                {
                    float len = (t.pts[i + 1] - t.pts[i]).magnitude;
                    for (float s = 6f; s < len - 4f; s += 18f)
                    {
                        var p = Vector3.Lerp(t.pts[i], t.pts[i + 1], s / len);
                        if (BtmCaveLayout.CaveSdf(p) > 0f) continue;
                        var side = Vector3.Cross(t.pts[i + 1] - t.pts[i], Vector3.up).normalized * (rnd.Next(2) == 0 ? 1f : -1f);
                        var w = BtmCaveLayout.CaveHit(p, (side + Vector3.down * 0.6f).normalized, 20f);
                        Crystal(w, R(0.8f, 1.6f), t.r < 3.5f ? purple : blue, -(side + Vector3.down * 0.6f).normalized);
                    }
                }

            // ---- ENTRY CAVERN (survivors): lanterns, supply crates, a rock pile to climb
            var entry = Room("ENTRY");
            var entryF = RoomFloor(entry);
            var crate = BtmMatSample("Cave_Crate", new Color(0.6f, 0.48f, 0.34f), "T_Wood", Vector2.one);
            var lamp = BtmGlow("Cave_Lantern", new Color(1f, 0.75f, 0.35f));
            for (int i = 0; i < 3; i++)
            {
                float a = i * 2.1f + 0.5f;
                var f = BtmCaveLayout.CaveFloor(entry.c.x + Mathf.Cos(a) * 10f, entry.c.y + Mathf.Sin(a) * 10f, entry.floor + 8f);
                Deco(PrimitiveType.Cube, props, "Lantern", f + Vector3.up * 0.4f, new Vector3(0.4f, 0.6f, 0.4f), lamp);
                BtmLight(lights, "Lantern Light", f + Vector3.up * 1.5f, new Color(1f, 0.65f, 0.3f), 4f, 20f);
            }
            for (int i = 0; i < 6; i++)
            {
                var f = BtmCaveLayout.CaveFloor(entry.c.x + R(-14, -8), entry.c.y + R(6, 14), entry.floor + 8f);
                Solid(PrimitiveType.Cube, props, "Wood Crate", f + Vector3.up * 0.7f + Vector3.up * (i % 2) * 1.4f, Vector3.one * 1.4f, crate, Quaternion.Euler(0, R(0, 90), 0));
            }
            for (int i = 0; i < 5; i++)
            {
                var f = BtmCaveLayout.CaveFloor(entry.c.x + 12f + R(-3, 3), entry.c.y - 8f + R(-3, 3), entry.floor + 8f);
                MeshObject(props, "Boulder Rock", rocks[i % rocks.Length], new[] { stoneMat }, f + Vector3.up * i * 0.8f, Quaternion.Euler(0, R(0, 360), 0), Vector3.one * R(2f, 3.5f), true);
            }
            var sp = new List<Transform>();
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI * 2f / 10f;
                var f = BtmCaveLayout.CaveFloor(entry.c.x + Mathf.Cos(a) * 5f, entry.c.y + Mathf.Sin(a) * 5f, entry.floor + 8f);
                sp.Add(BtmSpawn(root, "Survivor Spawn " + i, f + Vector3.up * 0.8f, new Vector3(1, 0, 1)));
            }
            map.survivorSpawns = sp.ToArray();

            // ---- CRYSTAL HALL: the giant cluster (landmark) and ledges up the walls
            var hall = Room("CRYSTAL HALL");
            var hallF = RoomFloor(hall);
            for (int i = 0; i < 14; i++)
            {
                var off = new Vector3(R(-4, 4), 0, R(-4, 4));
                Crystal(hallF + off, i < 4 ? R(9f, 14f) : R(3f, 8f), blue, (off.normalized + Vector3.up * 2f).normalized);
            }
            BtmLight(lights, "Crystal Light", hallF + Vector3.up * 8f, new Color(0.35f, 0.7f, 1f), 6f, 40f);
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI * 2f / 10f;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var from = hallF + Vector3.up * R(5f, 11f);
                var w = BtmCaveLayout.CaveHit(from, dir, 60f);
                MeshObject(props, "Ledge Rock", rocks[i % rocks.Length], new[] { stoneMat }, w - dir * 0.8f, Quaternion.LookRotation(dir), new Vector3(3.5f, 0.6f, 2.6f), true);
            }

            // ---- THE CHASM: water in the pit, two rock bridges across it
            var chasm = Room("CHASM");
            Deco(PrimitiveType.Cylinder, props, "Pit Water", new Vector3(BtmCaveLayout.CavePit.x, BtmCaveLayout.CaveWaterY, BtmCaveLayout.CavePit.z), new Vector3(BtmCaveLayout.CavePitR * 2.2f, 0.05f, BtmCaveLayout.CavePitR * 2.2f), water);
            BtmLight(lights, "Pit Glow", new Vector3(BtmCaveLayout.CavePit.x, BtmCaveLayout.CaveWaterY + 2f, BtmCaveLayout.CavePit.z), new Color(0.2f, 0.6f, 0.8f), 4f, 30f);
            foreach (var (rotY, off) in new[] { (0f, -4f), (90f, 5f) })
            {
                var rot = Quaternion.Euler(0, rotY, 0);
                var c = new Vector3(BtmCaveLayout.CavePit.x, chasm.floor - 0.8f, BtmCaveLayout.CavePit.z) + rot * new Vector3(0, 0, off);
                MeshObject(props, "Natural Bridge Rock", rocks[1], new[] { stoneMat }, c, rot, new Vector3(BtmCaveLayout.CavePitR + 6f, 1.6f, 3.2f), true);
            }
            BtmLight(lights, "Chasm Light", new Vector3(chasm.c.x + 20f, chasm.floor + 14f, chasm.c.y - 15f), new Color(0.45f, 0.55f, 0.8f), 3f, 40f);
            for (int i = 0; i < 6; i++)
            {
                float a = R(0, Mathf.PI * 2f);
                var f = BtmCaveLayout.CaveFloor(chasm.c.x + Mathf.Cos(a) * 26f, chasm.c.y + Mathf.Sin(a) * 26f, chasm.floor + 10f);
                MeshObject(props, "Boulder Rock", rocks[i % rocks.Length], new[] { stoneMat }, f, Quaternion.Euler(0, R(0, 360), 0), Vector3.one * R(3f, 5f), true);
            }

            // ---- LAKE GROTTO: the lake, a cold light; the stream runs down to it from the Chasm
            Deco(PrimitiveType.Cylinder, props, "Lake Water", new Vector3(BtmCaveLayout.CaveLake.x, BtmCaveLayout.CaveLake.y - 2.5f, BtmCaveLayout.CaveLake.z), new Vector3(33f, 0.05f, 33f), water);
            BtmLight(lights, "Lake Light", new Vector3(BtmCaveLayout.CaveLake.x, BtmCaveLayout.CaveLake.y + 6f, BtmCaveLayout.CaveLake.z), new Color(0.3f, 0.8f, 0.9f), 4f, 36f);
            var stream = BtmCaveLayout.CaveTunnels[7];
            for (int i = 0; i + 1 < stream.pts.Length; i++)
            {
                float len = (stream.pts[i + 1] - stream.pts[i]).magnitude;
                for (float s = 0; s < len; s += 6f)
                {
                    var p = Vector3.Lerp(stream.pts[i], stream.pts[i + 1], s / len);
                    var f = BtmCaveLayout.CaveHit(p, Vector3.down, 15f);
                    var dir = stream.pts[i + 1] - stream.pts[i]; dir.y = 0;
                    Deco(PrimitiveType.Cube, props, "Stream Water", f + Vector3.up * 0.25f, new Vector3(2.2f, 0.04f, 6.5f), water, Quaternion.LookRotation(dir));
                }
            }
            foreach (var (pos, name) in new[] { (new Vector3(BtmCaveLayout.CaveLake.x, BtmCaveLayout.CaveLake.y, BtmCaveLayout.CaveLake.z), "Lake Sound"), (new Vector3(-28, 0, 18), "Stream Sound"), (new Vector3(BtmCaveLayout.CavePit.x, BtmCaveLayout.CaveWaterY, BtmCaveLayout.CavePit.z), "Pit Sound") })
            {
                var go = new GameObject(name);
                go.transform.SetParent(props, false);
                go.transform.localPosition = pos;
                var src = go.AddComponent<AudioSource>();
                src.clip = LoadBtmSound("Cave_Stream");
                src.loop = true; src.playOnAwake = true; src.spatialBlend = 1f; src.volume = 0.5f;
                src.rolloffMode = AudioRolloffMode.Linear; src.minDistance = 4f; src.maxDistance = 45f;
            }

            // ---- FUNGUS GROTTO: giant glowing mushrooms (climbable)
            var fungus = Room("FUNGUS");
            for (int i = 0; i < 12; i++)
            {
                float a = R(0, Mathf.PI * 2f), rr = R(3f, 14f);
                var f = BtmCaveLayout.CaveFloor(fungus.c.x + Mathf.Cos(a) * rr, fungus.c.y + Mathf.Sin(a) * rr, fungus.floor + 8f);
                float h = i < 4 ? R(5f, 8f) : R(1.5f, 3.5f);
                Solid(PrimitiveType.Cylinder, props, "Fungus Stem", f + Vector3.up * h / 2f, new Vector3(h * 0.12f, h / 2f, h * 0.12f), stem);
                Solid(PrimitiveType.Sphere, props, "Fungus Cap", f + Vector3.up * h, new Vector3(h * 0.7f, h * 0.22f, h * 0.7f), green);
            }
            BtmLight(lights, "Fungus Light", RoomFloor(fungus) + Vector3.up * 5f, new Color(0.35f, 1f, 0.5f), 4f, 30f);

            // ---- SPIRE CHAMBER: a huge stalagmite with purple crystals
            var spire = Room("SPIRE");
            var spireF = RoomFloor(spire);
            var sg = MeshObject(props, "Spire Rock", cone, new[] { stoneMat }, spireF + Vector3.down, Quaternion.identity, new Vector3(5.5f, 20f, 5.5f), false);
            var sc = sg.AddComponent<CapsuleCollider>(); sc.radius = 0.55f; sc.height = 1f; sc.center = new Vector3(0, 0.45f, 0);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Crystal(spireF + dir * R(2.5f, 4f) + Vector3.up * R(2f, 10f), R(1.5f, 3f), purple, (dir + Vector3.up * 0.4f).normalized);
            }
            BtmLight(lights, "Spire Light", spireF + Vector3.up * 10f + Vector3.right * 6f, new Color(0.7f, 0.4f, 1f), 4f, 30f);

            // ---- UPPER GALLERY: a high balcony over everything
            var gallery = Room("GALLERY");
            BtmLight(lights, "Gallery Light", RoomFloor(gallery) + Vector3.up * 6f, new Color(0.6f, 0.7f, 1f), 3f, 28f);

            // ---- THE LAIR (the monster starts here)
            var lair = Room("LAIR");
            var lairF = RoomFloor(lair);
            var bone = BtmMat("Cave_Bone", new Color(0.8f, 0.78f, 0.7f), null, Vector2.one, 0.2f);
            for (int i = 0; i < 18; i++)
            {
                var f = BtmCaveLayout.CaveFloor(lair.c.x + R(-12, 12), lair.c.y + R(-12, 12), lair.floor + 8f);
                Deco(PrimitiveType.Capsule, props, "Bone", f + Vector3.up * 0.15f, new Vector3(0.25f, R(0.4f, 1f), 0.25f), bone, Quaternion.Euler(90, R(0, 360), 0));
            }
            BtmLight(lights, "Lair Glow", lairF + Vector3.up * 4f, new Color(1f, 0.12f, 0.06f), 5f, 28f);
            var entryC = new Vector3(entry.c.x, 0, entry.c.y);
            map.monsterSpawns = new[] { BtmSpawn(root, "Monster Spawn", lairF + Vector3.up * 0.8f, entryC - lairF) };

            var prev = new GameObject("Preview Point").transform;
            prev.SetParent(root, false);
            prev.localPosition = new Vector3(chasm.c.x - 22f, chasm.floor + 12f, chasm.c.y - 22f);
            prev.LookAt(root.TransformPoint(new Vector3(BtmCaveLayout.CavePit.x, chasm.floor - 2f, BtmCaveLayout.CavePit.z)));
            map.previewPoint = prev;

            // ---- glowing crystal clusters halfway along every tunnel: light to move by, and landmarks
            int tunnelNo = 0;
            foreach (var t in BtmCaveLayout.CaveTunnels)
            {
                var mid = t.pts.Length > 2 ? t.pts[1] : (t.pts[0] + t.pts[1]) * 0.5f;
                if (BtmCaveLayout.CaveSdf(mid) > -1f) continue;
                var f = BtmCaveLayout.CaveHit(mid, Vector3.down, 30f);
                var side = Vector3.Cross((t.pts[t.pts.Length - 1] - t.pts[0]).normalized, Vector3.up).normalized;
                var wallAt = BtmCaveLayout.CaveHit(f + Vector3.up * 0.8f, (tunnelNo % 2 == 0 ? side : -side), 20f);
                var m = tunnelNo % 3 == 0 ? purple : blue;
                for (int k = 0; k < 4; k++) Crystal(wallAt + new Vector3(R(-0.8f, 0.8f), R(-0.6f, 0.2f), R(-0.8f, 0.8f)), R(0.6f, 1.4f), m, Vector3.up);
                BtmLight(lights, "Tunnel Crystal Light " + tunnelNo, wallAt + Vector3.up * 1.6f, tunnelNo % 3 == 0 ? new Color(0.7f, 0.45f, 1f) : new Color(0.4f, 0.75f, 1f), 2.2f, 14f);
                tunnelNo++;
            }

            map.ambientSky = new Color(0.07f, 0.075f, 0.1f);
            map.ambientLight = new Color(0.065f, 0.07f, 0.09f);
            map.ambientGround = new Color(0.04f, 0.04f, 0.05f);
            map.fog = true; map.fogColor = new Color(0.02f, 0.025f, 0.035f); map.fogDensity = 0.016f;
            map.viewDistance = 110f;
            map.ambienceLoop = "Cave_Ambience"; map.ambienceVolume = 0.5f;
            map.randomSoundSets = new[] { "Cave_Drip", "Cave_Rock" }; map.randomSoundGap = new Vector2(3f, 9f);
            FinishMap(map, AudioReverbPreset.Cave);
        }

        static AudioClip LoadBtmSound(string name)
            => UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Packages/com.snowmanimprection.game/Runtime/Resources/SnowmanImprection/Sounds/" + name + ".wav");
    }
}
