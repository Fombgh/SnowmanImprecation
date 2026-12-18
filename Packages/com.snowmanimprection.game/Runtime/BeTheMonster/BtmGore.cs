// Snowman Imprection - Be the Monster: gore (blood, torn-off pieces, stains)
// Everything is pooled (made once, reused), so a bloody round creates nothing while it plays:
//   * blood sprays (fast droplets that fall and splash), mist, and fountains that keep pumping from a
//     stump or a neck for a couple of seconds and follow it as it moves
//   * gibs: the torn-off arm (snow stick with a red, ragged end), the head (with its carrot nose and a red
//     neck), torso halves and small chunks of red snow, all with physics and short blood trails
//   * splats: pools that spread under a victim, splashes on the walls and floor around a kill (raycasts),
//     and stains stuck to anyone standing close (survivors and the monster), which stay on them for the
//     rest of the round
// BtmFx calls in here for finishers; BtmSnowmanDamage uses the stains and stumps.

using System.Collections.Generic;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public static class BtmGore
    {
        static Transform root;
        static ParticleSystem[] spray, mist, fountain, chunks;
        static int nSpray, nMist, nFountain, nChunks;
        static Gib[] gibs;
        static int nGib;
        static Splat[] splats;
        static int nSplat;
        static readonly List<GameObject> stains = new();
        static Material particleMat, mistMat, trailMat, decalMat, snowMat, bloodMat, fleshMat, carrotMat, darkMat;
        static Mesh quad;
        static MaterialPropertyBlock mpb;
        static readonly Dictionary<ParticleSystem, Transform> follow = new();
        static readonly Dictionary<ParticleSystem, float> followUntil = new();
        static int worldMask;

        public static readonly Color Blood = new Color(0.42f, 0.01f, 0.02f);
        public static readonly Color BloodBright = new Color(0.62f, 0.03f, 0.04f);

        class Gib { public GameObject go; public Rigidbody rb; public Transform[] parts; public TrailRenderer trail; public float until, life; public Vector3 baseScale; }
        class Splat { public GameObject go; public Renderer r; public float born, grow, life; public Vector3 full; }

        // ================================================================== setup
        static void Ensure()
        {
            if (root) return;
            root = new GameObject("Be the Monster Gore").transform;
            worldMask = ~((1 << 2) | (1 << Mathf.Max(0, LayerMask.NameToLayer("Player"))) | LayerBit("PlayerBody"));
            mpb = new MaterialPropertyBlock();

            particleMat = BtmUi.Particle("Btm_Blood_Particles", 0.9f, 0.8f);
            mistMat = BtmUi.Particle("Btm_Blood_Mist", 0f);
            trailMat = BtmUi.Particle("Btm_Blood_Trail", 0.7f, 0.5f, true);
            var tex = SplatTexture(128, 1234);

            var dsh = Shader.Find("Sprites/Default");
            decalMat = new Material(dsh) { name = "Btm_Blood_Decal", mainTexture = tex, renderQueue = 2460 };

            snowMat = Lit(new Color(0.93f, 0.95f, 1f), 0.25f);
            bloodMat = Lit(Blood, 0.85f);
            fleshMat = Lit(new Color(0.55f, 0.08f, 0.09f), 0.6f);
            carrotMat = Lit(new Color(1f, 0.45f, 0.08f), 0.3f);
            darkMat = Lit(new Color(0.08f, 0.05f, 0.05f), 0.2f);

            quad = MakeQuad();
            spray = Pool(8, "Blood Spray", BloodBright, 0.9f, 7f, 0.07f, 60, 1.6f, true);
            mist = Pool(4, "Blood Mist", new Color(0.45f, 0.02f, 0.03f, 0.55f), 1.2f, 1.6f, 0.5f, 18, 0.05f, false);
            chunks = Pool(4, "Gore Chunks", new Color(0.5f, 0.05f, 0.06f), 1.6f, 6f, 0.09f, 26, 2f, true);
            fountain = Pool(4, "Blood Fountain", BloodBright, 0.8f, 4.5f, 0.06f, 0, 1.8f, true);
            foreach (var f in fountain) { var em = f.emission; em.rateOverTime = 70f; var main = f.main; main.duration = 2.5f; var shape = f.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 14f; shape.radius = 0.02f; }

            gibs = new Gib[14];
            for (int i = 0; i < gibs.Length; i++) gibs[i] = MakeGib();
            splats = new Splat[48];
            for (int i = 0; i < splats.Length; i++)
            {
                var go = new GameObject("Blood Splat");
                go.layer = 2;
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = decalMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                go.SetActive(false);
                splats[i] = new Splat { go = go, r = r };
            }
            root.gameObject.AddComponent<GoreKeeper>().tick = Tick;
        }

        static int LayerBit(string n) { int l = LayerMask.NameToLayer(n); return l >= 0 ? 1 << l : 0; }

        public enum Mat { Snow, Blood, Flesh, Dark, Carrot }
        /// One of the shared gore materials.
        public static Material Get(Mat m)
        {
            Ensure();
            return m switch { Mat.Blood => bloodMat, Mat.Flesh => fleshMat, Mat.Dark => darkMat, Mat.Carrot => carrotMat, _ => snowMat };
        }

        /// A lit material (URP Lit, else Standard), or the round's own gore material when the scene has one.
        public static Material Lit(Color c, float smooth)
        {
            var src = BtmRound.Instance ? BtmRound.Instance.goreMaterial : null;
            Material m;
            if (src) m = new Material(src);
            else
            {
                Shader s = null;
                if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null) s = Shader.Find("Universal Render Pipeline/Lit");
                if (!s) s = Shader.Find("Standard");
                if (!s) return BtmUi.Flat(c);
                m = new Material(s);
            }
            m.name = "Btm_Gore";
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            return m;
        }

        static Mesh MakeQuad()
        {
            var m = new Mesh { name = "Btm Splat" };
            m.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            m.RecalculateBounds();
            return m;
        }

        /// A splat: a dark wet middle, blobs around it and thin streaks, with soft edges.
        static Texture2D SplatTexture(int n, int seed)
        {
            var rnd = new System.Random(seed);
            var blobs = new List<Vector4>(); // x, y, r, strength
            blobs.Add(new Vector4(0.5f, 0.5f, 0.24f, 1f));
            for (int i = 0; i < 14; i++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2f, d = 0.1f + (float)rnd.NextDouble() * 0.3f;
                blobs.Add(new Vector4(0.5f + Mathf.Cos(a) * d, 0.5f + Mathf.Sin(a) * d, 0.03f + (float)rnd.NextDouble() * 0.09f, 1f));
            }
            for (int i = 0; i < 26; i++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2f, d = 0.3f + (float)rnd.NextDouble() * 0.17f;
                blobs.Add(new Vector4(0.5f + Mathf.Cos(a) * d, 0.5f + Mathf.Sin(a) * d, 0.008f + (float)rnd.NextDouble() * 0.02f, 1f));
            }
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Btm Blood Splat", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n, field = 0f;
                    foreach (var b in blobs)
                    {
                        float dx = u - b.x, dy = v - b.y;
                        field += b.z * b.z / Mathf.Max(1e-5f, dx * dx + dy * dy) * b.w;
                    }
                    // streaks out from the middle
                    float ang = Mathf.Atan2(v - 0.5f, u - 0.5f), rad = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f));
                    float streak = Mathf.Pow(Mathf.Abs(Mathf.Sin(ang * 7f + 1.3f) * Mathf.Sin(ang * 3f)), 30f) * Mathf.Clamp01(1f - rad * 2.1f);
                    float a = Mathf.Clamp01((field - 0.9f) * 3f) + streak;
                    a = Mathf.Clamp01(a) * Mathf.Clamp01((0.5f - rad) * 12f);
                    float wet = Mathf.Clamp01(field * 0.25f); // darker where it pools
                    byte c = (byte)(255 * (1f - wet * 0.45f));
                    px[y * n + x] = new Color32(c, c, c, (byte)(a * 255));
                }
            t.SetPixels32(px);
            t.Apply(true);
            return t;
        }

        static Texture2D DropTexture(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Btm Blood Drop", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n - 0.5f, dy = (y + 0.5f) / n - 0.5f;
                    float a = Mathf.Clamp01((0.5f - Mathf.Sqrt(dx * dx + dy * dy)) * 6f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        static ParticleSystem[] Pool(int n, string name, Color c, float life, float speed, float size, int count, float gravity, bool collide)
        {
            var list = new ParticleSystem[n];
            for (int i = 0; i < n; i++)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false; main.loop = false; main.duration = 0.25f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.5f, life);
                main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.3f, speed);
                main.startSize = new ParticleSystem.MinMaxCurve(size * 0.4f, size);
                main.startColor = new ParticleSystem.MinMaxGradient(c, Color.Lerp(c, Color.black, 0.35f));
                main.gravityModifier = gravity;
                main.maxParticles = Mathf.Max(count * 2, 200);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                var em = ps.emission; em.enabled = true; em.rateOverTime = 0f;
                if (count > 0) em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count), new ParticleSystem.Burst(0.08f, (short)(count / 2)) });
                var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 35f; shape.radius = 0.06f;
                var col = ps.colorOverLifetime; col.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.7f, 0.7f, 0.7f), 1f) },
                    new[] { new GradientAlphaKey(c.a, 0f), new GradientAlphaKey(c.a, 0.7f), new GradientAlphaKey(0f, 1f) });
                col.color = grad;
                var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, gravity < 0.2f ? 2.5f : 0.6f));
                if (collide)
                {
                    var cm = ps.collision; cm.enabled = true; cm.type = ParticleSystemCollisionType.World; cm.mode = ParticleSystemCollisionMode.Collision3D;
                    cm.quality = ParticleSystemCollisionQuality.Low; cm.dampen = 0.8f; cm.bounce = 0.05f; cm.lifetimeLoss = 0.4f;
                    cm.collidesWith = worldMask; cm.maxCollisionShapes = 8;
                }
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = (!collide && gravity < 0.2f) ? mistMat : particleMat;
                r.renderMode = gravity > 1f ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
                r.velocityScale = 0.04f; r.lengthScale = 1.2f;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                list[i] = ps;
            }
            return list;
        }

        static Gib MakeGib()
        {
            var go = new GameObject("Gib");
            go.layer = 2;
            go.transform.SetParent(root, false);
            var rb = go.AddComponent<Rigidbody>();
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.mass = 0.6f; rb.drag = 0.2f; rb.angularDrag = 0.5f;
            go.AddComponent<SphereCollider>().radius = 0.5f;
            var parts = new Transform[4];
            for (int i = 0; i < parts.Length; i++)
            {
                var p = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.Destroy(p.GetComponent<Collider>());
                p.layer = 2;
                p.transform.SetParent(go.transform, false);
                p.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                parts[i] = p.transform;
            }
            var trail = go.AddComponent<TrailRenderer>();
            trail.time = 0.35f; trail.minVertexDistance = 0.05f;
            trail.widthMultiplier = 0.06f;
            trail.widthCurve = AnimationCurve.Linear(0, 1, 1, 0);
            trail.sharedMaterial = trailMat;
            trail.startColor = BloodBright; trail.endColor = new Color(Blood.r, Blood.g, Blood.b, 0f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.SetActive(false);
            return new Gib { go = go, rb = rb, parts = parts, trail = trail };
        }

        // ================================================================== particles
        static ParticleSystem Emit(ParticleSystem[] pool, ref int next, Vector3 at, Vector3 dir, float scale)
        {
            var ps = pool[next]; next = (next + 1) % pool.Length;
            follow.Remove(ps);
            ps.transform.position = at;
            ps.transform.rotation = dir.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(dir) : Quaternion.LookRotation(Vector3.up);
            ps.transform.localScale = Vector3.one * scale;
            ps.Clear(true);
            ps.Play(true);
            return ps;
        }

        /// A spray of blood droplets (they fall, hit the ground and fade) plus a little mist.
        public static void Spray(Vector3 at, Vector3 dir, float size, float amount = 1f)
        {
            Ensure();
            Emit(spray, ref nSpray, at, dir, size * Mathf.Lerp(0.7f, 1.3f, Mathf.Clamp01(amount)));
            if (amount > 0.5f) Emit(mist, ref nMist, at, dir, size);
        }

        /// Blood pumping out of a wound for `seconds`, following `wound` if given.
        public static void Fountain(Vector3 at, Vector3 dir, float size, float seconds, Transform wound = null)
        {
            Ensure();
            var ps = Emit(fountain, ref nFountain, at, dir, size);
            var main = ps.main; main.duration = Mathf.Max(0.3f, seconds);
            if (wound) { follow[ps] = wound; followUntil[ps] = Time.time + seconds; }
        }

        // ================================================================== gibs
        public enum GibKind { Arm, Head, TorsoTop, TorsoBottom, Chunk }

        /// Throws a piece of snowman (with its bloody side) from `at` with `velocity`.
        public static void Throw(GibKind kind, Vector3 at, Quaternion rot, Vector3 velocity, float size, float life = 6f)
        {
            Ensure();
            var g = gibs[nGib]; nGib = (nGib + 1) % gibs.Length;
            g.go.SetActive(false);
            foreach (var p in g.parts) p.gameObject.SetActive(false);
            var col = g.go.GetComponent<SphereCollider>();
            Vector3 scale = Vector3.one;
            switch (kind)
            {
                case GibKind.Arm: // the stick arm with the mitten and a ragged red end
                    Part(g, 0, PrimitiveType.Capsule, new Vector3(0, 0, 0), new Vector3(0.07f, 0.24f, 0.07f), darkMat, Quaternion.Euler(90, 0, 0));
                    Part(g, 1, PrimitiveType.Sphere, new Vector3(0, 0, 0.27f), new Vector3(0.14f, 0.12f, 0.16f), snowMat);
                    Part(g, 2, PrimitiveType.Sphere, new Vector3(0, 0, -0.24f), new Vector3(0.12f, 0.12f, 0.1f), fleshMat);
                    Part(g, 3, PrimitiveType.Sphere, new Vector3(0.02f, 0, -0.27f), new Vector3(0.07f, 0.09f, 0.06f), bloodMat);
                    col.radius = 0.12f;
                    break;
                case GibKind.Head: // snowball head, carrot, coal eyes, a torn red neck
                    Part(g, 0, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.4f, snowMat);
                    Part(g, 1, PrimitiveType.Capsule, new Vector3(0, 0.02f, 0.24f), new Vector3(0.05f, 0.09f, 0.05f), carrotMat, Quaternion.Euler(90, 0, 0));
                    Part(g, 2, PrimitiveType.Sphere, new Vector3(0, -0.17f, 0), new Vector3(0.26f, 0.1f, 0.26f), fleshMat);
                    Part(g, 3, PrimitiveType.Sphere, new Vector3(0, -0.2f, 0.02f), new Vector3(0.16f, 0.07f, 0.14f), bloodMat);
                    col.radius = 0.2f;
                    break;
                case GibKind.TorsoTop:
                case GibKind.TorsoBottom:
                    float r = kind == GibKind.TorsoTop ? 0.6f : 0.78f;
                    float side = kind == GibKind.TorsoTop ? -1f : 1f;
                    Part(g, 0, PrimitiveType.Sphere, Vector3.zero, new Vector3(r, r * 0.72f, r), snowMat);
                    Part(g, 1, PrimitiveType.Sphere, new Vector3(0, side * r * 0.3f, 0), new Vector3(r * 0.86f, r * 0.2f, r * 0.86f), fleshMat);
                    Part(g, 2, PrimitiveType.Sphere, new Vector3(0.05f, side * r * 0.37f, 0), new Vector3(r * 0.5f, r * 0.12f, r * 0.45f), bloodMat);
                    Part(g, 3, PrimitiveType.Sphere, new Vector3(-r * 0.2f, side * r * 0.36f, r * 0.15f), new Vector3(r * 0.25f, r * 0.1f, r * 0.3f), darkMat);
                    col.radius = r * 0.4f;
                    break;
                default: // a lump of red snow
                    Part(g, 0, PrimitiveType.Sphere, Vector3.zero, new Vector3(0.14f, 0.11f, 0.12f), Random.value < 0.5f ? snowMat : fleshMat);
                    Part(g, 1, PrimitiveType.Sphere, new Vector3(0.03f, 0.02f, 0), new Vector3(0.09f, 0.07f, 0.08f), bloodMat);
                    col.radius = 0.06f;
                    break;
            }
            g.go.transform.SetPositionAndRotation(at, rot);
            g.go.transform.localScale = g.baseScale = Vector3.one * size;
            g.trail.Clear();
            g.trail.widthMultiplier = 0.05f * size;
            g.go.SetActive(true);
            g.rb.position = at; g.rb.rotation = rot;
            g.rb.velocity = velocity;
            g.rb.angularVelocity = Random.onUnitSphere * (kind == GibKind.Head ? 14f : 7f);
            g.life = life; g.until = Time.time + life;
        }

        static void Part(Gib g, int i, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Quaternion? rot = null)
        {
            var p = g.parts[i];
            p.GetComponent<MeshFilter>().sharedMesh = PrimitiveMesh(type);
            p.GetComponent<Renderer>().sharedMaterial = mat;
            p.localPosition = pos; p.localScale = scale; p.localRotation = rot ?? Quaternion.identity;
            p.gameObject.SetActive(true);
        }

        static readonly Dictionary<PrimitiveType, Mesh> meshes = new();
        static Mesh PrimitiveMesh(PrimitiveType t)
        {
            if (meshes.TryGetValue(t, out var m) && m) return m;
            var go = GameObject.CreatePrimitive(t);
            m = go.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(go);
            meshes[t] = m;
            return m;
        }

        // ================================================================== splats
        /// A blood pool spreading on the ground under `at` (it grows for a second or two).
        public static void Pool(Vector3 at, float size, float radius = 0.7f)
        {
            Ensure();
            if (Physics.Raycast(at + Vector3.up * 0.3f * size, Vector3.down, out var h, 3f * size, worldMask, QueryTriggerInteraction.Ignore))
                PlaceSplat(h.point, h.normal, radius * 2f * size, 1.8f);
        }

        /// Splashes on the walls and floor around `at` (a few raycasts out from the wound).
        public static void Splash(Vector3 at, Vector3 dir, float size, int count = 6, float reach = 2.2f)
        {
            Ensure();
            for (int i = 0; i < count; i++)
            {
                Vector3 d = (dir.normalized * 0.8f + Random.onUnitSphere).normalized;
                if (i < 2) d = Vector3.Lerp(d, Vector3.down, 0.6f).normalized;
                if (Physics.Raycast(at, d, out var h, reach * size, worldMask, QueryTriggerInteraction.Ignore))
                    PlaceSplat(h.point, h.normal, Random.Range(0.3f, 0.75f) * size, 0.12f);
            }
        }

        /// A small splat of blood stuck to a surface (where a drop landed).
        public static void SplatAt(Vector3 at, Vector3 normal, float diameter) { Ensure(); PlaceSplat(at, normal, diameter, 0.05f); }

        static void PlaceSplat(Vector3 at, Vector3 normal, float diameter, float grow)
        {
            var s = splats[nSplat]; nSplat = (nSplat + 1) % splats.Length;
            s.go.SetActive(true);
            s.go.transform.SetPositionAndRotation(at + normal * 0.012f, Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0, Random.Range(0f, 360f), 0));
            s.full = new Vector3(diameter, 1f, diameter * Random.Range(0.8f, 1.2f));
            s.go.transform.localScale = grow > 0.2f ? s.full * 0.15f : s.full;
            s.born = Time.time; s.grow = grow; s.life = 9999f;
            mpb.Clear(); mpb.SetColor("_Color", Color.Lerp(Blood, BloodBright, Random.value * 0.4f));
            s.r.SetPropertyBlock(mpb);
        }

        /// Blood stuck to someone's body (`on` = a bone or body transform) where `at` is, facing `from`.
        /// It moves with them and stays for the rest of the round.
        public static GameObject StainOn(Transform on, Vector3 at, Vector3 from, float size)
        {
            if (!on) return null;
            Ensure();
            var go = new GameObject("Blood Stain");
            go.layer = 2;
            Vector3 n = (from - at); if (n.sqrMagnitude < 1e-6f) n = Vector3.up; n.Normalize();
            go.transform.SetPositionAndRotation(at + n * 0.01f * size, Quaternion.FromToRotation(Vector3.up, n) * Quaternion.Euler(0, Random.Range(0f, 360f), 0));
            go.transform.SetParent(on, true);
            float d = Random.Range(0.18f, 0.38f) * size;
            var ls = on.lossyScale;
            go.transform.localScale = new Vector3(d / Mathf.Max(1e-4f, ls.x), 1f, d / Mathf.Max(1e-4f, ls.z));
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = decalMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mpb.Clear(); mpb.SetColor("_Color", Color.Lerp(Blood, BloodBright, Random.value * 0.5f));
            r.SetPropertyBlock(mpb);
            stains.Add(go);
            if (stains.Count > 120) { if (stains[0]) Object.Destroy(stains[0]); stains.RemoveAt(0); }
            return go;
        }

        /// The red ragged stump where an arm was (on `on`, at `at`, pointing `dir`).
        public static GameObject Stump(Transform on, Vector3 at, Vector3 dir, float size)
        {
            Ensure();
            var go = new GameObject("Stump");
            go.layer = 2;
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(dir.sqrMagnitude > 1e-6f ? dir : Vector3.forward));
            go.transform.SetParent(on, true);
            Vector3 inv = new Vector3(1f / Mathf.Max(1e-4f, on.lossyScale.x), 1f / Mathf.Max(1e-4f, on.lossyScale.y), 1f / Mathf.Max(1e-4f, on.lossyScale.z));
            void Bit(Vector3 p, Vector3 s, Material m)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.Destroy(b.GetComponent<Collider>());
                b.layer = 2;
                b.transform.SetParent(go.transform, false);
                b.transform.localPosition = Vector3.Scale(p * size, inv);
                b.transform.localScale = Vector3.Scale(s * size, inv);
                b.GetComponent<Renderer>().sharedMaterial = m;
            }
            Bit(Vector3.zero, new Vector3(0.16f, 0.16f, 0.09f), fleshMat);
            Bit(new Vector3(0.01f, 0, 0.03f), new Vector3(0.1f, 0.1f, 0.06f), bloodMat);
            Bit(new Vector3(0, 0, 0.05f), new Vector3(0.035f, 0.035f, 0.05f), darkMat);
            stains.Add(go);
            return go;
        }

        /// Removes the splats, stains and pieces (a new round).
        public static void ClearAll()
        {
            if (!root) return;
            foreach (var s in splats) s.go.SetActive(false);
            foreach (var g in gibs) g.go.SetActive(false);
            foreach (var s in stains) if (s) Object.Destroy(s);
            stains.Clear();
        }

        // ================================================================== every frame
        static readonly List<ParticleSystem> done = new();
        static void Tick()
        {
            float now = Time.time;
            foreach (var g in gibs)
            {
                if (!g.go.activeSelf) continue;
                float left = g.until - now;
                if (left <= 0f) { g.go.SetActive(false); continue; }
                if (left < 1f) g.go.transform.localScale = g.baseScale * left;
                if (g.rb.velocity.sqrMagnitude < 0.04f && g.trail.emitting) g.trail.emitting = false;
                else if (g.rb.velocity.sqrMagnitude > 1f && !g.trail.emitting) g.trail.emitting = true;
            }
            foreach (var s in splats)
            {
                if (!s.go.activeSelf || s.grow <= 0.2f) continue;
                float k = Mathf.Clamp01((now - s.born) / s.grow);
                s.go.transform.localScale = s.full * Mathf.Lerp(0.15f, 1f, 1f - (1f - k) * (1f - k));
            }
            done.Clear();
            foreach (var kv in follow)
            {
                if (!kv.Value || now > followUntil[kv.Key]) { done.Add(kv.Key); continue; }
                kv.Key.transform.position = kv.Value.position;
            }
            foreach (var d in done) { follow.Remove(d); followUntil.Remove(d); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { root = null; meshes.Clear(); stains.Clear(); follow.Clear(); followUntil.Clear(); }

        [AddComponentMenu("")]
        class GoreKeeper : MonoBehaviour
        {
            public System.Action tick;
            void Update() => tick?.Invoke();
        }
    }
}
