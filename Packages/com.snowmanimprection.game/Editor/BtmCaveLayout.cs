// Snowman Imprection - Be the Monster: the Cave map's shape (used by Build Game Scene)
// Plain C# so it can be checked outside Unity (every chamber reachable, tunnels wide enough).
// Chambers are flattened ellipsoids with flat floors, tunnels capsules with flat floors, joined smoothly;
// negative distance = open air. See SnowmanSceneBuilder.BtmCave.cs for what's in each chamber.

using System;
using UnityEngine;

namespace SnowmanImprection.EditorTools
{
    public static class BtmCaveLayout
    {
        // chamber: centre (x, z), floor height, radius (horizontal), height factor
        public struct Room { public string name; public Vector2 c; public float floor, r, tall; }
        // tunnel: points (centre line at about floor + r*0.55), radius
        public struct Tunnel { public Vector3[] pts; public float r; }

        public static readonly Room[] CaveRooms =
        {
            new() { name = "ENTRY", c = new Vector2(-95, -95), floor = 0, r = 22, tall = 0.8f },
            new() { name = "CRYSTAL HALL", c = new Vector2(0, -70), floor = -2, r = 30, tall = 0.9f },
            new() { name = "CHASM", c = new Vector2(0, 10), floor = 0, r = 38, tall = 0.75f },
            new() { name = "LAKE", c = new Vector2(-80, 42), floor = -6, r = 28, tall = 0.7f },
            new() { name = "FUNGUS", c = new Vector2(75, -50), floor = 8, r = 20, tall = 0.8f },
            new() { name = "GALLERY", c = new Vector2(40, 72), floor = 22, r = 20, tall = 0.7f },
            new() { name = "LAIR", c = new Vector2(95, 95), floor = 0, r = 22, tall = 0.8f },
            new() { name = "SPIRE", c = new Vector2(-30, 100), floor = 6, r = 18, tall = 1.3f },
            new() { name = "DEAD END", c = new Vector2(-12, 66), floor = 4, r = 7, tall = 0.8f },
            new() { name = "DEAD END 2", c = new Vector2(62, -112), floor = 0, r = 7, tall = 0.8f },
        };

        public static readonly Tunnel[] CaveTunnels =
        {
            new() { r = 7, pts = new[] { new Vector3(-95, 4, -95), new Vector3(-50, 4, -82), new Vector3(0, 2, -70) } },           // entry - crystal
            new() { r = 6, pts = new[] { new Vector3(-95, 4, -95), new Vector3(-102, 2, -30), new Vector3(-80, -3, 42) } },       // entry - lake
            new() { r = 3.6f, pts = new[] { new Vector3(-82, 2, -80), new Vector3(-50, 2, -45), new Vector3(-22, 2, -8) } },     // narrow shortcut
            new() { r = 8, pts = new[] { new Vector3(0, 2, -70), new Vector3(0, 4, 10) } },                                       // crystal - chasm
            new() { r = 6, pts = new[] { new Vector3(0, 2, -70), new Vector3(40, 6, -66), new Vector3(75, 11, -50) } },          // crystal - fungus ramp
            new() { r = 6, pts = new[] { new Vector3(75, 11, -50), new Vector3(112, 7, 10), new Vector3(95, 4, 95) } },          // fungus - lair
            new() { r = 7, pts = new[] { new Vector3(0, 4, 10), new Vector3(50, 4, 52), new Vector3(95, 4, 95) } },              // chasm - lair
            new() { r = 6, pts = new[] { new Vector3(0, 4, 10), new Vector3(-40, 1, 26), new Vector3(-80, -3, 42) } },           // chasm - lake (stream)
            new() { r = 5, pts = new[] { new Vector3(-80, -3, 42), new Vector3(-62, 4, 80), new Vector3(-30, 9, 100) } },        // lake - spire
            new() { r = 5, pts = new[] { new Vector3(-30, 9, 100), new Vector3(5, 16, 92), new Vector3(40, 25, 72) } },          // spire - gallery ramp
            new() { r = 5, pts = new[] { new Vector3(40, 25, 72), new Vector3(75, 14, 86), new Vector3(95, 4, 95) } },           // gallery - lair
            new() { r = 6, pts = new[] { new Vector3(28, 4, 50), new Vector3(36, 26, 66) } },                                    // the shaft (climb)
            new() { r = 3.3f, pts = new[] { new Vector3(82, 11, -36), new Vector3(62, 18, 25), new Vector3(46, 24, 60) } },      // hidden crawlway
            new() { r = 4, pts = new[] { new Vector3(-14, 4, 34), new Vector3(-12, 6, 66) } },                                   // dead end
            new() { r = 4, pts = new[] { new Vector3(16, 0, -84), new Vector3(62, 1, -112) } },                                  // dead end 2
            new() { r = 4.5f, pts = new[] { new Vector3(10, -14, 20), new Vector3(30, 2, 38) } },                                // ramp out of the pit
        };

