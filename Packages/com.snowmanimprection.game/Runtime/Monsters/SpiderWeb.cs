// Snowman Imprection - spider webs
// A round web made of thin silk strands (spokes + a sagging spiral), drawn from both sides.
//   * Decorative webs in the mines corners are made by Build Game Scene with the same mesh (no script needed).
//   * Sticky webs are spun by the Broodpincer (BroodpincerWebSpinner): touch one with your body, head or a
//     mitten and you are slowed (WebSlow) for as long as you touch it and a moment after.
// The mesh lies in the local XZ plane with radius 1 (its normal is local +Y), so scale it by the radius.

using System.Collections.Generic;
using SnowmanImprection.Combat;
using SnowmanImprection.Locomotion;
using UnityEngine;

namespace SnowmanImprection.Monsters
{
    public class SpiderWeb : MonoBehaviour
    {
        [Tooltip("Slows the local player who touches it.")]
        public bool sticky = true;
        [Tooltip("Web radius in metres (its world size).")]
        [Min(0.2f)] public float radius = 3f;
        [Tooltip("You count as touching when you're this close to the web's surface (metres).")]
        [Min(0.05f)] public float touchThickness = 0.7f;
        [Tooltip("Top speed while stuck (m/s, before player size).")]
        [Min(0.1f)] public float slowSpeed = 1.1f;
        [Tooltip("Seconds you stay slowed after you stop touching it.")]
        [Min(0f)] public float slowAfter = 0.8f;
        [Tooltip("Seconds before it falls apart (0 = never).")]
        [Min(0f)] public float lifetime = 0f;
        [Min(0.01f)] public float growSeconds = 0.5f;

        public static readonly List<SpiderWeb> All = new();

        float born;
        public float Age => Time.time - born;
        ArmLocomotion loco;
        GorillaLocomotion.Player gorilla;

        void OnEnable() { All.Add(this); born = Time.time; }
        void OnDisable() { All.Remove(this); }

        /// Makes a web at 'point' lying on a surface with this normal (floor = up).
        public static SpiderWeb Spawn(Vector3 point, Vector3 normal, float radius, Material material, float lifetime, int seed)
        {
            var go = new GameObject("Spider Web");
            go.transform.position = point + normal.normalized * 0.04f;
            var tangent = Vector3.ProjectOnPlane(Quaternion.Euler(0, seed * 37 % 360, 0) * Vector3.forward, normal);
            if (tangent.sqrMagnitude < 0.001f) tangent = Vector3.ProjectOnPlane(Vector3.right, normal);
            go.transform.rotation = Quaternion.LookRotation(tangent, normal);
            go.transform.localScale = Vector3.one * radius;
            go.AddComponent<MeshFilter>().sharedMesh = SharedMesh(seed % 3);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material ? material : FallbackMaterial();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var web = go.AddComponent<SpiderWeb>();
            web.radius = radius;
            web.lifetime = lifetime;
            return web;
        }

        void Update()
        {
            float age = Time.time - born;
            // grow in, and shrivel away at the end of its life
            float k = Mathf.Clamp01(age / growSeconds);
            if (lifetime > 0f) k = Mathf.Min(k, Mathf.Clamp01((lifetime - age) / 1.5f));
            transform.localScale = Vector3.one * radius * Mathf.SmoothStep(0f, 1f, k);
            if (lifetime > 0f && age >= lifetime) { Destroy(gameObject); return; }
            if (sticky && k > 0.6f && Touching()) WebSlow.Apply(slowAfter, slowSpeed);
        }

        bool Touching()
        {
            if (!loco) loco = FindObjectOfType<ArmLocomotion>();
            if (!loco) return false;
            if (!gorilla) gorilla = loco.GetComponent<GorillaLocomotion.Player>();
            float s = Player.PlayerSize.Current > 0f ? Player.PlayerSize.Current : 1f;
            if (gorilla && gorilla.bodyCollider && Near(gorilla.bodyCollider.transform.TransformPoint(gorilla.bodyCollider.center), s)) return true;
            if (loco.head && Near(loco.head.position, s)) return true;
            if (loco.leftHandVisual && Near(loco.leftHandVisual.position, s)) return true;
            if (loco.rightHandVisual && Near(loco.rightHandVisual.position, s)) return true;
            // feet: the rig's floor point
            return Near(loco.transform.position + Vector3.up * 0.1f, s);
        }

