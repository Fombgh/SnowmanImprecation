// Snowman Imprection - Be the Monster: tearing snowmen apart ("cheese pull" finishers)
// When a monster holds a survivor in one hand and grabs them with the other, the round tells every headset
// (BtmRound.OnPull) and this shows the tear as it happens:
//   LIMB  the arm comes away from the shoulder and follows the monster's pulling hand; the snow and the inside
//         of the shoulder stretch between them in gooey strands that sag, thin out and snap one by one
//   HEAD  the same with the head and the neck
//   BODY  the snowman splits down the middle into two halves (each in the monster's hands), red and wet where
//         they came apart, with strands stretching across the gap
// When the finisher lands (or the pull is let go) the last strands snap: the pieces stay in the monster's
// hands while it keeps gripping and drop (with real physics) when it lets go. Every piece is made from the
// victim's own snowman, posed as they were, in their own colour: a headless body, a loose head, two halves.
// Blood is solid, glossy drops that fly, fall and splat where they land, not flat particles.
// Kills without a pull (the slam, the last punch) make the same pieces, thrown apart.
// Nothing is shown in the victim's own face (their headset only gets the blood and the red flash).

using System.Collections.Generic;
using SnowmanImprection.Net;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public static class BtmCarnage
    {
        // ================================================================== pieces
        class Piece
        {
            public GameObject go;
            public Transform t;
            public Rigidbody rb;
            public Vector3 capLocal, capNormalLocal; // where it tore, in the piece's space
            public float born;
        }

        class Strand
        {
            public Vector3 aLocal, bLocal;  // ends: on side A (anchor or piece) and on piece B
            public float radius, breakAt;   // breaks when stretched past this (metres)
            public bool snow;               // snow-coloured (else blood)
            public float brokeAt = -1f, brokeLen;
        }

        class Tear
        {
            public uint victim, monster;
            public ElimStyle style;
            public bool left;               // which arm (limb)
            public SnowmanAvatar av;
            public Transform anchor;        // side A when it's the live snowman (limb, head): their Body bone
            public Piece a, b;              // a == null: side A is the live snowman
            public readonly List<Renderer> hidden = new();
            public readonly List<Strand> strands = new();
            public int holdHand, pullHand;  // the monster's hands: 0 left, 1 right
            public Vector3 bOffset, aOffset;
            public Vector3 bVel, aVel, lastB, lastA;
            public float started, snappedAt = -1f, size;
            public bool snapped;
            public Mesh bloodMesh, snowMesh;
            public GameObject strandGo;
            public Vector3[] vb, vs, nb, ns; // strand mesh buffers
            public Material snowMat;
            public MaterialPropertyBlock snowMpb;
        }

        static readonly Dictionary<uint, Tear> pulls = new();
        static readonly List<Tear> finished = new();
        static readonly List<Piece> loose = new();
        static Transform root;
        static Material capMat, bloodMat, fleshMat;
        static MaterialPropertyBlock mpb;
        static int worldMask;
        const int StrandCount = 16, StrandSegs = 10, StrandSides = 4;
        const float PieceLife = 30f;

        static void Ensure()
        {
            if (root) return;
            root = new GameObject("Be the Monster Carnage").transform;
            root.gameObject.AddComponent<Keeper>();
            mpb = new MaterialPropertyBlock();
            worldMask = ~(1 << 2);
            foreach (var n in new[] { "Player", "PlayerBody", "Monster" }) { int l = LayerMask.NameToLayer(n); if (l >= 0) worldMask &= ~(1 << l); }
            bloodMat = BtmGore.Lit(new Color(0.38f, 0.0f, 0.02f), 0.92f);
            fleshMat = BtmGore.Lit(new Color(0.6f, 0.08f, 0.1f), 0.75f);
            capMat = BtmGore.Lit(Color.white, 0.8f);
            capMat.mainTexture = WoundTexture(128);
            if (capMat.HasProperty("_BaseMap")) capMat.SetTexture("_BaseMap", capMat.mainTexture);
            blobs = new Blob[56];
            for (int i = 0; i < blobs.Length; i++) blobs[i] = MakeBlob();
        }

        /// The torn face: wet red flesh, darker clotted blood in blotches, pink snow soaked at the rim.
        static Texture2D WoundTexture(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Btm_Wound", wrapMode = TextureWrapMode.Repeat };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)n, v = y / (float)n;
                float big = Mathf.PerlinNoise(u * 5f + 3.1f, v * 5f + 7.7f);
                float fine = Mathf.PerlinNoise(u * 22f, v * 22f);
                float vein = 1f - Mathf.Abs(Mathf.PerlinNoise(u * 9f + 11f, v * 9f) * 2f - 1f);
                Color flesh = Color.Lerp(new Color(0.55f, 0.06f, 0.08f), new Color(0.78f, 0.22f, 0.24f), fine * 0.7f);
                Color clot = new Color(0.22f, 0.0f, 0.02f);
                Color c = Color.Lerp(flesh, clot, Mathf.SmoothStep(0.45f, 0.75f, big));
                c = Color.Lerp(c, new Color(0.35f, 0.02f, 0.04f), Mathf.Pow(vein, 12f) * 0.8f);
                px[y * n + x] = c;
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        // ================================================================== who is who
        static SnowmanAvatar AvatarOf(uint id)
        {
            if (id == BtmPlayers.LocalId) return BtmLocalPlayer.Instance ? BtmLocalPlayer.Instance.Avatar : null;
            var np = BtmPlayers.RemoteAvatar(id);
            return np ? np.avatar : null;
        }

        static bool Hand(uint monster, int hand, out Vector3 pos)
        {
            pos = default;
            if (!BtmPlayers.TryGetPose(monster, out _, out var l, out var r)) return false;
            pos = hand == 0 ? l : r;
            return true;
        }

        static float Grip(uint monster, int hand)
        {
            if (monster == BtmPlayers.LocalId) return BtmInput.Grip(hand == 0);
            var np = BtmPlayers.RemoteAvatar(monster);
            if (!np || !np.avatar) return 0f;
            return hand == 0 ? np.avatar.LeftFingers : np.avatar.RightFingers;
        }

        static Transform Bone(SnowmanAvatar av, string n)
        {
            foreach (var t in av.GetComponentsInChildren<Transform>(true)) if (t.name == n && !t.GetComponent<Renderer>()) return t;
            return null;
        }

        static bool IsArm(Renderer r, bool left) { string s = left ? "_L" : "_R"; return (r.name.Contains("Arm" + s) || r.name.Contains("Mitten" + s)); }
        static bool IsHead(Renderer r) => r.name.Contains("Head") || r.name.Contains("Hat");

        // ================================================================== baking the victim
        class Baked
        {
            public SkinnedMeshRenderer src;
            public Vector3[] v, n; public Vector2[] uv;
            public List<int[]> subs = new();
            public Material[] mats;
            public MaterialPropertyBlock[] blocks;
        }

        static readonly List<Baked> bakedCache = new();

        /// The victim's snowman meshes as they are posed right now, in world space (with their colour).
        static List<Baked> Bake(SnowmanAvatar av, System.Func<Renderer, bool> which)
        {
            var list = new List<Baked>();
            foreach (var smr in av.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!smr.sharedMesh || !which(smr)) continue;
                var m = new Mesh();
                try { smr.BakeMesh(m, true); }
                catch { Object.Destroy(m); continue; }
                if (m.vertexCount == 0) { Object.Destroy(m); continue; }
                var b = new Baked { src = smr };
                var tr = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                b.v = m.vertices; b.n = m.normals; b.uv = m.uv;
                if (b.uv == null || b.uv.Length != b.v.Length) b.uv = new Vector2[b.v.Length];
                if (b.n == null || b.n.Length != b.v.Length) { m.RecalculateNormals(); b.n = m.normals; }
                for (int i = 0; i < b.v.Length; i++) { b.v[i] = tr.MultiplyPoint3x4(b.v[i]); b.n[i] = tr.MultiplyVector(b.n[i]); }
                for (int s = 0; s < m.subMeshCount; s++) b.subs.Add(m.GetTriangles(s));
                b.mats = smr.sharedMaterials;
                b.blocks = new MaterialPropertyBlock[b.mats.Length];
                for (int s = 0; s < b.mats.Length; s++)
                {
                    if (!smr.HasPropertyBlock()) continue;
                    var blk = new MaterialPropertyBlock();
                    smr.GetPropertyBlock(blk, s);
                    b.blocks[s] = blk.isEmpty ? null : blk;
                }
                Object.Destroy(m);
                list.Add(b);
            }
            return list;
        }

        /// Collects triangles into a new mesh (old vertex index -> new).
        class Builder
        {
            public readonly List<Vector3> v = new(), n = new();
            public readonly List<Vector2> uv = new();
            public readonly List<List<int>> subs = new();
            readonly Dictionary<int, int> map = new();
            public readonly List<(Vector3 a, Vector3 b)> cuts = new();
            public Builder(int subCount) { for (int i = 0; i < subCount + 1; i++) subs.Add(new List<int>()); } // +1: the torn face
            public int Old(Baked s, int i)
            {
                if (map.TryGetValue(i, out var k)) return k;
                k = v.Count; v.Add(s.v[i]); n.Add(s.n[i]); uv.Add(s.uv[i]); map[i] = k; return k;
            }
            public int New(Vector3 p, Vector3 nn, Vector2 t) { int k = v.Count; v.Add(p); n.Add(nn); uv.Add(t); return k; }
        }

        /// Cuts a baked mesh with a plane: everything on the + side goes to `pos`, the rest to `neg`. Triangles across
        /// the cut are split exactly, and each side gets a torn face (fanned from the middle of the cut).
        static void Slice(Baked s, Vector3 p0, Vector3 nrm, Builder pos, Builder neg)
        {
            for (int sm = 0; sm < s.subs.Count; sm++)
            {
                var tris = s.subs[sm];
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                    float d0 = Vector3.Dot(s.v[i0] - p0, nrm), d1 = Vector3.Dot(s.v[i1] - p0, nrm), d2 = Vector3.Dot(s.v[i2] - p0, nrm);
                    bool s0 = d0 >= 0f, s1 = d1 >= 0f, s2 = d2 >= 0f;
                    if (s0 == s1 && s1 == s2)
                    {
                        var b = s0 ? pos : neg;
                        b.subs[sm].Add(b.Old(s, i0)); b.subs[sm].Add(b.Old(s, i1)); b.subs[sm].Add(b.Old(s, i2));
                        continue;
                    }
                    // rotate so i0 is the lone vertex
                    if (s1 != s0 && s1 != s2) { (i0, i1, i2) = (i1, i2, i0); (d0, d1, d2) = (d1, d2, d0); }
                    else if (s2 != s0 && s2 != s1) { (i0, i1, i2) = (i2, i0, i1); (d0, d1, d2) = (d2, d0, d1); }
                    bool lonePos = d0 >= 0f;
                    float ta = d0 / (d0 - d1), tb = d0 / (d0 - d2);
                    Vector3 pa = Vector3.Lerp(s.v[i0], s.v[i1], ta), pb = Vector3.Lerp(s.v[i0], s.v[i2], tb);
                    Vector3 na = Vector3.Lerp(s.n[i0], s.n[i1], ta), nb = Vector3.Lerp(s.n[i0], s.n[i2], tb);
                    Vector2 ua = Vector2.Lerp(s.uv[i0], s.uv[i1], ta), ub = Vector2.Lerp(s.uv[i0], s.uv[i2], tb);
                    var lone = lonePos ? pos : neg; var pair = lonePos ? neg : pos;
                    int l0 = lone.Old(s, i0), la = lone.New(pa, na, ua), lb = lone.New(pb, nb, ub);
                    lone.subs[sm].Add(l0); lone.subs[sm].Add(la); lone.subs[sm].Add(lb);
                    int p1 = pair.Old(s, i1), p2 = pair.Old(s, i2), qa = pair.New(pa, na, ua), qb = pair.New(pb, nb, ub);
                    pair.subs[sm].Add(qa); pair.subs[sm].Add(p1); pair.subs[sm].Add(p2);
                    pair.subs[sm].Add(qa); pair.subs[sm].Add(p2); pair.subs[sm].Add(qb);
                    pos.cuts.Add((pa, pb)); neg.cuts.Add((pa, pb));
                }
            }
            Cap(pos, -nrm); Cap(neg, nrm);
        }

        /// The torn face: triangles from the middle of the cut to every cut edge, facing `face`.
        static void Cap(Builder b, Vector3 face)
        {
            if (b.cuts.Count == 0) return;
            Vector3 c = Vector3.zero;
            foreach (var e in b.cuts) c += e.a + e.b;
            c /= b.cuts.Count * 2;
            Vector3 ax = Vector3.Cross(face, Mathf.Abs(face.y) < 0.9f ? Vector3.up : Vector3.right).normalized, ay = Vector3.Cross(face, ax);
            var cap = b.subs[b.subs.Count - 1];
            Vector2 UV(Vector3 p) => new Vector2(Vector3.Dot(p - c, ax), Vector3.Dot(p - c, ay)) * 3f;
            // the middle sinks in a little: a wet hollow, not a flat plate
            int mid = b.New(c - face * 0.01f * PlayerSize.Current, face, UV(c));
            foreach (var e in b.cuts)
            {
                int ia = b.New(e.a, face, UV(e.a)), ib = b.New(e.b, face, UV(e.b));
                bool ok = Vector3.Dot(Vector3.Cross(e.a - c, e.b - c), face) > 0f;
                cap.Add(mid); cap.Add(ok ? ia : ib); cap.Add(ok ? ib : ia);
            }
            b.cuts.Clear();
            b.cuts.Add((c, c)); // remember the middle of the torn face
        }

        /// Turns builders (one per source renderer) into a piece in the world.
        static Piece MakePiece(string name, List<(Baked src, Builder b)> parts, Vector3 capWorld, Vector3 capNormal, float size)
        {
            Vector3 center = Vector3.zero; int count = 0;
            foreach (var (_, b) in parts) foreach (var p in b.v) { center += p; count++; }
            if (count == 0) return null;
            center /= count;
            var go = new GameObject(name);
            go.layer = 2;
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(center, Quaternion.identity);
            var bounds = new Bounds(Vector3.zero, Vector3.zero); bool first = true;
            foreach (var (src, b) in parts)
            {
                if (b.v.Count == 0) continue;
                var child = new GameObject(src.src.name);
                child.layer = 2;
                child.transform.SetParent(go.transform, false);
                var m = new Mesh { name = name + " " + src.src.name };
                if (b.v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                var local = new List<Vector3>(b.v.Count);
                foreach (var p in b.v) { var q = p - center; local.Add(q); if (first) { bounds = new Bounds(q, Vector3.zero); first = false; } else bounds.Encapsulate(q); }
                m.SetVertices(local); m.SetNormals(b.n); m.SetUVs(0, b.uv);
                m.subMeshCount = b.subs.Count;
                for (int s = 0; s < b.subs.Count; s++) m.SetTriangles(b.subs[s], s);
                m.RecalculateBounds();
                child.AddComponent<MeshFilter>().sharedMesh = m;
                var r = child.AddComponent<MeshRenderer>();
                var mats = new Material[b.subs.Count];
                for (int s = 0; s < mats.Length; s++) mats[s] = s < src.mats.Length ? src.mats[s] : capMat;
                r.sharedMaterials = mats;
                for (int s = 0; s < src.blocks.Length && s < mats.Length; s++) if (src.blocks[s] != null) r.SetPropertyBlock(src.blocks[s], s);
            }
            var col = go.AddComponent<BoxCollider>();
            col.center = bounds.center; col.size = Vector3.Max(bounds.size, Vector3.one * 0.08f * size) * 0.85f;
            col.enabled = false;
            return new Piece { go = go, t = go.transform, capLocal = capWorld - center, capNormalLocal = capNormal, born = Time.time };
        }

        /// Builds the piece(s) for a style from the victim as they stand. side A null = the live snowman stays.
        static bool Build(Tear t, Vector3 pullDir)
        {
            var av = t.av;
            float size = t.size;
            var body = Bone(av, "Body"); var head = Bone(av, "Head");
            if (!body) return false;
            t.anchor = body;
            if (t.style == ElimStyle.Body)
            {
                var all = Bake(av, r => true);
                if (all.Count == 0) return false;
                Vector3 mid = head ? Vector3.Lerp(head.position, body.position, 0.5f) : body.position;
                Vector3 n = Vector3.ProjectOnPlane(pullDir, Vector3.up);
                if (n.sqrMagnitude < 1e-4f) n = Vector3.ProjectOnPlane(body.right, Vector3.up);
                n.Normalize();
                var posParts = new List<(Baked, Builder)>(); var negParts = new List<(Baked, Builder)>();
                foreach (var b in all)
                {
                    var bp = new Builder(b.subs.Count); var bn = new Builder(b.subs.Count);
                    Slice(b, mid, n, bp, bn);
                    posParts.Add((b, bp)); negParts.Add((b, bn));
                }
                t.b = MakePiece("Torn Half", posParts, mid, -n, size);
                t.a = MakePiece("Torn Half", negParts, mid, n, size);
                if (t.a == null || t.b == null) return false;
                foreach (var r in av.GetComponentsInChildren<Renderer>(true)) if (r.enabled && !r.forceRenderingOff) { r.forceRenderingOff = true; t.hidden.Add(r); }
                AddStrands(t, mid, n, size, 0.32f);
                return true;
            }
            // limb or head: piece B is the arm or the head, the rest of the snowman stays alive
            System.Func<Renderer, bool> which = t.style == ElimStyle.Head ? IsHead : (r => IsArm(r, t.left));
            var parts = Bake(av, which);
            if (parts.Count == 0) return false;
            // where it joins the body: the vertex nearest the body's middle
            Vector3 joint = body.position; float best = float.MaxValue;
            Vector3 bc = body.position;
            foreach (var p in parts) foreach (var v in p.v) { float d = (v - bc).sqrMagnitude; if (d < best) { best = d; joint = v; } }
            if (t.style == ElimStyle.Head && head) joint = Vector3.Lerp(joint, head.position, 0.25f);
            var builders = new List<(Baked, Builder)>();
            Vector3 face = (bc - joint).sqrMagnitude > 1e-6f ? (bc - joint).normalized : Vector3.down;
            foreach (var p in parts)
            {
                var b = new Builder(p.subs.Count);
                for (int s = 0; s < p.subs.Count; s++) foreach (var i in p.subs[s]) b.subs[s].Add(b.Old(p, i));
                builders.Add((p, b));
            }
            // a red torn disc where it came off (the neck / the shoulder end of the arm)
            var first = builders[0].Item2;
            first.cuts.Clear();
            float rr = (t.style == ElimStyle.Head ? 0.1f : 0.04f) * size;
            Vector3 ax = Vector3.Cross(face, Mathf.Abs(face.y) < 0.9f ? Vector3.up : Vector3.right).normalized, ay = Vector3.Cross(face, ax);
            for (int k = 0; k < 10; k++)
            {
                float a0 = k * Mathf.PI * 0.2f, a1 = (k + 1) * Mathf.PI * 0.2f;
                float w0 = 1f + 0.25f * Mathf.Sin(k * 2.3f), w1 = 1f + 0.25f * Mathf.Sin((k + 1) * 2.3f);
                first.cuts.Add((joint + (ax * Mathf.Cos(a0) + ay * Mathf.Sin(a0)) * rr * w0, joint + (ax * Mathf.Cos(a1) + ay * Mathf.Sin(a1)) * rr * w1));
            }
            Cap(first, face);
            t.b = MakePiece(t.style == ElimStyle.Head ? "Torn Head" : "Torn Arm", builders, joint, face, size);
            if (t.b == null) return false;
            foreach (var r in av.GetComponentsInChildren<Renderer>(true)) if (which(r) && r.enabled && !r.forceRenderingOff) { r.forceRenderingOff = true; t.hidden.Add(r); }
            AddStrands(t, joint, face, size, rr / size * 1.6f);
            return true;
        }

        static void AddStrands(Tear t, Vector3 joint, Vector3 face, float size, float spread)
        {
            Vector3 ax = Vector3.Cross(face, Mathf.Abs(face.y) < 0.9f ? Vector3.up : Vector3.right).normalized, ay = Vector3.Cross(face, ax);
            for (int i = 0; i < StrandCount; i++)
            {
                Vector2 c = Random.insideUnitCircle * spread * size;
                Vector2 c2 = c + Random.insideUnitCircle * spread * 0.3f * size;
                Vector3 wa = joint + ax * c.x + ay * c.y, wb = joint + ax * c2.x + ay * c2.y;
                var s = new Strand
                {
                    aLocal = t.a != null ? wa - t.a.t.position : t.anchor.InverseTransformPoint(wa),
                    bLocal = wb - t.b.t.position,
                    radius = Random.Range(0.004f, 0.016f) * size,
                    snow = i % 3 != 0,
                };
                s.breakAt = (0.12f + s.radius / size * 30f * Random.Range(0.7f, 1.3f)) * size; // thick strands last longer
                t.strands.Add(s);
            }
            // the strands: two meshes (snow coloured, blood)
            t.strandGo = new GameObject("Strands");
            t.strandGo.layer = 2;
            t.strandGo.transform.SetParent(root, false);
            int verts = StrandCount * (StrandSegs + 1) * (StrandSides + 1);
            t.vb = new Vector3[verts]; t.nb = new Vector3[verts]; t.vs = new Vector3[verts]; t.ns = new Vector3[verts];
            var tris = new List<int>();
            for (int s = 0; s < StrandCount; s++)
                for (int i = 0; i < StrandSegs; i++)
                    for (int j = 0; j < StrandSides; j++)
                    {
                        int r0 = (s * (StrandSegs + 1) + i) * (StrandSides + 1) + j, r1 = r0 + StrandSides + 1;
                        tris.Add(r0); tris.Add(r1); tris.Add(r0 + 1); tris.Add(r0 + 1); tris.Add(r1); tris.Add(r1 + 1);
                    }
            t.bloodMesh = NewStrandMesh(verts, tris); t.snowMesh = NewStrandMesh(verts, tris);
            Renderer Child(string n, Mesh m, Material mat)
            {
                var g = new GameObject(n); g.layer = 2; g.transform.SetParent(t.strandGo.transform, false);
                g.AddComponent<MeshFilter>().sharedMesh = m;
                var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                return r;
            }
            Child("Blood Strands", t.bloodMesh, bloodMat);
            // snow strands: the victim's own snow material and colour
            Material snow = fleshMat; MaterialPropertyBlock blk = null;
            foreach (var smr in t.av.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mats = smr.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] && mats[i].name.StartsWith("M_Snow")) { snow = mats[i]; if (smr.HasPropertyBlock()) { blk = new MaterialPropertyBlock(); smr.GetPropertyBlock(blk, i); } break; }
                if (snow != fleshMat) break;
            }
            var sr = Child("Snow Strands", t.snowMesh, snow);
            if (blk != null && !blk.isEmpty) sr.SetPropertyBlock(blk);
        }

        static Mesh NewStrandMesh(int verts, List<int> tris)
        {
            var m = new Mesh { name = "Torn Strands" };
            m.MarkDynamic();
            m.vertices = new Vector3[verts]; m.normals = new Vector3[verts];
            m.SetTriangles(tris, 0);
            return m;
        }

        // ================================================================== events from the round
        /// The monster started (or stopped) pulling a held survivor apart.
        public static void Pull(uint victim, uint monster, ElimStyle style, bool leftArm, bool active)
        {
            Ensure();
            if (!active) { if (pulls.TryGetValue(victim, out var old)) { pulls.Remove(victim); Cancel(old); } return; }
            if (victim == BtmPlayers.LocalId || pulls.ContainsKey(victim)) return; // nothing in your own face
            var av = AvatarOf(victim);
            var round = BtmRound.Instance;
            var e = round ? round.State.Find(victim) : null;
            if (!av || e == null || e.HeldBy != monster) return;
            var t = new Tear { victim = victim, monster = monster, style = style, left = leftArm, av = av, size = PlayerSize.Current, started = Time.time };
            t.holdHand = e.HeldHand == 0 ? 0 : 1; t.pullHand = 1 - t.holdHand;
            if (!Hand(monster, t.pullHand, out var ph) || !Hand(monster, t.holdHand, out var hh)) return;
            if (style == ElimStyle.Limb && e.LostArm(leftArm)) return;
            if (!Build(t, ph - hh)) { Cleanup(t); return; }
            t.bOffset = t.b.t.position - ph; t.lastB = t.b.t.position;
            if (t.a != null) { t.aOffset = t.a.t.position - hh; t.lastA = t.a.t.position; }
            pulls[victim] = t;
            GameSounds_Play("Btm_Grab", t.b.t.position, 0.6f, 0.8f);
        }

        /// The finisher landed. Returns true if it made the pieces (so the old effect doesn't throw its own).
        public static bool Snap(uint victim, ElimStyle style, bool leftArm, Vector3 dir, uint monster, bool survives)
        {
            Ensure();
            if (victim == BtmPlayers.LocalId) { Drop(victim); return false; }
            float size = PlayerSize.Current;
            // what actually happens: the last punch knocks the head off; the last arm torn off tears them in two
            var kind = style == ElimStyle.Punch ? ElimStyle.Head : (style == ElimStyle.Limb && !survives ? ElimStyle.Body : style);
            if (!pulls.TryGetValue(victim, out var t) || t.style != kind)
            {
                if (t != null) { pulls.Remove(victim); Cancel(t); }
                // no pull (the slam, the last punch, a lost message): tear them apart now and throw the pieces
                var av = AvatarOf(victim);
                if (!av) return false;
                t = new Tear { victim = victim, monster = monster, style = kind, left = leftArm, av = av, size = size, started = Time.time };
                Vector3 side = Vector3.Cross(Vector3.up, dir.sqrMagnitude > 1e-4f ? dir : Vector3.forward);
                if (!Build(t, kind == ElimStyle.Body ? side : dir)) { Cleanup(t); return false; }
                t.holdHand = t.pullHand = -1; // nobody holds the pieces
                Vector3 up = Vector3.up * 3f * size;
                t.bVel = (dir * 4f + Random.insideUnitSphere) * size + up;
                t.aVel = kind == ElimStyle.Body ? (-dir * 2.5f * size + up * 0.5f) : Vector3.zero;
            }
            else pulls.Remove(victim);
            SnapNow(t, survives);
            return true;
        }

        static void SnapNow(Tear t, bool survives)
        {
            t.snapped = true; t.snappedAt = Time.time;
            float size = t.size;
            // the last strands go
            foreach (var s in t.strands) if (s.brokeAt < 0f) Break(t, s);
            // the live snowman: the hidden parts show again (a lost arm is scaled away; a dead snowman is hidden)
            if (t.a == null || !survives) foreach (var r in t.hidden) if (r) r.forceRenderingOff = false;
            if (!survives) t.hidden.Clear();
            // blood everywhere from the torn faces
            Vector3 capB = t.b.t.TransformPoint(t.b.capLocal);
            Vector3 capA = t.a != null ? t.a.t.TransformPoint(t.a.capLocal) : capB;
            Burst(capB, t.b.t.TransformDirection(t.b.capNormalLocal), size, 14);
            if (t.a != null) Burst(capA, t.a.t.TransformDirection(t.a.capNormalLocal), size, 14);
            AttachFountain(t.b, size, 2.2f);
            if (t.a != null) AttachFountain(t.a, size, 2.8f);
            GameSounds_Play("Btm_Splat", capB, 0.8f, 1f);
            finished.Add(t);
            while (finished.Count > 6) { var old = finished[0]; finished.RemoveAt(0); Cleanup(old); }
        }

        static void AttachFountain(Piece p, float size, float seconds)
        {
            var cap = new GameObject("Torn Face").transform;
            cap.SetParent(p.t, false);
            cap.localPosition = p.capLocal;
            cap.rotation = Quaternion.LookRotation(p.t.TransformDirection(p.capNormalLocal));
            BtmGore.Fountain(cap.position, cap.forward, size * 0.8f, seconds, cap);
        }

        /// Pulled apart and let go (no finisher): everything snaps back.
        static void Cancel(Tear t)
        {
            foreach (var r in t.hidden) if (r) r.forceRenderingOff = false;
            t.hidden.Clear();
            Cleanup(t);
        }

        static void Drop(uint victim) { if (pulls.TryGetValue(victim, out var t)) { pulls.Remove(victim); Cancel(t); } }

        static void Cleanup(Tear t)
        {
            foreach (var r in t.hidden) if (r) r.forceRenderingOff = false;
            t.hidden.Clear();
            if (t.a != null && t.a.go) Object.Destroy(t.a.go);
            if (t.b != null && t.b.go) Object.Destroy(t.b.go);
            if (t.strandGo) Object.Destroy(t.strandGo);
            if (t.bloodMesh) Object.Destroy(t.bloodMesh);
            if (t.snowMesh) Object.Destroy(t.snowMesh);
        }

        /// A new round: no pieces left lying around.
        public static void ClearAll()
        {
            foreach (var t in pulls.Values) Cancel(t);
            pulls.Clear();
            foreach (var t in finished) Cleanup(t);
            finished.Clear();
            if (blobs != null) foreach (var b in blobs) b.go.SetActive(false);
        }

        static void Break(Tear t, Strand s)
        {
            s.brokeAt = Time.time;
            Vector3 a = StrandA(t, s), b = t.b.t.TransformPoint(s.bLocal);
            s.brokeLen = Vector3.Distance(a, b);
            Vector3 mid = (a + b) * 0.5f;
            if (s.radius > 0.008f * t.size) for (int i = 0; i < 2; i++) Throw(mid, Random.insideUnitSphere * 1.5f * t.size + Vector3.down, t.size * 0.7f);
        }

        static Vector3 StrandA(Tear t, Strand s) => t.a != null ? t.a.t.TransformPoint(s.aLocal) : (t.anchor ? t.anchor.TransformPoint(s.aLocal) : t.b.t.position);

        // ================================================================== every frame
        static void Tick()
        {
            float dt = Time.deltaTime;
            float now = Time.time;
            var round = BtmRound.Instance;
            // pulls in progress
            List<uint> drop = null;
            foreach (var kv in pulls)
            {
                var t = kv.Value;
                var e = round ? round.State.Find(t.victim) : null;
                if (e == null || e.HeldBy != t.monster || now - t.started > 10f || !t.av) { (drop ??= new List<uint>()).Add(kv.Key); continue; }
                Follow(t, dt, true);
                DriveStrands(t, dt);
            }
            if (drop != null) foreach (var id in drop) { var t = pulls[id]; pulls.Remove(id); Cancel(t); }
            // snapped: the pieces stay in the monster's hands while it grips, then fall
            for (int i = finished.Count - 1; i >= 0; i--)
            {
                var t = finished[i];
                if (t.b == null || !t.b.go) { finished.RemoveAt(i); Cleanup(t); continue; }
                float age = now - t.snappedAt;
                Hold(t, t.b, t.pullHand, ref t.bVel, ref t.lastB, t.bOffset, dt, age);
                if (t.a != null) Hold(t, t.a, t.holdHand, ref t.aVel, ref t.lastA, t.aOffset, dt, age);
                DriveStrands(t, dt);
                if (age > 2f && t.strandGo) { Object.Destroy(t.strandGo); t.strandGo = null; }
                // after a while the pieces sink into the snow and go
                float life = now - t.b.born;
                if (life > PieceLife)
                {
                    float k = Mathf.Clamp01(1f - (life - PieceLife) / 2f);
                    t.b.t.localScale = Vector3.one * k; if (t.a != null) t.a.t.localScale = Vector3.one * k;
                    if (k <= 0f) { finished.RemoveAt(i); Cleanup(t); }
                }
            }
            TickBlobs(dt);
        }

        /// While pulling: B goes with the pulling hand, A (if it's a piece) with the holding hand, a little springy,
        /// each turning so its torn face looks at the other side.
        static void Follow(Tear t, float dt, bool pulling)
        {
            if (Hand(t.monster, t.pullHand, out var ph)) Spring(t.b, ph + t.bOffset, ref t.bVel, dt);
            if (t.a != null && Hand(t.monster, t.holdHand, out var hh)) Spring(t.a, hh + t.aOffset, ref t.aVel, dt);
            Vector3 capB = t.b.t.TransformPoint(t.b.capLocal);
            Vector3 capA = t.a != null ? t.a.t.TransformPoint(t.a.capLocal) : (t.anchor ? t.anchor.position : capB);
            Face(t.b, capA, dt);
            if (t.a != null) Face(t.a, capB, dt);
            // blood drips off the stretch now and then
            if (Random.value < dt * 6f && t.strands.Count > 0)
            {
                var s = t.strands[Random.Range(0, t.strands.Count)];
                if (s.brokeAt < 0f) Throw(Vector3.Lerp(StrandA(t, s), t.b.t.TransformPoint(s.bLocal), Random.value), Vector3.down * 0.3f, t.size * 0.6f);
            }
        }

        static void Spring(Piece p, Vector3 target, ref Vector3 vel, float dt)
        {
            // a stiff, slightly wobbly spring (the piece lags and jiggles behind the hand)
            Vector3 x = p.t.position;
            vel += ((target - x) * 220f - vel * 18f) * dt;
            p.t.position = x + vel * dt;
        }

        static void Face(Piece p, Vector3 other, float dt)
        {
            Vector3 n = p.t.TransformDirection(p.capNormalLocal);
            Vector3 cap = p.t.TransformPoint(p.capLocal);
            Vector3 want = other - cap;
            if (want.sqrMagnitude < 1e-6f) return;
            var q = Quaternion.FromToRotation(n, want.normalized);
            q = Quaternion.Slerp(Quaternion.identity, q, 1f - Mathf.Exp(-6f * dt));
            // turn about the torn face, not the middle, so the joint stays put
            p.t.rotation = q * p.t.rotation;
            p.t.position += cap - p.t.TransformPoint(p.capLocal);
        }

        static void Hold(Tear t, Piece p, int hand, ref Vector3 vel, ref Vector3 last, Vector3 offset, float dt, float age)
        {
            if (!p.rb)
            {
                bool holding = hand >= 0 && age < 8f && Grip(t.monster, hand) > 0.4f && Hand(t.monster, hand, out var hp);
                if (holding && Hand(t.monster, hand, out var hpos))
                {
                    Vector3 before = p.t.position;
                    Spring(p, hpos + offset, ref vel, dt);
                    vel = Vector3.Lerp(vel, (p.t.position - before) / Mathf.Max(dt, 1e-4f), 0.5f);
                    // a little blood keeps dripping from the held piece
                    if (Random.value < dt * 5f) Throw(p.t.TransformPoint(p.capLocal), Vector3.down * 0.5f, t.size * 0.6f);
                    return;
                }
                // let go (or thrown): real physics from here
                p.rb = p.go.AddComponent<Rigidbody>();
                p.rb.mass = 4f; p.rb.drag = 0.1f; p.rb.angularDrag = 0.6f;
                p.rb.interpolation = RigidbodyInterpolation.Interpolate;
                p.rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var col = p.go.GetComponent<BoxCollider>(); if (col) col.enabled = true;
                p.rb.velocity = Vector3.ClampMagnitude(vel, 14f * t.size);
                p.rb.angularVelocity = Random.insideUnitSphere * 4f;
            }
            else if (p.rb.velocity.sqrMagnitude > 0.5f && Random.value < Time.deltaTime * 8f)
                Throw(p.t.TransformPoint(p.capLocal), p.rb.velocity * 0.3f, t.size * 0.6f); // a trail of blood as it flies
        }

        /// Rebuilds the strand tubes: they sag under their weight, get thinner the more they stretch, snap when
        /// stretched too far, and the broken ends droop and shrink back.
        static void DriveStrands(Tear t, float dt)
        {
            if (!t.strandGo || t.b == null) return;
            float size = t.size;
            int idx = 0;
            for (int si = 0; si < t.strands.Count; si++)
            {
                var s = t.strands[si];
                Vector3 a = StrandA(t, s), b = t.b.t.TransformPoint(s.bLocal);
                float len = Vector3.Distance(a, b);
                if (s.brokeAt < 0f && !t.snapped && len > s.breakAt) Break(t, s);
                var vbuf = s.snow ? t.vs : t.vb; var nbuf = s.snow ? t.ns : t.nb;
                // the other mesh gets this strand collapsed (one strand lives in one of the two meshes)
                var vOther = s.snow ? t.vb : t.vs;
                int start = idx;
                for (int i = 0; i <= StrandSegs; i++)
                    for (int j = 0; j <= StrandSides; j++) { vOther[idx] = a; idx++; }
                idx = start;
                float stretch = Mathf.Clamp01(len / Mathf.Max(1e-4f, s.breakAt));
                float age = s.brokeAt >= 0f ? Time.time - s.brokeAt : 0f;
                float hang = s.brokeAt >= 0f ? Mathf.Clamp01(1f - age / 0.7f) : 1f; // broken ends shrink back
                for (int half = 0; half < 2; half++)
                {
                    int segs = StrandSegs / 2;
                    for (int i = 0; i <= segs; i++)
                    {
                        if (half == 1 && i == 0) continue; // shared middle ring
                        float u = (half == 0 ? i : segs + i) / (float)StrandSegs;
                        Vector3 p;
                        if (s.brokeAt < 0f)
                        {
                            p = Vector3.Lerp(a, b, u);
                            p += Vector3.down * Mathf.Sin(u * Mathf.PI) * len * 0.18f * (1f - stretch * 0.6f); // sag
                        }
                        else
                        {   // two dangling ends: each hangs from its piece, swinging down
                            Vector3 from = u < 0.5f ? a : b;
                            float along = (u < 0.5f ? u : 1f - u) * 2f; // 0 at the piece, 1 at the broken tip
                            Vector3 toward = (u < 0.5f ? b - a : a - b).normalized;
                            Vector3 dangle = Vector3.Slerp(toward, Vector3.down, Mathf.Clamp01(age * 3f + along * 0.5f));
                            p = from + dangle * along * s.brokeLen * 0.45f * hang;
                        }
                        float thin = s.brokeAt < 0f ? 1f - 0.75f * stretch * Mathf.Sin(u * Mathf.PI) : (1f - (u < 0.5f ? u : 1f - u) * 1.6f) * hang;
                        float r = s.radius * Mathf.Max(0.05f, thin);
                        Vector3 dir = (b - a).sqrMagnitude > 1e-8f ? (b - a).normalized : Vector3.up;
                        Vector3 sx = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.95f ? Vector3.up : Vector3.right).normalized, sy = Vector3.Cross(sx, dir);
                        for (int j = 0; j <= StrandSides; j++)
                        {
                            float ang = j / (float)StrandSides * Mathf.PI * 2f;
                            Vector3 nn = sx * Mathf.Cos(ang) + sy * Mathf.Sin(ang);
                            vbuf[idx] = p + nn * r; nbuf[idx] = nn; idx++;
                        }
                    }
                }
            }
            t.bloodMesh.vertices = t.vb; t.bloodMesh.normals = t.nb; t.bloodMesh.RecalculateBounds();
            t.snowMesh.vertices = t.vs; t.snowMesh.normals = t.ns; t.snowMesh.RecalculateBounds();
        }

        // ================================================================== blood drops (solid, glossy)
        class Blob { public GameObject go; public Transform t; public Vector3 pos, vel; public float size, until; }
        static Blob[] blobs;
        static int nextBlob;
        static Mesh blobMesh;

        static Blob MakeBlob()
        {
            if (!blobMesh) { var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); blobMesh = g.GetComponent<MeshFilter>().sharedMesh; Object.Destroy(g); }
            var go = new GameObject("Blood Drop");
            go.layer = 2;
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = blobMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = bloodMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.SetActive(false);
            return new Blob { go = go, t = go.transform };
        }

        /// One drop of blood flying from `at` with `vel`.
        public static void Throw(Vector3 at, Vector3 vel, float size)
        {
            Ensure();
            var b = blobs[nextBlob]; nextBlob = (nextBlob + 1) % blobs.Length;
            b.pos = at; b.vel = vel; b.size = size * Random.Range(0.6f, 1.4f); b.until = Time.time + 3f;
            b.go.SetActive(true);
            b.t.position = at;
        }

        /// A burst of drops out of a torn face.
        public static void Burst(Vector3 at, Vector3 dir, float size, int count)
        {
            Ensure();
            for (int i = 0; i < count; i++)
                Throw(at, (dir * Random.Range(1.5f, 4.5f) + Random.insideUnitSphere * 2f + Vector3.up * 1.5f) * size, size);
        }

        static void TickBlobs(float dt)
        {
            if (blobs == null) return;
            float g = 9.81f * PlayerSize.Current;
            foreach (var b in blobs)
            {
                if (!b.go.activeSelf) continue;
                if (Time.time > b.until) { b.go.SetActive(false); continue; }
                b.vel += Vector3.down * g * dt;
                Vector3 step = b.vel * dt;
                float len = step.magnitude;
                if (len > 1e-5f && Physics.Raycast(b.pos, step / len, out var hit, len, worldMask, QueryTriggerInteraction.Ignore))
                {   // splat where it lands
                    BtmGore.SplatAt(hit.point, hit.normal, Random.Range(0.06f, 0.16f) * b.size);
                    b.go.SetActive(false);
                    continue;
                }
                b.pos += step;
                // a drop stretches along its flight (a teardrop, not a ball)
                float sp = b.vel.magnitude;
                float d = 0.022f * b.size;
                b.t.SetPositionAndRotation(b.pos, sp > 0.01f ? Quaternion.LookRotation(b.vel / sp) : Quaternion.identity);
                b.t.localScale = new Vector3(d, d, d * Mathf.Clamp(1f + sp * 0.25f, 1f, 3.5f));
            }
        }

        static void GameSounds_Play(string name, Vector3 at, float vol, float pitch)
        {
            float size = PlayerSize.Current;
            var clip = name.EndsWith("Splat") ? Audio.GameSounds.Pick(name) : Audio.GameSounds.Get(name);
            Audio.GameSounds.PlayAt(clip, at, vol, 3f * size, 30f * size, pitch);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { root = null; pulls.Clear(); finished.Clear(); loose.Clear(); blobs = null; }

        [AddComponentMenu("")]
        class Keeper : MonoBehaviour
        {
            void LateUpdate() => Tick(); // after the snowmen and monsters are posed
        }
    }
}