        public static readonly Vector3 CavePit = new Vector3(0, -18, 10);
        public const float CavePitR = 14f, CaveWaterY = -13f;
        public static readonly Vector3 CaveLake = new Vector3(-80, -6, 45);

        public static float CaveSdf(Vector3 p)
        {
            float d = 1000f;
            foreach (var room in CaveRooms)
            {
                var c = new Vector3(room.c.x, room.floor + room.r * 0.25f, room.c.y);
                var q = p - c;
                var rad = new Vector3(room.r, room.r * 0.6f * room.tall, room.r);
                var k = new Vector3(q.x / rad.x, q.y / rad.y, q.z / rad.z);
                float e = (k.magnitude - 1f) * Math.Min(rad.x, rad.y);
                e = Math.Max(e, room.floor - p.y);
                d = BtmMeshGen.SmoothMin(d, e, 4f);
            }
            foreach (var t in CaveTunnels)
                for (int i = 0; i + 1 < t.pts.Length; i++)
                {
                    var a = t.pts[i]; var b = t.pts[i + 1];
                    var ab = b - a;
                    float u = BtmMeshGen.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
                    float c = BtmMeshGen.Capsule(p, a, b, t.r);
                    float floorY = BtmMeshGen.Lerp(a.y, b.y, u) - t.r * 0.55f;
                    if (ab.y * ab.y < 0.6f * ab.sqrMagnitude) c = Math.Max(c, floorY - p.y); // steep shafts keep a round floor
                    d = BtmMeshGen.SmoothMin(d, c, 3f);
                }
            // the pit in the Chasm and the lake basin
            var pq = new Vector3((p.x - CavePit.x) / CavePitR, (p.y - 0f) / 18f, (p.z - CavePit.z) / CavePitR);
            d = BtmMeshGen.SmoothMin(d, (pq.magnitude - 1f) * CavePitR, 3f);
            var lq = new Vector3((p.x - CaveLake.x) / 18f, (p.y - CaveLake.y) / 6f, (p.z - CaveLake.z) / 18f);
            d = BtmMeshGen.SmoothMin(d, (lq.magnitude - 1f) * 6f, 3f);
            // rough rock: big lumps and small bumps (less on floors so they stay walkable)
            float n = BtmMeshGen.Fbm(p.x / 14f, p.y / 9f, p.z / 14f, 3, 77) * 1.5f + BtmMeshGen.Fbm(p.x / 4f, p.y / 4f, p.z / 4f, 2, 78) * 0.4f;
            return d + n;
        }

        /// Walks from p along dir until it hits rock. Returns the point just before the rock.
        public static Vector3 CaveHit(Vector3 p, Vector3 dir, float max = 80f)
        {
            float t = 0f;
            while (t < max)
            {
                float d = CaveSdf(p + dir * t);
                if (d >= 0f) return p + dir * Math.Max(0f, t - 0.3f);
                t += Math.Max(0.4f, -d * 0.5f);
            }
            return p + dir * max;
        }

        public static Vector3 CaveFloor(float x, float z, float fromY) => CaveHit(new Vector3(x, fromY, z), Vector3.down, 60f);
    }
}
