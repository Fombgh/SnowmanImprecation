// Snowman Imprection - Be the Monster: Broodpincer's web rope (hold A)
// The rope from the pincer to where it stuck, as everyone sees it:
//   * three silk strands twisted round each other (a real tube mesh, rebuilt each frame, no allocations), with
//     loose fibres sticking out along it, thicker at the ends where it's glued
//   * it shoots out from the hand to the wall in a fraction of a second, with a ripple running down it
//   * the end that stuck leaves a small web (spokes and rings) on the wall that fades after a while
// One rope per monster (For(id)); the local player and BtmRemotePlayer call Show each frame while roping.

using System.Collections.Generic;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public class BtmWebRope : MonoBehaviour
    {
        const int Strands = 3, Sides = 5, Segs = 28, Fibres = 10;
        static readonly Dictionary<uint, BtmWebRope> ropes = new();
        static Material silk;
        static Transform root;

        Mesh mesh;
        MeshRenderer rend;
        Vector3[] verts; Vector3[] norms; Vector2[] uvs; int[] tris;
        float shownAt = -1f;
        Vector3 lastAnchor;
        bool visible;

        static Transform Root()
        {
            if (!root) root = new GameObject("Be the Monster Web Ropes").transform;
            return root;
        }

        static Material Silk()
        {
            if (!silk) silk = BtmGore.Lit(new Color(0.9f, 0.9f, 0.94f), 0.8f);
            return silk;
        }

        /// The rope of monster `id` (made the first time).
        public static BtmWebRope For(uint id)
        {
            if (ropes.TryGetValue(id, out var r) && r) return r;
            var go = new GameObject("Web Rope " + id);
            go.layer = 2;
            go.transform.SetParent(Root(), false);
            r = go.AddComponent<BtmWebRope>();
            r.Build();
            ropes[id] = r;
            return r;
        }

        void Build()
        {
            mesh = new Mesh { name = "Web Rope" };
            mesh.MarkDynamic();
            int ringVerts = Sides + 1;
            int strandVerts = (Segs + 1) * ringVerts;
            int fibreVerts = Fibres * 4;
            verts = new Vector3[Strands * strandVerts + fibreVerts];
            norms = new Vector3[verts.Length];
            uvs = new Vector2[verts.Length];
            var t = new List<int>();
            for (int s = 0; s < Strands; s++)
            {
                int b = s * strandVerts;
                for (int i = 0; i < Segs; i++)
                    for (int j = 0; j < Sides; j++)
                    {
                        int a0 = b + i * ringVerts + j, a1 = a0 + 1, c0 = a0 + ringVerts, c1 = c0 + 1;
                        t.Add(a0); t.Add(c0); t.Add(a1);
                        t.Add(a1); t.Add(c0); t.Add(c1);
                    }
            }
            int fb = Strands * strandVerts;
            for (int f = 0; f < Fibres; f++)
            {   // a fibre = a thin double-sided quad
                int b = fb + f * 4;
                t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b + 2); t.Add(b + 1); t.Add(b + 3);
                t.Add(b); t.Add(b + 2); t.Add(b + 1); t.Add(b + 2); t.Add(b + 3); t.Add(b + 1);
            }
            tris = t.ToArray();
            mesh.vertices = verts; mesh.normals = norms; mesh.uv = uvs; mesh.triangles = tris;
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            rend = gameObject.AddComponent<MeshRenderer>();
            rend.sharedMaterial = Silk();
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.enabled = false;
        }

        /// Draws the rope from `from` (the pincer) to `anchor` this frame.
        public void Show(Vector3 from, Vector3 anchor, float size)
        {
            if (!visible || (anchor - lastAnchor).sqrMagnitude > 0.01f) { shownAt = Time.time; lastAnchor = anchor; }
            visible = true;
            rend.enabled = true;
            float shoot = Mathf.Clamp01((Time.time - shownAt) / 0.12f); // flies out to the wall
            Vector3 to = Vector3.Lerp(from, anchor, shoot);
            Fill(from, to, size, Time.time - shownAt);
        }

        public void Hide()
        {
            visible = false;
            if (rend) rend.enabled = false;
        }

        void Fill(Vector3 a, Vector3 b, float size, float age)
        {
            Vector3 axis = b - a;
            float len = axis.magnitude;
            if (len < 1e-4f) { rend.enabled = false; return; }
            Vector3 dir = axis / len;
            Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
            Vector3 up = Vector3.Cross(side, dir);
            float twistTurns = len / (0.35f * size);            // the strands wind round each other
            float bundle = 0.012f * size;                         // how far each strand sits from the middle
            float thick = 0.007f * size;
            float ripple = Mathf.Exp(-age * 5f) * 0.06f * size;   // the twang when it sticks
            int ringVerts = Sides + 1;
            int idx = 0;
            for (int s = 0; s < Strands; s++)
            {
                float phase = s * Mathf.PI * 2f / Strands;
                for (int i = 0; i <= Segs; i++)
                {
                    float u = i / (float)Segs;
                    float ang = phase + u * twistTurns * Mathf.PI * 2f;
                    float endFat = 1f + 1.6f * (Mathf.Exp(-u * 18f) + Mathf.Exp(-(1f - u) * 18f)); // glued, thicker ends
                    Vector3 wave = up * Mathf.Sin(u * Mathf.PI * 3f - age * 40f) * ripple * Mathf.Sin(u * Mathf.PI);
                    Vector3 c = a + axis * u + wave + (side * Mathf.Cos(ang) + up * Mathf.Sin(ang)) * bundle * endFat * 0.7f;
                    float r = thick * endFat * (0.85f + 0.15f * Mathf.Sin(u * 37f + s));
                    for (int j = 0; j <= Sides; j++)
                    {
                        float ja = j / (float)Sides * Mathf.PI * 2f;
                        Vector3 n = side * Mathf.Cos(ja) + up * Mathf.Sin(ja);
                        verts[idx] = c + n * r;
                        norms[idx] = n;
                        uvs[idx] = new Vector2(j / (float)Sides, u * len);
                        idx++;
                    }
                }
            }
            // loose fibres: short hairs sticking out along the rope (always the same spots, so they don't flicker)
            for (int f = 0; f < Fibres; f++)
            {
                float u = (f + 0.5f) / Fibres + Mathf.Sin(f * 12.9898f) * 0.03f;
                float ang = f * 2.399f;
                Vector3 c = a + axis * u;
                Vector3 outDir = (side * Mathf.Cos(ang) + up * Mathf.Sin(ang));
                Vector3 tip = c + outDir * (0.03f + 0.02f * Mathf.Abs(Mathf.Sin(f * 7.1f))) * size + dir * 0.04f * size;
                Vector3 w = Vector3.Cross(outDir, dir) * 0.0015f * size;
                verts[idx] = c - w; verts[idx + 1] = c + w; verts[idx + 2] = tip - w * 0.3f; verts[idx + 3] = tip + w * 0.3f;
                for (int k = 0; k < 4; k++) { norms[idx + k] = outDir; uvs[idx + k] = new Vector2(k & 1, 0); }
                idx += 4;
            }
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.RecalculateBounds();
        }

        // ================================================================== the web left on the wall
        class SplatWeb { public GameObject go; public Renderer r; public float born; }
        static SplatWeb[] splats;
        static int nextSplat;
        static Mesh webMesh;
        const float SplatLife = 12f;

        /// A small sticky web where a rope (or a web ball) stuck.
        public static void Splat(Vector3 at, Vector3 normal, float size)
        {
            if (splats == null)
            {
                splats = new SplatWeb[10];
                webMesh = MakeWebMesh();
                for (int i = 0; i < splats.Length; i++)
                {
                    var go = new GameObject("Stuck Web");
                    go.layer = 2;
                    go.transform.SetParent(Root(), false);
                    go.AddComponent<MeshFilter>().sharedMesh = webMesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = Silk();
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    go.SetActive(false);
                    splats[i] = new SplatWeb { go = go, r = r };
                }
                Root().gameObject.AddComponent<WebKeeper>();
            }
            var s = splats[nextSplat];
            nextSplat = (nextSplat + 1) % splats.Length;
            s.go.SetActive(true);
            s.born = Time.time;
            s.go.transform.SetPositionAndRotation(at + normal * 0.01f * size,
                Quaternion.LookRotation(-normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.forward) * Quaternion.Euler(0, 0, Random.Range(0f, 360f)));
            s.go.transform.localScale = Vector3.one * 0.45f * size * Random.Range(0.85f, 1.2f);
        }

        /// A flat spider web: 9 spokes and 4 rings of thin quads (in the XY plane, facing -Z).
        static Mesh MakeWebMesh()
        {
            var v = new List<Vector3>(); var t = new List<int>(); var n = new List<Vector3>();
            void Line(Vector3 p, Vector3 q, float w)
            {
                Vector3 d = (q - p).normalized; Vector3 o = new Vector3(-d.y, d.x, 0f) * w;
                int b = v.Count;
                v.Add(p - o); v.Add(p + o); v.Add(q - o); v.Add(q + o);
                for (int k = 0; k < 4; k++) n.Add(Vector3.back);
                t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b + 2); t.Add(b + 1); t.Add(b + 3);
                t.Add(b); t.Add(b + 2); t.Add(b + 1); t.Add(b + 2); t.Add(b + 3); t.Add(b + 1);
            }
            const int spokes = 9;
            var rnd = new System.Random(7);
            float[] reach = new float[spokes];
            for (int i = 0; i < spokes; i++)
            {
                reach[i] = 0.75f + (float)rnd.NextDouble() * 0.25f;
                float a = i * Mathf.PI * 2f / spokes;
                Line(Vector3.zero, new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * reach[i], 0.012f);
            }
            for (int ring = 1; ring <= 4; ring++)
            {
                float rr = ring / 4.5f;
                for (int i = 0; i < spokes; i++)
                {
                    float a0 = i * Mathf.PI * 2f / spokes, a1 = (i + 1) * Mathf.PI * 2f / spokes;
                    int i1 = (i + 1) % spokes;
                    Vector3 p = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0)) * rr * reach[i];
                    Vector3 q = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1)) * rr * reach[i1];
                    Vector3 mid = (p + q) * 0.5f * 0.92f; // a little sag towards the middle
                    Line(p, mid, 0.008f); Line(mid, q, 0.008f);
                }
            }
            var m = new Mesh { name = "Stuck Web" };
            m.SetVertices(v); m.SetNormals(n); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        class WebKeeper : MonoBehaviour
        {
            void Update()
            {
                if (splats == null) return;
                foreach (var s in splats)
                    if (s.go.activeSelf && Time.time - s.born > SplatLife) s.go.SetActive(false);
            }
        }
    }
}
