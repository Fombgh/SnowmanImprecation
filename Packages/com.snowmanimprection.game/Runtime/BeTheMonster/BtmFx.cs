// Snowman Imprection - Be the Monster: effects
// Everything here is pooled: a handful of particle systems and silhouette pieces are made once and reused,
// so a busy round creates nothing while playing.
//   Punch     a burst of snow (and ice for Hoarclaw) where the punch landed, plus the hit sound
//   Finishers stylised, not gory: the survivor turns into a dark snowman silhouette that comes apart
//             LIMB  one stick arm is torn away and the rest slumps into the snow
//             HEAD  the head snowball pops off spinning and the body sinks
//             BODY  the snowman splits in two and both halves are flung apart
//             with dark mist, a frost burst and the matching sound. The pieces shrink away after a while.
//   Doors     sparks on each hit, a dust cloud when one falls

using SnowmanImprection.Audio;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public static class BtmFx
    {
        static Transform root;
        static ParticleSystem[] snow, mist, sparks, dust;
        static Piece[] pieces;
        static int nSnow, nMist, nSparks, nDust, nPiece;
        static Material particleMat, silhouette;

        class Piece
        {
            public GameObject go; public Rigidbody rb; public float until, life;
            public Vector3 baseScale;
        }

        static void Ensure()
        {
            if (root) return;
            root = new GameObject("Be the Monster FX").transform;
            var sh = Shader.Find("Particles/Standard Unlit");
            if (!sh) sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (!sh) sh = Shader.Find("Sprites/Default");
            particleMat = new Material(sh) { name = "Btm_Particles" };
            silhouette = BtmUi.Flat(new Color(0.05f, 0.045f, 0.06f));
            snow = Pool(6, "Snow Burst", new Color(0.95f, 0.97f, 1f), 0.5f, 5f, 0.12f, 30, 0.6f);
            mist = Pool(4, "Dark Mist", new Color(0.08f, 0.06f, 0.1f, 0.85f), 1.6f, 1.2f, 0.6f, 40, -0.05f);
            sparks = Pool(5, "Sparks", new Color(1f, 0.7f, 0.25f), 0.35f, 9f, 0.04f, 25, 1.5f);
            dust = Pool(2, "Dust", new Color(0.45f, 0.43f, 0.4f, 0.8f), 2.2f, 2f, 0.9f, 50, -0.02f);
            pieces = new Piece[10];
            for (int i = 0; i < pieces.Length; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "Silhouette Piece";
                go.layer = 2; // can't be climbed
                go.transform.SetParent(root, false);
                go.GetComponent<Renderer>().sharedMaterial = silhouette;
                go.AddComponent<CapsuleCollider>().enabled = false;
                var rb = go.AddComponent<Rigidbody>();
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
                rb.mass = 0.5f; rb.drag = 0.4f; rb.angularDrag = 0.6f;
                go.SetActive(false);
                pieces[i] = new Piece { go = go, rb = rb };
            }
            var keeper = root.gameObject.AddComponent<FxKeeper>();
            keeper.tick = Tick;
        }

        static ParticleSystem[] Pool(int n, string name, Color c, float life, float speed, float size, int count, float gravity)
        {
            var list = new ParticleSystem[n];
            for (int i = 0; i < n; i++)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false; main.loop = false; main.duration = 0.2f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
                main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
                main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
                main.startColor = c;
                main.gravityModifier = gravity;
                main.maxParticles = count * 2;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                var em = ps.emission; em.enabled = true; em.rateOverTime = 0f;
                em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
                var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.1f;
                var col = ps.colorOverLifetime; col.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                    new[] { new GradientAlphaKey(c.a, 0f), new GradientAlphaKey(0f, 1f) });
                col.color = grad;
                var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, gravity < 0 ? 2.2f : 0.3f));
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = particleMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                list[i] = ps;
            }
            return list;
        }

        static void Emit(ParticleSystem[] pool, ref int next, Vector3 at, Vector3 dir, float scale)
        {
            Ensure();
            var ps = pool[next]; next = (next + 1) % pool.Length;
            ps.transform.position = at;
            ps.transform.rotation = dir.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(dir) : Quaternion.identity;
            ps.transform.localScale = Vector3.one * scale;
            ps.Clear(true);
            ps.Play(true);
        }

        public static void Punch(Vector3 at, Vector3 dir, float size, MonsterDefinition def)
        {
            Ensure();
            Emit(snow, ref nSnow, at, dir, size);
            GameSounds.PlayAt(GameSounds.Pick("Btm_Punch"), at, 1f, 3f * size, 40f * size, Random.Range(0.92f, 1.08f));
        }

        public static void Sparks(Vector3 at, Vector3 dir, float size) { Ensure(); Emit(sparks, ref nSparks, at, dir, size); }
        public static void Dust(Vector3 at, float size) { Ensure(); Emit(dust, ref nDust, at, Vector3.up, size * 2f); }

        public static void DoorBurst(Vector3 at, Vector3 dir, float size)
        {
            Ensure();
            Emit(sparks, ref nSparks, at, dir, size * 1.6f);
            Emit(dust, ref nDust, at, dir, size * 1.5f);
        }

        /// The finisher / last-punch effect where a survivor was. head = their head position.
        public static void Eliminate(Vector3 head, ElimStyle style, Vector3 dir, float size, bool isLocalVictim)
        {
            Ensure();
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.up;
            dir.Normalize();
            Vector3 down = Vector3.down * size;
            Vector3 headC = head, midC = head + down * 0.45f, baseC = head + down * 0.95f;
            Emit(mist, ref nMist, midC, Vector3.up, size);
            Emit(snow, ref nSnow, midC, dir, size * 1.4f);
            string sound = style == ElimStyle.Head ? "Btm_ElimHead" : style == ElimStyle.Limb ? "Btm_ElimLimb" : style == ElimStyle.Body ? "Btm_ElimBody" : "Btm_ElimHead";
            GameSounds.PlayAt(GameSounds.Get(sound), midC, 1f, 4f * size, 50f * size);
            if (isLocalVictim) return; // no pieces in your own face

            Vector3 side = Vector3.Cross(Vector3.up, dir); if (side.sqrMagnitude < 0.01f) side = Vector3.right; side.Normalize();
            switch (style)
            {
                case ElimStyle.Limb:
                    Throw(PrimitiveType.Capsule, midC + side * 0.35f * size, new Vector3(0.06f, 0.32f, 0.06f) * size, (dir + side + Vector3.up * 0.6f) * 6f * size, 3.5f);
                    Slump(headC, midC, baseC, size, true);
                    break;
                case ElimStyle.Head:
                    Throw(PrimitiveType.Sphere, headC, Vector3.one * 0.4f * size, (Vector3.up * 1.4f + dir * 0.6f) * 6f * size, 3.5f, spin: 18f);
                    Slump(headC, midC, baseC, size, false, withHead: false);
                    break;
                case ElimStyle.Body:
                    Throw(PrimitiveType.Sphere, midC + Vector3.up * 0.15f * size, Vector3.one * 0.6f * size, (Vector3.up + dir) * 5f * size, 3.5f, spin: 8f);
                    Throw(PrimitiveType.Sphere, headC, Vector3.one * 0.4f * size, (Vector3.up * 1.2f + dir * 0.4f + side) * 6f * size, 3.5f, spin: 12f);
                    Throw(PrimitiveType.Sphere, baseC, Vector3.one * 0.78f * size, (Vector3.up * 0.4f - dir) * 4f * size, 3.5f, spin: 5f);
                    break;
                default: // the last punch: knocked apart in the punch's direction
                    Throw(PrimitiveType.Sphere, headC, Vector3.one * 0.4f * size, (dir + Vector3.up * 0.8f) * 5f * size, 3f, spin: 10f);
                    Slump(headC, midC, baseC, size, false, withHead: false);
                    break;
            }
        }

        static void Slump(Vector3 head, Vector3 mid, Vector3 bas, float size, bool oneArm, bool withHead = true)
        {
            Throw(PrimitiveType.Sphere, bas, Vector3.one * 0.78f * size, Vector3.zero, 3f);
            Throw(PrimitiveType.Sphere, mid, Vector3.one * 0.6f * size, Random.insideUnitSphere * size, 3f);
            if (withHead) Throw(PrimitiveType.Sphere, head, Vector3.one * 0.4f * size, Random.insideUnitSphere * 1.5f * size, 3f);
            if (oneArm) Throw(PrimitiveType.Capsule, mid - Vector3.Cross(Vector3.up, Vector3.forward) * 0.3f * size, new Vector3(0.06f, 0.3f, 0.06f) * size, Random.insideUnitSphere * size, 3f);
        }

        static void Throw(PrimitiveType shape, Vector3 at, Vector3 scale, Vector3 velocity, float life, float spin = 4f)
        {
            var p = pieces[nPiece]; nPiece = (nPiece + 1) % pieces.Length;
            var mf = p.go.GetComponent<MeshFilter>();
            mf.sharedMesh = PrimitiveMesh(shape);
            p.go.GetComponent<SphereCollider>().enabled = shape != PrimitiveType.Capsule;
            p.go.GetComponent<CapsuleCollider>().enabled = shape == PrimitiveType.Capsule;
            p.go.SetActive(true);
            p.go.transform.SetPositionAndRotation(at, Random.rotation);
            p.go.transform.localScale = p.baseScale = scale;
            p.rb.position = at;
            p.rb.velocity = velocity;
            p.rb.angularVelocity = Random.onUnitSphere * spin;
            p.life = life; p.until = Time.time + life;
        }

        static readonly System.Collections.Generic.Dictionary<PrimitiveType, Mesh> meshes = new();
        static Mesh PrimitiveMesh(PrimitiveType t)
        {
            if (meshes.TryGetValue(t, out var m) && m) return m;
            var go = GameObject.CreatePrimitive(t);
            m = go.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(go);
            meshes[t] = m;
            return m;
        }

        static void Tick()
        {
            if (pieces == null) return;
            foreach (var p in pieces)
            {
                if (!p.go.activeSelf) continue;
                float left = p.until - Time.time;
                if (left <= 0f) { p.go.SetActive(false); continue; }
                if (left < 0.8f) p.go.transform.localScale = p.baseScale * (left / 0.8f); // shrink away
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { root = null; meshes.Clear(); }

        [AddComponentMenu("")]
        class FxKeeper : MonoBehaviour
        {
            public System.Action tick;
            void Update() => tick?.Invoke();
        }
    }
}
