// Snowman Imprection - monster hit reactions and wound holes
// When a weapon (the pickaxe) hits a monster, every headset plays a flinch on top of whatever animation is
// running and puts a small wound hole where the blow landed. The hole sticks to the bone under it, so it moves
// with the body. Bloody holes for the Broodpincer spider, dark slushy holes for the Slushcrawler zombie.
//
// The flinch is made in code, not a clip: the struck part snaps away from the blow and wobbles back, the body
// jolts, and the whole rig twitches for a moment. That way it works during any clip (crawling, skittering,
// striking) without stopping the AI's animation, and it's aimed: hit it from the left and it recoils right.
//
// Weapons use TestSweep() to find where they touched the skin, then MonsterHealth.Damage() and SendHit().

using System.Collections.Generic;
using SnowmanImprection.Net;
using UnityEngine;

namespace SnowmanImprection.Monsters
{
    [RequireComponent(typeof(NetEntity))]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)] // after the animation, before weapons test against the pose
    public class MonsterHitReaction : MonoBehaviour, INetEntityEvents
    {
        public enum WoundStyle { DarkHole, BloodyHole }

        [Header("Wounds")]
        [Tooltip("DarkHole = dark slushy hole (zombie). BloodyHole = hole with blood and drips (spider).")]
        public WoundStyle wounds = WoundStyle.DarkHole;
        [Tooltip("Width of a wound hole in metres.")]
        public float woundSize = 0.07f;
        [Tooltip("Oldest holes disappear past this many.")]
        [Min(1)] public int maxWounds = 30;

        [Header("Flinch")]
        [Tooltip("How far (degrees) the struck body part snaps away from the blow.")]
        public float flinchAngle = 24f;
        [Tooltip("How far (degrees) the whole body jolts.")]
        public float bodyAngle = 8f;
        [Tooltip("How far (metres) the body is shoved along the blow.")]
        public float shove = 0.06f;
        [Tooltip("Random shudder of every bone right after the hit (degrees).")]
        public float twitchAngle = 5f;
        [Tooltip("Seconds until the flinch has settled.")]
        public float flinchTime = 0.65f;

        public struct SurfaceHit
        {
            public Vector3 point, normal;
            public Transform bone;
            public int sample;   // which of the weapon's points touched
        }

        static readonly List<MonsterHitReaction> all = new();
        public static IReadOnlyList<MonsterHitReaction> All => all;

        const byte EvHit = 22;

        NetEntity net;
        MonsterHealth health;
        Transform[] rig;                 // every transform under the monster, same order on every headset
        SkinnedMeshRenderer[] skins;
        Transform body;
        Transform[] skinBones;           // the bones that bend the skin (for the shudder)
        readonly BoneOffsets offsets = new();

        public MonsterHealth Health => health;
        public bool CanBeHit => isActiveAndEnabled && !(health && health.IsDead);

        void Awake()
        {
            net = GetComponent<NetEntity>();
            health = GetComponent<MonsterHealth>();
            rig = GetComponentsInChildren<Transform>(true);
            skins = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            body = FindBody();
            var set = new HashSet<Transform>();
            foreach (var s in skins) if (s && s.bones != null) foreach (var b in s.bones) if (b && b != body) set.Add(b);
            skinBones = new Transform[set.Count]; set.CopyTo(skinBones);
            System.Array.Sort(skinBones, (a, b) => System.Array.IndexOf(rig, a).CompareTo(System.Array.IndexOf(rig, b)));
            baked = new Baked[skins.Length];
        }

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        Transform FindBody()
        {
            foreach (var n in new[] { "Hips", "Body", "Spine", "Pelvis" })
                foreach (var t in rig) if (t.name == n || t.name.EndsWith(":" + n)) return t;
            foreach (var s in skins) if (s && s.rootBone) return s.rootBone;
            return null;
        }

        // ======================= hit testing (weapon's headset) =======================

        struct Baked { public Mesh mesh; public Vector3[] v, n; public int frame; public int matrixMode; public BoneWeight[] weights; }
        Baked[] baked;

        Matrix4x4 SkinMatrix(SkinnedMeshRenderer s, int mode) =>
            mode == 1 ? s.transform.localToWorldMatrix : Matrix4x4.TRS(s.transform.position, s.transform.rotation, Vector3.one);

        void Bake(int i)
        {
            var s = skins[i];
            ref var b = ref baked[i];
            if (b.frame == Time.frameCount && b.mesh) return;
            if (!b.mesh) { b.mesh = new Mesh { name = "Hit test" }; b.mesh.MarkDynamic(); }
            s.BakeMesh(b.mesh, true);
            b.v = b.mesh.vertices; b.n = b.mesh.normals;
            b.frame = Time.frameCount;
            if (b.matrixMode == 0)
            {   // which way round does BakeMesh treat the renderer's scale? Pick the one that lands on the renderer's bounds.
                b.matrixMode = Fit(s, 2) <= Fit(s, 1) ? 2 : 1;
                var src = s.sharedMesh;
                if (src && src.isReadable) b.weights = src.boneWeights;
            }
        }

        float Fit(SkinnedMeshRenderer s, int mode)
        {
            var m = SkinMatrix(s, mode);
            var v = baked[System.Array.IndexOf(skins, s)].v;
            if (v == null || v.Length == 0) return float.MaxValue;
            var bb = new Bounds(m.MultiplyPoint3x4(v[0]), Vector3.zero);
            for (int k = 1; k < v.Length; k += 7) bb.Encapsulate(m.MultiplyPoint3x4(v[k]));
            var r = s.bounds;
            return (bb.size - r.size).magnitude + (bb.center - r.center).magnitude;
        }

        /// Did any of the weapon's points, moving from `from[k]` to `to[k]` this frame, touch the skin?
        /// `depth` = how far outside the surface still counts as touching. `reach` = how far a point may be
        /// from the nearest skin vertex (big flat faces have few vertices).
        public bool TestSweep(Vector3[] from, Vector3[] to, float depth, float reach, out SurfaceHit hit)
        {
            hit = default;
            if (!CanBeHit || skins.Length == 0) return false;
            var sweep = new Bounds(to[0], Vector3.zero);
            for (int k = 0; k < to.Length; k++) { sweep.Encapsulate(from[k]); sweep.Encapsulate(to[k]); }
            sweep.Expand(reach * 2f);

            float best = reach; bool found = false; int bestSkin = -1, bestVert = -1, bestSample = 0; Vector3 bestC = default;
            for (int i = 0; i < skins.Length; i++)
            {
                var s = skins[i];
                if (!s || !s.enabled || !s.gameObject.activeInHierarchy || !s.sharedMesh) continue;
                if (!s.bounds.Intersects(sweep)) continue;
                Bake(i);
                var m = SkinMatrix(s, baked[i].matrixMode);
                var v = baked[i].v;
                for (int j = 0; j < v.Length; j++)
                {
                    Vector3 w = m.MultiplyPoint3x4(v[j]);
                    if (!sweep.Contains(w)) continue;
                    for (int k = 0; k < to.Length; k++)
                    {
                        Vector3 c = ClosestOnSegment(from[k], to[k], w);
                        float d = (c - w).sqrMagnitude;
                        if (d < best * best) { best = Mathf.Sqrt(d); found = true; bestSkin = i; bestVert = j; bestSample = k; bestC = c; }
                    }
                }
            }
            if (!found) return false;

            var sk = skins[bestSkin];
            var mm = SkinMatrix(sk, baked[bestSkin].matrixMode);
            Vector3 wv = mm.MultiplyPoint3x4(baked[bestSkin].v[bestVert]);
            Vector3 n = baked[bestSkin].n != null && baked[bestSkin].n.Length > bestVert
                ? mm.MultiplyVector(baked[bestSkin].n[bestVert]).normalized
                : (bestC - (body ? body.position : transform.position)).normalized;
            if (n.sqrMagnitude < 0.5f) n = Vector3.up;
            float outside = Vector3.Dot(bestC - wv, n);
            if (outside > depth) return false; // went past it, not into it

            hit.point = bestC - n * outside; // onto the skin
            hit.normal = n;
            hit.bone = BoneOf(sk, bestSkin, bestVert, hit.point);
            hit.sample = bestSample;
            return true;
        }

        static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 ab = b - a; float l = ab.sqrMagnitude;
            if (l < 1e-8f) return a;
            return a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / l);
        }

        Transform BoneOf(SkinnedMeshRenderer s, int skin, int vert, Vector3 p)
        {
            var bones = s.bones;
            var wts = baked[skin].weights;
            if (wts != null && vert < wts.Length && bones != null)
            {
                var bw = wts[vert];
                int idx = bw.boneIndex0; float w = bw.weight0;
                if (bw.weight1 > w) { idx = bw.boneIndex1; w = bw.weight1; }
                if (bw.weight2 > w) { idx = bw.boneIndex2; w = bw.weight2; }
                if (bw.weight3 > w) { idx = bw.boneIndex3; }
                if (idx >= 0 && idx < bones.Length && bones[idx]) return bones[idx];
            }
            // no weights to read: the nearest bone
            Transform best = s.rootBone ? s.rootBone : transform; float bd = float.MaxValue;
            if (bones != null) foreach (var b in bones)
            {
                if (!b) continue;
                float d = (b.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = b; }
            }
            return best;
        }

        // ======================= network =======================

        /// Tell every headset (including this one) that a blow landed: they flinch and get a hole.
        public void SendHit(SurfaceHit hit, Vector3 swingDirection, float strength = 1f)
        {
            int bi = System.Array.IndexOf(rig, hit.bone);
            if (bi < 0) bi = System.Array.IndexOf(rig, body ? body : transform);
            if (bi < 0) bi = 0;
            Transform b = rig[bi];
            Vector3 lp = b.InverseTransformPoint(hit.point);
            Vector3 ln = b.InverseTransformDirection(hit.normal);
            byte seed = (byte)Random.Range(0, 256);
            net.SendEventToAll(EvHit, w =>
            {
                w.U16((ushort)bi); w.Vec3(lp); w.Vec3(ln); w.Vec3(swingDirection.normalized);
                w.U8((byte)Mathf.Clamp(Mathf.RoundToInt(strength * 100f), 0, 255)); w.U8(seed);
            });
        }

        public void OnNetEvent(uint fromPeer, byte eventId, NetReader r)
        {
            if (eventId != EvHit) return;
            int bi = r.U16(); Vector3 lp = r.Vec3(); Vector3 ln = r.Vec3(); Vector3 dir = r.Vec3();
            float strength = r.U8() / 100f; byte seed = r.U8();
            if (bi >= rig.Length || !rig[bi]) return;
            Transform b = rig[bi];
            Flinch(b, b.TransformPoint(lp), dir, strength);
            AddWound(b, lp, ln.normalized, seed);
        }

        // ======================= flinch (every headset) =======================

        struct Hit { public Transform bone; public Vector3 localPoint; public Vector3 dir; public float t0, strength; public int seed; }
        readonly List<Hit> hits = new();

        /// Play a flinch: `point` is where it was struck, `dir` the way the blow was moving.
        public void Flinch(Transform bone, Vector3 point, Vector3 dir, float strength = 1f)
        {
            if (!bone) bone = body ? body : transform;
            if (hits.Count >= 4) hits.RemoveAt(0);
            hits.Add(new Hit { bone = bone, localPoint = bone.InverseTransformPoint(point), dir = dir.normalized, t0 = Time.time, strength = Mathf.Clamp(strength, 0.3f, 1.5f), seed = Random.Range(0, 1000) });
        }

        /// 0 -> snaps to 1 in 0.06 s -> wobbles back to 0.
        static float Envelope(float t, float length)
        {
            const float attack = 0.06f;
            if (t < 0f || t > length) return 0f;
            if (t < attack) { float u = t / attack; return u * u * (3f - 2f * u); }
            float k = 4.6f / Mathf.Max(0.1f, length - attack); // ~1% left at the end
            float s = t - attack;
            return Mathf.Exp(-k * s) * Mathf.Cos(s * 15f);
        }

        void LateUpdate()
        {
            offsets.BeginFrame();
            float now = Time.time;
            for (int i = hits.Count - 1; i >= 0; i--) if (now - hits[i].t0 > flinchTime || !hits[i].bone) hits.RemoveAt(i);
            if (hits.Count == 0) { offsets.EndFrame(); return; }

            foreach (var h in hits)
            {
                float age = now - h.t0;
                float e = Envelope(age, flinchTime) * h.strength;
                Vector3 p = h.bone.TransformPoint(h.localPoint);

                // the struck part and two parents above it swing away from the blow
                Transform t = h.bone; float a = flinchAngle;
                for (int level = 0; level < 3 && t && t != transform && t != body; level++, a *= 0.55f)
                {
                    Vector3 axis = Vector3.Cross(p - t.position, h.dir);
                    if (axis.sqrMagnitude > 1e-6f)
                    {
                        offsets.Touch(t);
                        t.rotation = Quaternion.AngleAxis(a * e, axis.normalized) * t.rotation;
                    }
                    t = t.parent;
                }

                // the whole body jolts and is shoved along the blow
                if (body)
                {
                    offsets.Touch(body);
                    Vector3 axis = Vector3.Cross(p - body.position, h.dir);
                    if (axis.sqrMagnitude < 1e-6f) axis = Vector3.Cross(Vector3.up, h.dir);
                    if (axis.sqrMagnitude > 1e-6f) body.rotation = Quaternion.AngleAxis(bodyAngle * e, axis.normalized) * body.rotation;
                    body.position += h.dir * (shove * Mathf.Max(0f, e));
                }

                // a quick shudder through every bone (legs, arms, jaw)
                float tw = twitchAngle * h.strength * Mathf.Clamp01(1f - age / (flinchTime * 0.6f));
                if (tw > 0.01f)
                    for (int i = 0; i < skinBones.Length; i++)
                    {
                        var bt = skinBones[i];
                        if (!bt) continue;
                        float n1 = Mathf.PerlinNoise(h.seed + i * 1.7f, age * 22f) - 0.5f;
                        float n2 = Mathf.PerlinNoise(h.seed + i * 3.1f + 40f, age * 22f) - 0.5f;
                        offsets.Touch(bt);
                        bt.localRotation *= Quaternion.Euler(n1 * 2f * tw, 0f, n2 * 2f * tw);
                    }
            }
            offsets.EndFrame();
        }

        // ======================= wounds (every headset) =======================

        readonly Queue<GameObject> woundObjects = new();

        void AddWound(Transform bone, Vector3 localPoint, Vector3 localNormal, byte seed)
        {
            var go = new GameObject("Wound");
            go.layer = bone.gameObject.layer;
            var t = go.transform;
            t.SetParent(bone, false);
            Vector3 n = bone.TransformDirection(localNormal).normalized;
            Vector3 p = bone.TransformPoint(localPoint) + n * 0.004f; // just above the skin
            // texture "down" = world down, so blood drips run downwards
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, n);
            if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(bone.forward, n);
            var rnd = new System.Random(seed);
            float spin = wounds == WoundStyle.BloodyHole ? (float)(rnd.NextDouble() * 30.0 - 15.0) : (float)(rnd.NextDouble() * 360.0);
            t.SetPositionAndRotation(p, Quaternion.AngleAxis(spin, n) * Quaternion.LookRotation(-n, up));
            float scale = Mathf.Max(1e-4f, (Mathf.Abs(bone.lossyScale.x) + Mathf.Abs(bone.lossyScale.y) + Mathf.Abs(bone.lossyScale.z)) / 3f);
            float size = woundSize * (0.8f + (float)rnd.NextDouble() * 0.45f);
            if (wounds == WoundStyle.BloodyHole) size *= 1.5f; // the texture has room for the blood around the hole
            t.localScale = Vector3.one * (size / scale);

            go.AddComponent<MeshFilter>().sharedMesh = WoundArt.Quad;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = WoundArt.Material(wounds, seed);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            woundObjects.Enqueue(go);
            while (woundObjects.Count > maxWounds) { var old = woundObjects.Dequeue(); if (old) Destroy(old); }
        }

        void OnDestroy()
        {
            if (baked != null) foreach (var b in baked) if (b.mesh) Destroy(b.mesh);
        }
    }

    /// Procedural offsets on top of the animation, undone before the next frame if the animation didn't
    /// overwrite them (so they never pile up).
    internal class BoneOffsets
    {
        struct Entry { public Transform t; public Quaternion baseR, wroteR; public Vector3 baseP, wroteP; }
        readonly List<Entry> list = new();
        readonly HashSet<Transform> touched = new();

        public void BeginFrame()
        {
            foreach (var e in list)
                if (e.t && e.t.localRotation == e.wroteR && e.t.localPosition == e.wroteP)
                { e.t.localRotation = e.baseR; e.t.localPosition = e.baseP; }
            list.Clear(); touched.Clear();
        }

        public void Touch(Transform t)
        {
            if (!t || !touched.Add(t)) return;
            list.Add(new Entry { t = t, baseR = t.localRotation, baseP = t.localPosition });
        }

        public void EndFrame()
        {
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                if (!e.t) continue;
                e.wroteR = e.t.localRotation; e.wroteP = e.t.localPosition;
                list[i] = e;
            }
        }
    }

    /// The wound textures and materials, drawn in code (no image files).
    internal static class WoundArt
    {
        const int Variants = 4, Size = 96;
        static Mesh quad;
        static readonly Material[,] mats = new Material[2, Variants];

        public static Mesh Quad
        {
            get
            {
                if (quad) return quad;
                quad = new Mesh { name = "Wound quad" };
                quad.vertices = new[] { new Vector3(-.5f, -.5f, 0), new Vector3(.5f, -.5f, 0), new Vector3(-.5f, .5f, 0), new Vector3(.5f, .5f, 0) };
                quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
                quad.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
                quad.tangents = new[] { new Vector4(1, 0, 0, -1), new Vector4(1, 0, 0, -1), new Vector4(1, 0, 0, -1), new Vector4(1, 0, 0, -1) };
                quad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
                quad.RecalculateBounds();
                return quad;
            }
        }

        public static Material Material(MonsterHitReaction.WoundStyle style, int seed)
        {
            int s = (int)style, v = seed % Variants;
            if (mats[s, v]) return mats[s, v];
            var sh = Shader.Find("SnowmanImprection/Wound");
            if (!sh || !sh.isSupported) sh = Shader.Find("Sprites/Default");
            if (!sh || !sh.isSupported) sh = Shader.Find("Universal Render Pipeline/Unlit");
            var m = new Material(sh) { name = style + " wound " + v };
            m.mainTexture = style == MonsterHitReaction.WoundStyle.BloodyHole ? Blood(v) : DarkHole(v);
            if (m.HasProperty("_Shine")) m.SetFloat("_Shine", style == MonsterHitReaction.WoundStyle.BloodyHole ? 0.25f : 0.5f);
            if (m.HasProperty("_SpecColor")) m.SetColor("_SpecColor", style == MonsterHitReaction.WoundStyle.BloodyHole ? new Color(0.7f, 0.55f, 0.55f) : new Color(0.25f, 0.28f, 0.32f));
            m.renderQueue = 2460; // after the monster, before see-through things
            mats[s, v] = m;
            return m;
        }

        // rough edge: radius wobbles around the circle
        static void Wobble(System.Random r, out float[] ph)
        {
            ph = new float[6];
            for (int i = 0; i < ph.Length; i++) ph[i] = (float)(r.NextDouble() * Mathf.PI * 2);
        }
        static float Edge(float ang, float[] ph, float amount) =>
            1f + amount * (0.5f * Mathf.Sin(ang * 3 + ph[0]) + 0.3f * Mathf.Sin(ang * 5 + ph[1]) + 0.2f * Mathf.Sin(ang * 9 + ph[2]));

        static Texture2D NewTex(string name)
        {
            var t = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, anisoLevel = 2 };
            return t;
        }

        /// Spider: a ragged black puncture, glossy red blood round it and one or two drips running down.
        static Texture2D Blood(int variant)
        {
            var r = new System.Random(1000 + variant);
            Wobble(r, out var ph); Wobble(r, out var ph2);
            int drips = 1 + r.Next(2);
            var dx = new float[drips]; var dl = new float[drips]; var dw = new float[drips];
            for (int i = 0; i < drips; i++) { dx[i] = (float)(r.NextDouble() * 0.16 - 0.08); dl[i] = 0.22f + (float)r.NextDouble() * 0.2f; dw[i] = 0.025f + (float)r.NextDouble() * 0.015f; }
            var specks = new Vector3[5];
            for (int i = 0; i < specks.Length; i++)
            {
                float a = (float)(r.NextDouble() * Mathf.PI * 2), d = 0.26f + (float)r.NextDouble() * 0.12f;
                specks[i] = new Vector3(Mathf.Cos(a) * d, Mathf.Sin(a) * d, 0.012f + (float)r.NextDouble() * 0.018f);
            }
            var px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size - 0.5f, v = (y + 0.5f) / Size - 0.5f;
                    float d = Mathf.Sqrt(u * u + v * v), ang = Mathf.Atan2(v, u);
                    float hole = 0.085f * Edge(ang, ph, 0.25f);
                    float pool = 0.2f * Edge(ang, ph2, 0.3f);
                    // blood amount 0..1
                    float b = 1f - Mathf.Clamp01((d - pool) / 0.025f);
                    for (int i = 0; i < drips; i++)
                    {   // drip: a streak down from the wound, thinning, with a bead at the end
                        float along = -v; // texture down
                        if (along > 0f && along < dl[i])
                        {
                            float w = dw[i] * (1f - 0.5f * along / dl[i]);
                            b = Mathf.Max(b, 1f - Mathf.Clamp01((Mathf.Abs(u - dx[i]) - w) / 0.012f));
                        }
                        float bead = Mathf.Sqrt((u - dx[i]) * (u - dx[i]) + (v + dl[i]) * (v + dl[i]));
                        b = Mathf.Max(b, 1f - Mathf.Clamp01((bead - dw[i] * 1.3f) / 0.01f));
                    }
                    foreach (var s in specks)
                    {
                        float sd = Mathf.Sqrt((u - s.x) * (u - s.x) + (v - s.y) * (v - s.y));
                        b = Mathf.Max(b, 1f - Mathf.Clamp01((sd - s.z) / 0.008f));
                    }
                    float h = 1f - Mathf.Clamp01((d - hole) / 0.02f); // 1 inside the hole
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(d - hole * 1.25f) / 0.03f); // darker, clotted rim
                    Color blood = Color.Lerp(new Color(0.55f, 0.02f, 0.03f), new Color(0.32f, 0.0f, 0.01f), ring * 0.8f + 0.2f * Mathf.PerlinNoise(x * 0.25f + variant * 7, y * 0.25f));
                    Color c = Color.Lerp(blood, new Color(0.04f, 0.0f, 0.0f), h);
                    c.a = Mathf.Max(b * 0.96f, h);
                    px[y * Size + x] = c;
                }
            var t = NewTex("Blood wound " + variant);
            t.SetPixels32(px); t.Apply(true, true);
            return t;
        }

        /// Zombie: a dark punched-in hole in the slushy snow, with a grey wet rim and a few cracks.
        static Texture2D DarkHole(int variant)
        {
            var r = new System.Random(2000 + variant);
            Wobble(r, out var ph); Wobble(r, out var ph2);
            int cracks = 3 + r.Next(3);
            var ca = new float[cracks]; var cl = new float[cracks];
            for (int i = 0; i < cracks; i++) { ca[i] = (float)(r.NextDouble() * Mathf.PI * 2); cl[i] = 0.28f + (float)r.NextDouble() * 0.16f; }
            var px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size - 0.5f, v = (y + 0.5f) / Size - 0.5f;
                    float d = Mathf.Sqrt(u * u + v * v), ang = Mathf.Atan2(v, u);
                    float hole = 0.13f * Edge(ang, ph, 0.3f);
                    float rim = 0.27f * Edge(ang, ph2, 0.25f);
                    float h = 1f - Mathf.Clamp01((d - hole) / 0.025f);
                    float g = 1f - Mathf.Clamp01((d - hole) / Mathf.Max(0.01f, rim - hole)); // soft darkening round it
                    float crack = 0f;
                    for (int i = 0; i < cracks; i++)
                    {
                        float da = Mathf.DeltaAngle(ang * Mathf.Rad2Deg, ca[i] * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                        float off = Mathf.Abs(Mathf.Sin(da)) * d; // distance from the crack line
                        if (Mathf.Abs(da) < 1.2f && d < cl[i]) crack = Mathf.Max(crack, (1f - Mathf.Clamp01(off / 0.006f)) * (1f - d / cl[i]));
                    }
                    Color c = Color.Lerp(new Color(0.22f, 0.25f, 0.3f), new Color(0.03f, 0.035f, 0.05f), Mathf.Max(h, crack * 0.8f));
                    c.a = Mathf.Max(h, Mathf.Max(g * g * 0.85f, crack * 0.9f));
                    px[y * Size + x] = c;
                }
            var t = NewTex("Dark wound " + variant);
            t.SetPixels32(px); t.Apply(true, true);
            return t;
        }
    }
}