        bool Near(Vector3 p, float playerScale)
        {
            var n = transform.up;
            var d = p - transform.position;
            float h = Vector3.Dot(d, n);
            if (Mathf.Abs(h) > touchThickness * playerScale) return false;
            return (d - n * h).magnitude <= radius;
        }

        // ------------------------------------------------------------------ the mesh
        static readonly Mesh[] shared = new Mesh[3];
        static Material fallback;

        public static Mesh SharedMesh(int variant)
        {
            variant = Mathf.Abs(variant) % shared.Length;
            if (!shared[variant]) shared[variant] = BuildMesh(11 + variant * 2, 7 + variant, 0.012f, 17 + variant * 101);
            return shared[variant];
        }

        static Material FallbackMaterial()
        {
            if (fallback) return fallback;
            Shader sh = null;
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (!sh) sh = Shader.Find("Unlit/Color");
            fallback = new Material(sh) { name = "SpiderWeb_Fallback", color = new Color(0.78f, 0.8f, 0.82f) };
            return fallback;
        }

        /// A web of radius 1 in the XZ plane: 'spokes' strands out from the middle, 'rings' turns of sagging
        /// spiral between them, each strand 'width' wide (in radius units). Both sides are drawn.
        public static Mesh BuildMesh(int spokes, int rings, float width, int seed)
        {
            var rnd = new System.Random(seed);
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            // spoke angles and lengths, a little uneven like a real web
            var ang = new float[spokes];
            var len = new float[spokes];
            for (int i = 0; i < spokes; i++)
            {
                ang[i] = (i + R(-0.25f, 0.25f)) / spokes * Mathf.PI * 2f;
                len[i] = R(0.82f, 1f);
            }
            Vector3 Spoke(int i, float r) { i = (i % spokes + spokes) % spokes; return new Vector3(Mathf.Cos(ang[i]), 0f, Mathf.Sin(ang[i])) * r * len[i]; }

            void Strand(Vector3 a, Vector3 b, float w)
            {
                var dir = b - a; if (dir.sqrMagnitude < 1e-8f) return;
                var side = Vector3.Cross(Vector3.up, dir.normalized) * (w * 0.5f);
                int o = verts.Count;
                verts.Add(a - side); verts.Add(a + side); verts.Add(b + side); verts.Add(b - side);
                uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(0, 1));
                tris.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 });  // top
                tris.AddRange(new[] { o, o + 2, o + 1, o, o + 3, o + 2 });  // underside
            }

            for (int i = 0; i < spokes; i++) Strand(Spoke(i, 0.04f), Spoke(i, 1f), width * 1.3f);
            // the spiral: from ring to ring between neighbouring spokes, each span sagging towards the middle
            for (int ring = 0; ring < rings; ring++)
            {
                for (int i = 0; i < spokes; i++)
                {
                    float t0 = (ring + (float)i / spokes) / rings, t1 = (ring + (float)(i + 1) / spokes) / rings;
                    float r0 = Mathf.Lerp(0.12f, 0.95f, t0), r1 = Mathf.Lerp(0.12f, 0.95f, t1);
                    var a = Spoke(i, r0); var b = Spoke(i + 1, r1);
                    var mid = (a + b) * 0.5f * R(0.86f, 0.94f); // sag
                    Strand(a, mid, width); Strand(mid, b, width);
                }
            }
            // a few broken, dangling strands
            for (int i = 0; i < spokes / 3; i++)
            {
                var a = Spoke(rnd.Next(spokes), R(0.3f, 0.9f));
                Strand(a, a * R(1.05f, 1.25f) + new Vector3(R(-0.1f, 0.1f), 0f, R(-0.1f, 0.1f)), width * 0.8f);
            }

            var m = new Mesh { name = "SpiderWeb_" + spokes + "x" + rings };
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            var normals = new Vector3[verts.Count];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
            m.normals = normals;
            m.RecalculateBounds();
            return m;
        }
    }
}
