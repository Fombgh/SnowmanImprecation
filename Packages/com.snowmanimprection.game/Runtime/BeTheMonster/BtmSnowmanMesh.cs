// Snowman Imprection - Be the Monster: a snowman's own mesh, changed by what happens to them
// Every snowman in the Be the Monster scene gets its own copy of the body and head meshes, so they can be changed
// without touching anyone else:
//   * PUNCH DENTS: a punch caves the snow in where it landed (a crater pushed into the ball, with a raised rim
//     of packed snow and the shading bent into the hole). Each punch adds one, deeper and wider the harder the
//     game's knockback; they stay until the next round. No cracks or stickers floating in front of you.
//   * EYES THAT BULGE: the coal eyes swell and pop forward with how loud the player is talking (their voice, or
//     your microphone for your own snowman).
// The meshes have to be readable (the import settings for the Snowman Player sample turn that on). If they
// aren't, this quietly does nothing.

using System.Collections.Generic;
using SnowmanImprection.Net;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    [DefaultExecutionOrder(260)] // after SnowmanAvatar (200) and BtmSnowmanDamage (250)
    public class BtmSnowmanMesh : MonoBehaviour
    {
        class Part
        {
            public SkinnedMeshRenderer smr;
            public Mesh original, copy;
            public Vector3[] baseV, v, baseN, n;
            public int[] bone;           // the bone that moves each vertex most
            public Matrix4x4[] bind;
            public bool dirty;
        }

        readonly List<Part> parts = new();
        Part headPart;
        int[] eyeVerts;                 // coal eye vertices in the head mesh
        Vector3[] eyeCenterOf;          // the middle of the eye each one belongs to (mesh space)
        Vector3 eyeOut;                 // which way "out of the face" is in mesh space
        float eyeSize = 0.04f, bulge, shownBulge;
        bool ok, tried;
        public uint PlayerId;
        public bool IsLocal;
        int dentCount;

        public static BtmSnowmanMesh For(SnowmanAvatar a, uint id, bool local)
        {
            if (!a) return null;
            var m = a.GetComponent<BtmSnowmanMesh>();
            if (!m) m = a.gameObject.AddComponent<BtmSnowmanMesh>();
            m.PlayerId = id; m.IsLocal = local;
            return m;
        }

        bool Ready()
        {
            if (tried) return ok;
            tried = true;
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!smr.sharedMesh || !(smr.name.Contains("Body") || smr.name.Contains("Head"))) continue;
                if (!smr.sharedMesh.isReadable) { Debug.Log("[BeTheMonster] " + smr.sharedMesh.name + " isn't readable: no punch dents (run Build Game Scene again)."); continue; }
                var p = new Part { smr = smr, original = smr.sharedMesh };
                p.copy = Instantiate(p.original);
                p.copy.name = p.original.name + " (dented)";
                p.copy.MarkDynamic();
                p.baseV = p.original.vertices; p.v = (Vector3[])p.baseV.Clone();
                p.baseN = p.original.normals; p.n = (Vector3[])p.baseN.Clone();
                p.bind = p.original.bindposes;
                var w = p.original.boneWeights;
                p.bone = new int[p.baseV.Length];
                for (int i = 0; i < p.bone.Length && i < w.Length; i++) p.bone[i] = w[i].boneIndex0;
                smr.sharedMesh = p.copy;
                parts.Add(p);
                if (smr.name.Contains("Head")) headPart = p;
            }
            ok = parts.Count > 0;
            if (headPart != null) FindEyes(headPart);
            return ok;
        }

        void OnDestroy() => Restore(true);

        /// Puts the original meshes back (a new round), or just smooths every dent out.
        public void Restore(bool original = false)
        {
            foreach (var p in parts)
            {
                if (original) { if (p.smr) p.smr.sharedMesh = p.original; if (p.copy) Destroy(p.copy); continue; }
                System.Array.Copy(p.baseV, p.v, p.v.Length);
                System.Array.Copy(p.baseN, p.n, p.n.Length);
                p.dirty = true;
            }
            if (original) { parts.Clear(); headPart = null; tried = false; ok = false; }
            dentCount = 0;
            shownBulge = -1f;
        }

        // ================================================================== dents
        /// Caves the snow in around world point `at`, pushed in direction `push` (strength 0..1).
        public void Dent(Vector3 at, Vector3 push, float strength)
        {
            if (!Ready()) return;
            float size = PlayerSize.Current;
            strength = Mathf.Clamp01(strength);
            dentCount++;
            float radius = Mathf.Lerp(0.11f, 0.17f, strength) * size;
            float depth = Mathf.Lerp(0.035f, 0.07f, strength) * size * (dentCount > 2 ? 1.25f : 1f);
            foreach (var p in parts)
            {
                var bones = p.smr.bones;
                // the hit point and push in each bone's mesh (bind) space, worked out once per bone
                var local = new Dictionary<int, (Vector3 c, Vector3 d, float s)>();
                bool any = false;
                for (int i = 0; i < p.v.Length; i++)
                {
                    int b = p.bone[i];
                    if (!local.TryGetValue(b, out var lc))
                    {
                        if (b < 0 || b >= bones.Length || !bones[b]) { local[b] = (Vector3.zero, Vector3.zero, -1f); continue; }
                        var toMesh = (bones[b].localToWorldMatrix * p.bind[b]).inverse;
                        Vector3 c = toMesh.MultiplyPoint3x4(at);
                        Vector3 d = toMesh.MultiplyVector(push.sqrMagnitude > 1e-6f ? push.normalized : Vector3.forward);
                        float sc = toMesh.MultiplyVector(Vector3.right).magnitude; // world metres -> mesh units
                        lc = (c, d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.forward, sc);
                        local[b] = lc;
                    }
                    if (lc.s <= 0f) continue;
                    float r = radius * lc.s;
                    Vector3 off = p.v[i] - lc.c;
                    float dist = off.magnitude;
                    if (dist > r * 1.35f) continue;
                    any = true;
                    float t = dist / r;
                    // a bowl (cosine) with a small raised rim of packed snow just outside it
                    float bowl = t < 1f ? 0.5f + 0.5f * Mathf.Cos(t * Mathf.PI) : 0f;
                    float rim = t > 0.85f ? Mathf.Sin(Mathf.InverseLerp(0.85f, 1.35f, t) * Mathf.PI) * 0.18f : 0f;
                    float noise = 0.85f + 0.3f * Mathf.PerlinNoise(p.v[i].x * 40f + dentCount * 3.1f, p.v[i].y * 40f + p.v[i].z * 13f);
                    Vector3 inward = Vector3.Lerp(-p.n[i], lc.d, 0.5f).normalized;
                    p.v[i] += inward * depth * lc.s * (bowl * noise) - p.n[i] * (-rim * depth * lc.s);
                    // bend the shading into the hole: inside the crater the surface faces its middle
                    if (t < 1f)
                    {
                        Vector3 tangent = Vector3.ProjectOnPlane(-off, p.n[i]);
                        float slope = Mathf.Sin(t * Mathf.PI) * 0.9f;
                        p.n[i] = (p.n[i] + tangent.normalized * slope).normalized;
                    }
                }
                if (any) p.dirty = true;
            }
        }

        // ================================================================== eyes
        /// Finds the coal eyes: the two lumps of the M_Coal material nearest the EyeCenter helper bone.
        void FindEyes(Part p)
        {
            var mats = p.smr.sharedMaterials;
            int coal = -1;
            for (int i = 0; i < mats.Length; i++) if (mats[i] && mats[i].name.StartsWith("M_Coal")) coal = i;
            if (coal < 0 || coal >= p.original.subMeshCount) return;
            Transform eye = null, headBone = null;
            foreach (var t in GetComponentsInChildren<Transform>(true)) { if (t.name == "EyeCenter") eye = t; if (t.name == "Head" && !t.GetComponent<Renderer>()) headBone = t; }
            if (!eye || !headBone) return;
            int hb = System.Array.IndexOf(p.smr.bones, headBone);
            if (hb < 0) return;
            var toMesh = (headBone.localToWorldMatrix * p.bind[hb]).inverse;
            Vector3 ec = toMesh.MultiplyPoint3x4(eye.position);
            eyeOut = toMesh.MultiplyVector(eye.forward).normalized;

            // lumps = connected pieces of the coal sub-mesh
            var tris = p.original.GetTriangles(coal);
            var parent = new Dictionary<int, int>();
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
            foreach (var t in tris) if (!parent.ContainsKey(t)) parent[t] = t;
            for (int i = 0; i < tris.Length; i += 3) { Union(tris[i], tris[i + 1]); Union(tris[i + 1], tris[i + 2]); }
            // vertices at the same spot (UV seams) are the same lump
            var byPos = new Dictionary<Vector3Int, int>();
            foreach (var k in new List<int>(parent.Keys))
            {
                var key = Vector3Int.RoundToInt(p.baseV[k] * 2000f);
                if (byPos.TryGetValue(key, out var o)) Union(k, o); else byPos[key] = k;
            }
            var lumps = new Dictionary<int, List<int>>();
            foreach (var k in parent.Keys) { int r = Find(k); if (!lumps.TryGetValue(r, out var l)) lumps[r] = l = new List<int>(); l.Add(k); }
            var list = new List<(float d, List<int> verts, Vector3 c)>();
            foreach (var l in lumps.Values)
            {
                Vector3 c = Vector3.zero; foreach (var k in l) c += p.baseV[k]; c /= l.Count;
                list.Add(((c - ec).magnitude, l, c));
            }
            list.Sort((a, b) => a.d.CompareTo(b.d));
            if (list.Count < 2) return;
            var ev = new List<int>(); var ecs = new List<Vector3>();
            float maxD = list[1].d * 1.08f;
            float scale = 0f;
            foreach (var e in list)
            {
                if (e.d > maxD) break;
                foreach (var k in e.verts) { ev.Add(k); ecs.Add(e.c); scale = Mathf.Max(scale, (p.baseV[k] - e.c).magnitude); }
            }
            eyeVerts = ev.ToArray(); eyeCenterOf = ecs.ToArray();
            eyeSize = Mathf.Max(1e-4f, scale);
        }

        void LateUpdate()
        {
            if (!ok && tried) return;
            // eye bulge from the voice (only once the mesh copy exists; made on the first dent or the first word)
            float level = 0f;
            var vc = VoiceChat.Instance;
            if (vc)
            {
                if (IsLocal) level = vc.IsTalking ? vc.MicLevel : 0f;
                else level = vc.GetPlayerLevel(PlayerId);
            }
            float want = Mathf.Clamp01((level - 0.04f) * 2.2f);
            bulge = Mathf.MoveTowards(bulge, want, Time.deltaTime * (want > bulge ? 9f : 4f));
            if ((bulge > 0.01f || shownBulge > 0.01f) && Ready() && headPart != null && eyeVerts != null && Mathf.Abs(bulge - shownBulge) > 0.02f)
            {
                shownBulge = bulge;
                var p = headPart;
                float swell = 1f + bulge * 1.3f, pop = bulge * eyeSize * 1.6f;
                for (int i = 0; i < eyeVerts.Length; i++)
                {
                    int k = eyeVerts[i];
                    Vector3 c = eyeCenterOf[i];
                    p.v[k] = c + (p.baseV[k] - c) * swell + eyeOut * pop;
                }
                p.dirty = true;
            }
            foreach (var p in parts)
            {
                if (!p.dirty || !p.copy) continue;
                p.dirty = false;
                p.copy.vertices = p.v;
                p.copy.normals = p.n;
            }
        }
    }
}
