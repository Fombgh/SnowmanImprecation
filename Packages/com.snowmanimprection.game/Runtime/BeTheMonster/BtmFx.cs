// Snowman Imprection - Be the Monster: effects
// Everything here is pooled: a handful of particle systems are made once and reused,
// so a busy round creates nothing while playing.
//   Punch     a burst of snow (and ice for Hoarclaw) where the punch landed, plus the hit sound
//   Finishers the survivor is torn apart (BtmGore: gibs, blood sprays, fountains, pools, splashes and
//             stains on everyone close by)
//             LIMB  an arm is torn off (they live on without it; with no arms left they're torn in two)
//             HEAD  the head is ripped off and flies, the neck pumps blood
//             BODY  slammed into the ground: the snowman splits in half and bursts
//   Doors     sparks on each hit, a dust cloud when one falls

using SnowmanImprection.Audio;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public static class BtmFx
    {
        static Transform root;
        static ParticleSystem[] snow, mist, sparks, dust;
        static int nSnow, nMist, nSparks, nDust;
        static Material particleMat, smokeMat;

        static void Ensure()
        {
            if (root) return;
            root = new GameObject("Be the Monster FX").transform;
            particleMat = BtmUi.Particle("Btm_Particles", 0.55f);
            smokeMat = BtmUi.Particle("Btm_Smoke", 0f);
            snow = Pool(6, "Snow Burst", new Color(0.95f, 0.97f, 1f), 0.5f, 5f, 0.12f, 30, 0.6f);
            mist = Pool(4, "Dark Mist", new Color(0.08f, 0.06f, 0.1f, 0.85f), 1.6f, 1.2f, 0.6f, 40, -0.05f);
            sparks = Pool(5, "Sparks", new Color(1f, 0.7f, 0.25f), 0.35f, 9f, 0.04f, 25, 1.5f);
            dust = Pool(2, "Dust", new Color(0.45f, 0.43f, 0.4f, 0.8f), 2.2f, 2f, 0.9f, 50, -0.02f);
            var keeper = root.gameObject.AddComponent<FxKeeper>();
            keeper.tick = null;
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
                r.sharedMaterial = (gravity < 0f || size >= 0.5f) ? smokeMat : particleMat;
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
            BtmGore.Spray(at, dir.sqrMagnitude > 1e-4f ? dir : Vector3.up, size * 0.6f, 0.3f);
            GameSounds.PlayAt(GameSounds.Pick("Btm_Punch"), at, 0.8f, 3f * size, 35f * size, Random.Range(0.92f, 1.08f));
        }

        public static void Sparks(Vector3 at, Vector3 dir, float size) { Ensure(); Emit(sparks, ref nSparks, at, dir, size); }
        public static void SnowPuff(Vector3 at, Vector3 dir, float size) { Ensure(); Emit(snow, ref nSnow, at, dir, size); }
        public static void Dust(Vector3 at, float size) { Ensure(); Emit(dust, ref nDust, at, Vector3.up, size * 2f); }

        public static void DoorBurst(Vector3 at, Vector3 dir, float size)
        {
            Ensure();
            Emit(sparks, ref nSparks, at, dir, size * 1.6f);
            Emit(dust, ref nDust, at, dir, size * 1.5f);
        }

        /// The finisher / last-punch effect where a survivor was. head = their head position.
        public static void Eliminate(Vector3 head, ElimStyle style, Vector3 dir, float size, bool isLocalVictim, uint victim = 0, uint by = 0)
        {
            Ensure();
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.up;
            dir.Normalize();
            Vector3 down = Vector3.down * size;
            Vector3 headC = head, neck = head + down * 0.2f, midC = head + down * 0.45f, baseC = head + down * 0.95f;
            Vector3 side = Vector3.Cross(Vector3.up, dir); if (side.sqrMagnitude < 0.01f) side = Vector3.right; side.Normalize();
            string sound = style == ElimStyle.Head ? "Btm_ElimHead" : style == ElimStyle.Limb ? "Btm_ElimLimb" : style == ElimStyle.Body ? "Btm_ElimBody" : "Btm_ElimHead";
            GameSounds.PlayAt(GameSounds.Get(sound), midC, 0.9f, 4f * size, 45f * size);
            GameSounds.PlayAt(GameSounds.Pick("Btm_Splat"), midC, 0.7f, 3f * size, 30f * size, Random.Range(0.85f, 1.05f));
            Emit(snow, ref nSnow, midC, dir, size * 1.2f);
            BtmGore.Spray(midC, dir + Vector3.up * 0.5f, size, 1f);
            BtmGore.Pool(baseC, size, style == ElimStyle.Body ? 1.1f : 0.8f);
            BtmGore.Splash(midC, dir, size, style == ElimStyle.Body ? 10 : 6);
            BtmSnowmanDamage.StainNearby(midC, 2.6f * size, size);
            BtmCarnage.Burst(midC, dir + Vector3.up * 0.5f, size, 18);
            if (isLocalVictim) return; // no pieces in your own face
            // the victim's own snowman torn apart (their colour, the pull's pieces if the monster pulled)
            if (victim != 0 && BtmCarnage.Snap(victim, style, true, dir, by, false))
            {
                for (int i = 0; i < 3; i++)
                    BtmGore.Throw(BtmGore.GibKind.Chunk, midC + Random.insideUnitSphere * 0.2f * size, Random.rotation, (Random.onUnitSphere + Vector3.up) * 4f * size, size, 4f);
                return;
            }

            var yaw = Quaternion.LookRotation(Vector3.ProjectOnPlane(dir, Vector3.up).sqrMagnitude > 0.01f ? Vector3.ProjectOnPlane(dir, Vector3.up) : Vector3.forward);
            switch (style)
            {
                case ElimStyle.Head: // the head is torn off and flies, the neck pumps blood, the body slumps
                    BtmGore.Throw(BtmGore.GibKind.Head, headC, yaw, (Vector3.up * 1.3f + dir * 0.8f) * 5.5f * size, size);
                    BtmGore.Fountain(neck, Vector3.up, size, 2.6f);
                    BtmGore.Throw(BtmGore.GibKind.TorsoTop, midC, Quaternion.identity, Random.insideUnitSphere * 0.6f * size, size);
                    BtmGore.Throw(BtmGore.GibKind.TorsoBottom, baseC, Quaternion.Euler(180, 0, 0), Vector3.zero, size);
                    break;
                case ElimStyle.Body: // slammed: split in half, chunks everywhere
                case ElimStyle.Limb: // (no arms left: torn in two)
                    BtmGore.Throw(BtmGore.GibKind.TorsoTop, midC + Vector3.up * 0.15f * size, Quaternion.identity, (Vector3.up + dir + side * 0.3f) * 4.5f * size, size);
                    BtmGore.Throw(BtmGore.GibKind.TorsoBottom, baseC, Quaternion.Euler(180, 0, 0), (Vector3.up * 0.3f - dir) * 3f * size, size);
                    BtmGore.Throw(BtmGore.GibKind.Head, headC, yaw, (Vector3.up * 1.2f + dir * 0.4f + side) * 5f * size, size);
                    for (int i = 0; i < 4; i++)
                        BtmGore.Throw(BtmGore.GibKind.Chunk, midC + Random.insideUnitSphere * 0.2f * size, Random.rotation, (Random.onUnitSphere + Vector3.up) * 5f * size, size, 4f);
                    BtmGore.Fountain(midC, Vector3.up + dir * 0.3f, size, 1.6f);
                    break;
                default: // the last punch: the head is knocked off, the body bursts
                    BtmGore.Throw(BtmGore.GibKind.Head, headC, yaw, (dir + Vector3.up * 0.8f) * 5f * size, size);
                    BtmGore.Throw(BtmGore.GibKind.TorsoTop, midC, Quaternion.identity, dir * 2f * size, size);
                    BtmGore.Throw(BtmGore.GibKind.TorsoBottom, baseC, Quaternion.Euler(180, 0, 0), Vector3.zero, size);
                    for (int i = 0; i < 2; i++)
                        BtmGore.Throw(BtmGore.GibKind.Chunk, midC, Random.rotation, (dir + Random.onUnitSphere * 0.6f) * 4f * size, size, 4f);
                    BtmGore.Fountain(neck, Vector3.up, size, 1.8f);
                    break;
            }
        }

        /// An arm torn off a survivor who lives on: the arm flies off, the shoulder pumps blood.
        public static void LoseArm(Vector3 shoulder, Vector3 dir, float size, Transform wound, bool isLocalVictim, uint victim = 0, bool leftArm = true, uint by = 0)
        {
            Ensure();
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.up;
            dir.Normalize();
            GameSounds.PlayAt(GameSounds.Get("Btm_ElimLimb"), shoulder, 0.9f, 4f * size, 45f * size);
            GameSounds.PlayAt(GameSounds.Pick("Btm_Splat"), shoulder, 0.6f, 3f * size, 30f * size);
            BtmGore.Spray(shoulder, dir + Vector3.up * 0.3f, size, 0.8f);
            BtmGore.Fountain(shoulder, dir, size, 2.4f, wound);
            BtmGore.Splash(shoulder, dir, size, 4);
            BtmGore.Pool(shoulder, size, 0.4f);
            BtmSnowmanDamage.StainNearby(shoulder, 2f * size, size);
            BtmCarnage.Burst(shoulder, dir, size, 10);
            if (!isLocalVictim && victim != 0 && BtmCarnage.Snap(victim, ElimStyle.Limb, leftArm, dir, by, true)) return;
            if (!isLocalVictim)
                BtmGore.Throw(BtmGore.GibKind.Arm, shoulder + dir * 0.3f * size, Quaternion.LookRotation(dir), (dir * 1.2f + Vector3.up * 0.5f) * 5f * size, size, 8f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { root = null; }

        [AddComponentMenu("")]
        class FxKeeper : MonoBehaviour
        {
            public System.Action tick;
            void Update() => tick?.Invoke();
        }
    }
}
