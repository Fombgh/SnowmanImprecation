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
            new() { name = "ENTRY", c = new Vector2(-66.5f, -66.5f), floor = 0, r = 17.6f, tall = 0.8f },
            new() { name = "CRYSTAL HALL", c = new Vector2(0, -49), floor = -2, r = 24, tall = 0.9f },
            new() { name = "CHASM", c = new Vector2(0, 7), floor = 0, r = 30.4f, tall = 0.75f },
            new() { name = "LAKE", c = new Vector2(-56, 29.4f), floor = -6, r = 22.4f, tall = 0.7f },
            new() { name = "FUNGUS", c = new Vector2(52.5f, -35), floor = 8, r = 16, tall = 0.8f },
            new() { name = "GALLERY", c = new Vector2(28, 50.4f), floor = 22, r = 16, tall = 0.7f },
            new() { name = "LAIR", c = new Vector2(66.5f, 66.5f), floor = 0, r = 17.6f, tall = 0.8f },
            new() { name = "SPIRE", c = new Vector2(-21, 70), floor = 6, r = 14.4f, tall = 1.3f },
            new() { name = "DEAD END", c = new Vector2(-8.4f, 46.2f), floor = 4, r = 5.6f, tall = 0.8f },
            new() { name = "DEAD END 2", c = new Vector2(43.4f, -78.4f), floor = 0, r = 5.6f, tall = 0.8f },
        };

        public static readonly Tunnel[] CaveTunnels =
        {
            new() { r = 7, pts = new[] { new Vector3(-66.5f, 4, -66.5f), new Vector3(-35, 4, -57.4f), new Vector3(0, 2, -49) } },           // entry - crystal
            new() { r = 6, pts = new[] { new Vector3(-66.5f, 4, -66.5f), new Vector3(-71.4f, 2, -21), new Vector3(-56, -3, 29.4f) } },       // entry - lake
            new() { r = 3.6f, pts = new[] { new Vector3(-57.4f, 2, -56), new Vector3(-35, 2, -31.5f), new Vector3(-15.4f, 2, -5.6f) } },     // narrow shortcut
            new() { r = 8, pts = new[] { new Vector3(0, 2, -49), new Vector3(0, 4, 7) } },                                       // crystal - chasm
            new() { r = 6, pts = new[] { new Vector3(0, 2, -49), new Vector3(28, 6, -46.2f), new Vector3(52.5f, 11, -35) } },          // crystal - fungus ramp
            new() { r = 6, pts = new[] { new Vector3(52.5f, 11, -35), new Vector3(78.4f, 7, 7), new Vector3(66.5f, 4, 66.5f) } },          // fungus - lair
            new() { r = 7, pts = new[] { new Vector3(0, 4, 7), new Vector3(35, 4, 36.4f), new Vector3(66.5f, 4, 66.5f) } },              // chasm - lair
            new() { r = 6, pts = new[] { new Vector3(0, 4, 7), new Vector3(-28, 1, 18.2f), new Vector3(-56, -3, 29.4f) } },           // chasm - lake (stream)
            new() { r = 5, pts = new[] { new Vector3(-56, -3, 29.4f), new Vector3(-43.4f, 4, 56), new Vector3(-21, 9, 70) } },        // lake - spire
            new() { r = 5, pts = new[] { new Vector3(-21, 9, 70), new Vector3(3.5f, 16, 64.4f), new Vector3(28, 25, 50.4f) } },          // spire - gallery ramp
            new() { r = 5, pts = new[] { new Vector3(28, 25, 50.4f), new Vector3(52.5f, 14, 60.2f), new Vector3(66.5f, 4, 66.5f) } },           // gallery - lair
            new() { r = 6, pts = new[] { new Vector3(19.6f, 4, 35), new Vector3(25.2f, 26, 46.2f) } },                                    // the shaft (climb)
            new() { r = 3.3f, pts = new[] { new Vector3(57.4f, 11, -25.2f), new Vector3(43.4f, 18, 17.5f), new Vector3(32.2f, 24, 42) } },      // hidden crawlway
            new() { r = 4, pts = new[] { new Vector3(-9.8f, 4, 23.8f), new Vector3(-8.4f, 6, 46.2f) } },                                   // dead end
            new() { r = 4, pts = new[] { new Vector3(11.2f, 0, -58.8f), new Vector3(43.4f, 1, -78.4f) } },                                  // dead end 2
            new() { r = 4.5f, pts = new[] { new Vector3(2, -14, 2), new Vector3(21, 2, 26.6f) } },                                // ramp out of the pit
        };

        public static readonly Vector3 CavePit = new Vector3(0, -18, 7);
        public const float CavePitR = 11.5f, CaveWaterY = -13f;
        public static readonly Vector3 CaveLake = new Vector3(-56f, -6f, 31.5f);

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
            var lq = new Vector3((p.x - CaveLake.x) / 15f, (p.y - CaveLake.y) / 6f, (p.z - CaveLake.z) / 15f);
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
