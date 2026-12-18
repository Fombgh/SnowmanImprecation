// Snowman Imprection - Be the Monster: mesh making for Build Game Scene
// Plain C# (no Unity objects), so it can be tested outside Unity: terrain from a height function, lumpy
// rocks, low-poly trees, cylinders and cones, and cave walls from a distance function (surface nets).
// SnowmanSceneBuilder.Btm turns the results into Mesh assets.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace SnowmanImprection.EditorTools
{
    /// Vertices, normals, uvs and one triangle list per material.
    public class MeshData
    {
        public readonly List<Vector3> v = new();
        public readonly List<Vector3> n = new();
        public readonly List<Vector2> uv = new();
        public readonly List<List<int>> sub = new() { new List<int>() };

        public List<int> Sub(int i) { while (sub.Count <= i) sub.Add(new List<int>()); return sub[i]; }
        public int Count => v.Count;
        public int Triangles { get { int t = 0; foreach (var s in sub) t += s.Count / 3; return t; } }

        public int Add(Vector3 p, Vector3 normal, Vector2 uv0) { v.Add(p); n.Add(normal); uv.Add(uv0); return v.Count - 1; }
        public void Tri(int s, int a, int b, int c) { var l = Sub(s); l.Add(a); l.Add(b); l.Add(c); }

        /// Smooth normals from the triangles (area weighted).
        public void RecalcNormals()
        {
            for (int i = 0; i < n.Count; i++) n[i] = Vector3.zero;
            foreach (var s in sub)
                for (int i = 0; i + 2 < s.Count; i += 3)
                {
                    var f = Vector3.Cross(v[s[i + 1]] - v[s[i]], v[s[i + 2]] - v[s[i]]);
                    n[s[i]] += f; n[s[i + 1]] += f; n[s[i + 2]] += f;
                }
            for (int i = 0; i < n.Count; i++) n[i] = n[i].sqrMagnitude > 1e-12f ? n[i].normalized : Vector3.up;
        }

        /// Adds another mesh into this one, moved by `offset`, into submesh `s`.
        public void Append(MeshData o, Vector3 offset, int s)
        {
            int b = v.Count;
            for (int i = 0; i < o.v.Count; i++) { v.Add(o.v[i] + offset); n.Add(o.n[i]); uv.Add(o.uv[i]); }
            foreach (var l in o.sub) foreach (var i in l) Sub(s).Add(b + i);
        }

        public Bounds Bounds()
        {
            if (v.Count == 0) return new Bounds();
            var b = new Bounds(v[0], Vector3.zero);
            foreach (var p in v) b.Encapsulate(p);
            return b;
        }
    }

    public static class BtmMeshGen
    {
        // ------------------------------------------------------------------ noise (own hash: same everywhere)
        static float Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647 + seed * 144665);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }

        static float Smooth(float t) => t * t * (3f - 2f * t);

        /// Value noise in 0..1.
        public static float Noise(float x, float y, float z, int seed = 0)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y), zi = (int)Math.Floor(z);
            float tx = Smooth(x - xi), ty = Smooth(y - yi), tz = Smooth(z - zi);
            float c000 = Hash(xi, yi, zi, seed), c100 = Hash(xi + 1, yi, zi, seed);
            float c010 = Hash(xi, yi + 1, zi, seed), c110 = Hash(xi + 1, yi + 1, zi, seed);
            float c001 = Hash(xi, yi, zi + 1, seed), c101 = Hash(xi + 1, yi, zi + 1, seed);
            float c011 = Hash(xi, yi + 1, zi + 1, seed), c111 = Hash(xi + 1, yi + 1, zi + 1, seed);
            float a = Lerp(Lerp(c000, c100, tx), Lerp(c010, c110, tx), ty);
            float b = Lerp(Lerp(c001, c101, tx), Lerp(c011, c111, tx), ty);
            return Lerp(a, b, tz);
        }

        /// Fractal noise in roughly -1..1.
        public static float Fbm(float x, float y, float z, int octaves, int seed = 0)
        {
            float sum = 0, amp = 1, norm = 0;
            for (int i = 0; i < octaves; i++)
            {
                sum += (Noise(x, y, z, seed + i * 31) * 2f - 1f) * amp;
                norm += amp; amp *= 0.5f; x *= 2.03f; y *= 2.03f; z *= 2.03f;
            }
            return sum / norm;
        }

        // own helpers (no UnityEngine.Mathf) so this file also runs outside Unity
        const float PI = (float)Math.PI;
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;
        public static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        // ------------------------------------------------------------------ terrain
        /// A grid from (x0,z0) to (x0+w, z0+d) with `cells` squares each way, heights from h(x,z).
        /// UVs in metres / uvScale. Facing up.
        public static MeshData Terrain(float x0, float z0, float w, float d, int cellsX, int cellsZ, Func<float, float, float> h, float uvScale)
        {
            var m = new MeshData();
            for (int j = 0; j <= cellsZ; j++)
                for (int i = 0; i <= cellsX; i++)
                {
                    float x = x0 + w * i / cellsX, z = z0 + d * j / cellsZ;
                    m.Add(new Vector3(x, h(x, z), z), Vector3.up, new Vector2(x / uvScale, z / uvScale));
                }
            int row = cellsX + 1;
            for (int j = 0; j < cellsZ; j++)
                for (int i = 0; i < cellsX; i++)
                {
                    int a = j * row + i, b = a + 1, c = a + row, e = c + 1;
                    m.Tri(0, a, c, b); m.Tri(0, b, c, e);
                }
            m.RecalcNormals();
            return m;
        }

        // ------------------------------------------------------------------ boxes
        /// A box centred on the origin with UVs in metres / uvScale, so textures keep their size on long walls.
        public static MeshData Box(Vector3 size, float uvScale)
        {
            var m = new MeshData();
            var h = size * 0.5f;
            // each face: normal, and two axes (u, v) along it
            var faces = new[]
            {
                (Vector3.right, Vector3.back, Vector3.up), (Vector3.left, Vector3.forward, Vector3.up),
                (Vector3.up, Vector3.right, Vector3.back), (Vector3.down, Vector3.right, Vector3.forward),
                (Vector3.forward, Vector3.right, Vector3.up), (Vector3.back, Vector3.left, Vector3.up),
            };
            foreach (var (nrm, u, v) in faces)
            {
                var c = Vector3.Scale(nrm, h);
                var hu = Vector3.Scale(u, h); var hv = Vector3.Scale(v, h);
                float lu = hu.magnitude * 2f, lv = hv.magnitude * 2f;
                // world-ish offsets so neighbouring boxes don't all start their texture in the same place
                int b = m.Count;
                m.Add(c - hu - hv, nrm, new Vector2(0, 0) / uvScale);
                m.Add(c + hu - hv, nrm, new Vector2(lu, 0) / uvScale);
                m.Add(c + hu + hv, nrm, new Vector2(lu, lv) / uvScale);
                m.Add(c - hu + hv, nrm, new Vector2(0, lv) / uvScale);
                // u x v = normal, so (b, b+1, b+2) is clockwise seen from outside (Unity's front face)
                m.Tri(0, b, b + 1, b + 2); m.Tri(0, b, b + 2, b + 3);
            }
            return m;
        }

        // ------------------------------------------------------------------ rocks
        /// A lumpy rock around the origin, about `radius` big, squashed by `scale`. Flat-ish shading.
        public static MeshData Rock(float radius, Vector3 scale, int seed, int subdivisions = 2, float lumpiness = 0.28f)
        {
            var (verts, tris) = Icosphere(subdivisions);
            var m = new MeshData();
            var moved = new Vector3[verts.Count];
            for (int i = 0; i < verts.Count; i++)
            {
                var p = verts[i];
                float k = 1f + lumpiness * Fbm(p.x * 1.6f + seed, p.y * 1.6f, p.z * 1.6f, 3, seed);
                // a few flat facets, like broken stone
                float facet = Noise(p.x * 3f, p.y * 3f + seed, p.z * 3f, seed + 7);
                if (facet > 0.72f) k *= 0.93f;
                moved[i] = Vector3.Scale(p * radius * k, scale);
            }
            // un-shared vertices per triangle: sharp edges read as stone at low poly counts
            for (int i = 0; i < tris.Count; i += 3)
            {
                var a = moved[tris[i]]; var b = moved[tris[i + 1]]; var c = moved[tris[i + 2]];
                var nrm = Vector3.Cross(b - a, c - a).normalized;
                int ia = m.Add(a, nrm, new Vector2(a.x + a.z, a.y) * 0.25f);
                int ib = m.Add(b, nrm, new Vector2(b.x + b.z, b.y) * 0.25f);
                int ic = m.Add(c, nrm, new Vector2(c.x + c.z, c.y) * 0.25f);
                m.Tri(0, ia, ib, ic);
            }
            return m;
        }

        /// Unit icosphere; Cross(b - a, c - a) points outwards (Unity's front face).
        public static (List<Vector3> verts, List<int> tris) Icosphere(int subdivisions)
        {
            float t = (1f + (float)Math.Sqrt(5)) / 2f;
            var verts = new List<Vector3>
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
                new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
                new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
            };
            for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;
            var tris = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            };
            for (int s = 0; s < subdivisions; s++)
            {
                var cache = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (cache.TryGetValue(key, out int idx)) return idx;
                    verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
                    cache[key] = verts.Count - 1;
                    return verts.Count - 1;
                }
                var nt = new List<int>(tris.Count * 4);
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tris = nt;
            }
            return (verts, tris);
        }

        // ------------------------------------------------------------------ cylinders, cones, trees
        /// Open-ended tube from y0 to y1 (radius r0 at the bottom, r1 at the top), with caps when asked.
        public static void Tube(MeshData m, int s, Vector3 basePos, float y0, float y1, float r0, float r1, int sides, bool capTop, float uvRepeat = 1f, float lean = 0f, int seed = 0)
        {
            int b = m.Count;
            for (int i = 0; i <= sides; i++)
            {
                float a = i * PI * 2f / sides;
                float cs = (float)Math.Cos(a), sn = (float)Math.Sin(a);
                float wob0 = 1f + 0.12f * (Hash(i % sides, 0, seed, 3) - 0.5f);
                float wob1 = 1f + 0.12f * (Hash(i % sides, 1, seed, 3) - 0.5f);
                var nrm = new Vector3(cs, (r0 - r1) / Math.Max(0.01f, y1 - y0), sn).normalized;
                m.Add(basePos + new Vector3(cs * r0 * wob0, y0, sn * r0 * wob0), nrm, new Vector2((float)i / sides * uvRepeat, 0));
                m.Add(basePos + new Vector3(cs * r1 * wob1 + lean, y1, sn * r1 * wob1), nrm, new Vector2((float)i / sides * uvRepeat, (y1 - y0) / 2f));
            }
            for (int i = 0; i < sides; i++)
            {
                int a0 = b + i * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                m.Tri(s, a0, a1, b0); m.Tri(s, b0, a1, b1);
            }
            if (capTop && r1 > 0.001f)
            {
                int c = m.Add(basePos + new Vector3(lean, y1, 0), Vector3.up, new Vector2(0.5f, 0.5f));
                int rb = m.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * PI * 2f / sides;
                    m.Add(basePos + new Vector3((float)Math.Cos(a) * r1 + lean, y1, (float)Math.Sin(a) * r1), Vector3.up, new Vector2(0.5f + (float)Math.Cos(a) * 0.5f, 0.5f + (float)Math.Sin(a) * 0.5f));
                }
                for (int i = 0; i < sides; i++) m.Tri(s, c, rb + (i + 1) % sides, rb + i);
            }
        }

        /// A cone (radius r at y0, point at y1), with a bottom so it reads from below too.
        public static void Cone(MeshData m, int s, Vector3 basePos, float y0, float y1, float r, int sides, int seed, float droop = 0.25f)
        {
            int tip = m.Add(basePos + new Vector3(0, y1, 0), Vector3.up, new Vector2(0.5f, 1f));
            int rim = m.Count;
            for (int i = 0; i < sides; i++)
            {
                float a = (i + Hash(i, seed, 2, 9) * 0.3f) * PI * 2f / sides;
                float rr = r * (0.85f + 0.3f * Hash(i, seed, 5, 1));
                var p = new Vector3((float)Math.Cos(a) * rr, y0 - droop * rr * Hash(i, seed, 6, 2), (float)Math.Sin(a) * rr);
                var nrm = new Vector3(p.x, rr / Math.Max(0.1f, y1 - y0) * rr, p.z).normalized;
                m.Add(basePos + p, nrm, new Vector2((float)i / sides, 0));
            }
            for (int i = 0; i < sides; i++) m.Tri(s, tip, rim + (i + 1) % sides, rim + i);
            int bottom = m.Add(basePos + new Vector3(0, y0 + 0.2f * r, 0), Vector3.down, new Vector2(0.5f, 0.5f));
            for (int i = 0; i < sides; i++) m.Tri(s, bottom, rim + i, rim + (i + 1) % sides);
        }

        /// A pine: trunk in submesh 0 (bark), needle layers in submesh 1. Height in metres.
        public static MeshData Pine(float height, int seed, bool lowDetail)
        {
            var m = new MeshData();
            float trunkR = height * 0.028f;
            Tube(m, 0, Vector3.zero, -0.6f, height * 0.75f, trunkR, trunkR * 0.45f, lowDetail ? 4 : 6, false, 1f, 0f, seed);
            int layers = lowDetail ? 2 : 4;
            for (int i = 0; i < layers; i++)
            {
                float f = (float)i / layers;
                float y0 = height * (0.22f + 0.62f * f);
                float y1 = y0 + height * (lowDetail ? 0.48f : 0.32f);
                float r = height * (0.24f - 0.15f * f) * (lowDetail ? 1.1f : 1f);
                Cone(m, 1, Vector3.zero, y0, Math.Min(y1, height), r, lowDetail ? 5 : 8, seed * 13 + i);
            }
            return m;
        }

        /// A dead, bare tree: trunk and a few crooked branches (submesh 0).
        public static MeshData DeadTree(float height, int seed)
        {
            var m = new MeshData();
            float r = height * 0.035f;
            Tube(m, 0, Vector3.zero, -0.6f, height, r, r * 0.25f, 6, false, 1f, (Hash(seed, 1, 1, 1) - 0.5f) * height * 0.08f, seed);
            for (int i = 0; i < 4; i++)
            {
                float y = height * (0.4f + 0.13f * i);
                float a = Hash(seed, i, 2, 4) * PI * 2f;
                var dir = new Vector3((float)Math.Cos(a), 0.6f, (float)Math.Sin(a)).normalized;
                AddBranch(m, 0, new Vector3(0, y, 0), dir, height * 0.22f, r * 0.45f);
            }
            return m;
        }

        static void AddBranch(MeshData m, int s, Vector3 from, Vector3 dir, float length, float radius)
        {
            var to = from + dir * length;
            var side = Vector3.Cross(dir, Vector3.up).normalized;
            if (side.sqrMagnitude < 0.01f) side = Vector3.right;
            var up = Vector3.Cross(side, dir).normalized;
            int b = m.Count;
            for (int i = 0; i <= 4; i++)
            {
                float a = i * PI * 0.5f;
                var o = side * (float)Math.Cos(a) + up * (float)Math.Sin(a);
                m.Add(from + o * radius, o, new Vector2(i / 4f, 0));
                m.Add(to + o * radius * 0.3f, o, new Vector2(i / 4f, 1));
            }
            for (int i = 0; i < 4; i++)
            {
                int a0 = b + i * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                m.Tri(s, a0, a1, b0); m.Tri(s, b0, a1, b1);
            }
        }

        /// A log lying along +X, length l, radius r (closed ends).
        public static MeshData Log(float l, float r, int seed)
        {
            var m = new MeshData();
            const int sides = 8;
            int b = m.Count;
            for (int i = 0; i <= sides; i++)
            {
                float a = i * PI * 2f / sides;
                float wob = 1f + 0.1f * (Hash(i % sides, seed, 0, 5) - 0.5f);
                var o = new Vector3(0, (float)Math.Sin(a), (float)Math.Cos(a));
                m.Add(new Vector3(-l / 2, 0, 0) + o * r * wob, o, new Vector2((float)i / sides, 0));
                m.Add(new Vector3(l / 2, 0, 0) + o * r * wob * 0.85f, o, new Vector2((float)i / sides, l / 2f));
            }
            for (int i = 0; i < sides; i++)
            {
                int a0 = b + i * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                m.Tri(0, a0, a1, b0); m.Tri(0, b0, a1, b1);
            }
            foreach (var end in new[] { -1, 1 })
            {
                var nrm = new Vector3(end, 0, 0);
                int c = m.Add(new Vector3(end * l / 2, 0, 0), nrm, new Vector2(0.5f, 0.5f));
                int rb = m.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * PI * 2f / sides;
                    float rr = r * (end > 0 ? 0.85f : 1f);
                    m.Add(new Vector3(end * l / 2, (float)Math.Sin(a) * rr, (float)Math.Cos(a) * rr), nrm, new Vector2(0.5f + (float)Math.Sin(a) * 0.5f, 0.5f + (float)Math.Cos(a) * 0.5f));
                }
                for (int i = 0; i < sides; i++)
                    if (end > 0) m.Tri(0, c, rb + (i + 1) % sides, rb + i);
                    else m.Tri(0, c, rb + i, rb + (i + 1) % sides);
            }
            return m;
        }

        // ------------------------------------------------------------------ caves: surface nets
        /// Samples sdf on a grid (origin + i*cell) of nx*ny*nz points; negative = open air (inside the cave),
        /// positive = rock. Returns one MeshData per chunk (chunk = cells per side), whose triangles face the
        /// open air (you see them from inside the cave).
        public static List<MeshData> SurfaceNets(Func<Vector3, float> sdf, Vector3 origin, float cell, int nx, int ny, int nz, int chunk, float uvScale)
        {
            var field = new float[nx * ny * nz];
            int Idx(int x, int y, int z) => (z * ny + y) * nx + x;
            for (int z = 0; z < nz; z++)
                for (int y = 0; y < ny; y++)
                    for (int x = 0; x < nx; x++)
                    {
                        float d = sdf(origin + new Vector3(x, y, z) * cell);
                        // the outer shell is always rock so the cave is closed
                        if (x == 0 || y == 0 || z == 0 || x == nx - 1 || y == ny - 1 || z == nz - 1) d = Math.Max(d, cell);
                        field[Idx(x, y, z)] = d;
                    }

            // one vertex per cell (cube of 8 samples) that the surface crosses: the average of the edge crossings
            int cx = nx - 1, cy = ny - 1, cz = nz - 1;
            var cellVert = new Vector3[cx * cy * cz];
            var hasVert = new bool[cx * cy * cz];
            int CIdx(int x, int y, int z) => (z * cy + y) * cx + x;
            int[,] edges = { { 0, 1 }, { 2, 3 }, { 4, 5 }, { 6, 7 }, { 0, 2 }, { 1, 3 }, { 4, 6 }, { 5, 7 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } };
            var corner = new float[8];
            var cpos = new Vector3[8];
            for (int z = 0; z < cz; z++)
                for (int y = 0; y < cy; y++)
                    for (int x = 0; x < cx; x++)
                    {
                        int neg = 0;
                        for (int c = 0; c < 8; c++)
                        {
                            int ox = c & 1, oy = (c >> 1) & 1, oz = (c >> 2) & 1;
                            corner[c] = field[Idx(x + ox, y + oy, z + oz)];
                            cpos[c] = new Vector3(ox, oy, oz);
                            if (corner[c] < 0) neg++;
                        }
                        if (neg == 0 || neg == 8) continue;
                        var sum = Vector3.zero; int cnt = 0;
                        for (int e = 0; e < 12; e++)
                        {
                            float a = corner[edges[e, 0]], b = corner[edges[e, 1]];
                            if ((a < 0) == (b < 0)) continue;
                            float t = a / (a - b);
                            sum += cpos[edges[e, 0]] + (cpos[edges[e, 1]] - cpos[edges[e, 0]]) * t; cnt++;
                        }
                        cellVert[CIdx(x, y, z)] = origin + (new Vector3(x, y, z) + sum / cnt) * cell;
                        hasVert[CIdx(x, y, z)] = true;
                    }

            int chunksX = (cx + chunk - 1) / chunk, chunksY = (cy + chunk - 1) / chunk, chunksZ = (cz + chunk - 1) / chunk;
            var chunks = new MeshData[chunksX * chunksY * chunksZ];
            var maps = new Dictionary<int, int>[chunks.Length];
            int V(int ch, int ci)
            {
                chunks[ch] ??= new MeshData();
                maps[ch] ??= new Dictionary<int, int>();
                if (maps[ch].TryGetValue(ci, out int vi)) return vi;
                var p = cellVert[ci];
                vi = chunks[ch].Add(p, Vector3.up, Vector2.zero);
                maps[ch][ci] = vi;
                return vi;
            }
            void Quad(int ch, int a, int b, int c, int d, bool flip)
            {
                int ia = V(ch, a), ib = V(ch, b), ic = V(ch, c), id = V(ch, d);
                if (flip) { chunks[ch].Tri(0, ia, ic, ib); chunks[ch].Tri(0, ia, id, ic); }
                else { chunks[ch].Tri(0, ia, ib, ic); chunks[ch].Tri(0, ia, ic, id); }
            }
            // a quad for each grid edge the surface crosses, joining the 4 cells around it
            for (int z = 1; z < nz - 1; z++)
                for (int y = 1; y < ny - 1; y++)
                    for (int x = 1; x < nx - 1; x++)
                    {
                        float d0 = field[Idx(x, y, z)];
                        int ch = ((Math.Min(z, cz - 1) / chunk) * chunksY + Math.Min(y, cy - 1) / chunk) * chunksX + Math.Min(x, cx - 1) / chunk;
                        if (x < nx - 1)
                        {   // edge along +x: cells around it in y,z
                            float d1 = field[Idx(x + 1, y, z)];
                            if ((d0 < 0) != (d1 < 0))
                            {
                                int a = CIdx(x, y - 1, z - 1), b = CIdx(x, y, z - 1), c = CIdx(x, y, z), d = CIdx(x, y - 1, z);
                                if (hasVert[a] && hasVert[b] && hasVert[c] && hasVert[d]) Quad(ch, a, b, c, d, d0 < 0);
                            }
                        }
                        if (y < ny - 1)
                        {
                            float d1 = field[Idx(x, y + 1, z)];
                            if ((d0 < 0) != (d1 < 0))
                            {
                                int a = CIdx(x - 1, y, z - 1), b = CIdx(x - 1, y, z), c = CIdx(x, y, z), d = CIdx(x, y, z - 1);
                                if (hasVert[a] && hasVert[b] && hasVert[c] && hasVert[d]) Quad(ch, a, b, c, d, d0 < 0);
                            }
                        }
                        if (z < nz - 1)
                        {
                            float d1 = field[Idx(x, y, z + 1)];
                            if ((d0 < 0) != (d1 < 0))
                            {
                                int a = CIdx(x - 1, y - 1, z), b = CIdx(x, y - 1, z), c = CIdx(x, y, z), d = CIdx(x - 1, y, z);
                                if (hasVert[a] && hasVert[b] && hasVert[c] && hasVert[d]) Quad(ch, a, b, c, d, d0 < 0);
                            }
                        }
                    }

            var result = new List<MeshData>();
            foreach (var m in chunks)
            {
                if (m == null || m.Triangles == 0) continue;
                m.RecalcNormals();
                // triplanar-ish uvs: project on the plane the normal faces most
                for (int i = 0; i < m.v.Count; i++)
                {
                    var p = m.v[i]; var nn = m.n[i];
                    float ax = Math.Abs(nn.x), ay = Math.Abs(nn.y), az = Math.Abs(nn.z);
                    m.uv[i] = (ay >= ax && ay >= az ? new Vector2(p.x, p.z) : ax >= az ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y)) / uvScale;
                }
                result.Add(m);
            }
            return result;
        }

        /// Distance to a capsule (segment a-b, radius r). Negative inside.
        public static float Capsule(Vector3 p, Vector3 a, Vector3 b, float r)
        {
            var ab = b - a;
            float t = Clamp01(Vector3.Dot(p - a, ab) / Math.Max(1e-6f, ab.sqrMagnitude));
            return (p - (a + ab * t)).magnitude - r;
        }

        /// Smooth union of two distances (k = blend size in metres).
        public static float SmoothMin(float a, float b, float k)
        {
            float h = Clamp01(0.5f + 0.5f * (b - a) / k);
            return Lerp(b, a, h) - k * h * (1f - h);
        }
    }
}
