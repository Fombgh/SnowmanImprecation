// Snowman Imprection - Be the Monster: the monsters' abilities, as every headset shows them
// The round's host checks an ability (cooldowns, the hunt, the right monster) and tells everyone (BtmRound
// OnAbility). This plays it here:
//   FROST PATCH (Hoarclaw)  the ground under Hoarclaw freezes into a patch of ice with shards and frost mist.
//                           Survivors on it are slowed (BtmLocalPlayer asks SlowAt for your feet). It melts
//                           after a while.
//   WEB SHOT (Broodpincer)  a ball of web flies from the right pincer where it points, trailing a strand. The
//                           host flies the same web and decides who it hits (one heart and a fall); this one is
//                           only the picture, stopped by the first wall or survivor it touches.

using System.Collections.Generic;
using SnowmanImprection.Audio;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public static class BtmAbilities
    {
        class Patch { public GameObject go; public Vector3 center; public float radius, born, until; public Renderer[] rends; public ParticleSystem mist; }
        class WebShot { public GameObject ball; public LineRenderer line; public Vector3 pos, vel; public float until; public uint by; public bool stuck; public float stuckUntil; }

        static Transform root;
        static readonly List<Patch> patches = new();
        static readonly List<WebShot> webs = new();
        static Material ice, iceDark, webMat;
        static int worldMask;

        public static float FrostSeconds = 12f, FrostRadius = 3.2f, FrostSlow = 0.45f;

        static void Ensure()
        {
            if (root) return;
            root = new GameObject("Be the Monster Abilities").transform;
            root.gameObject.AddComponent<Keeper>().tick = Tick;
            ice = BtmUi.Fade(new Color(0.62f, 0.85f, 1f, 0.55f), 2990);
            iceDark = BtmGore.Lit(new Color(0.55f, 0.8f, 1f), 0.95f);
            webMat = BtmUi.Fade(new Color(0.94f, 0.94f, 0.97f, 0.85f), 3002);
            worldMask = ~((1 << 2) | (1 << Mathf.Max(0, LayerMask.NameToLayer("Player"))) | LayerBit("PlayerBody"));
            patches.Clear(); webs.Clear();
        }

        static int LayerBit(string n) { int l = LayerMask.NameToLayer(n); return l >= 0 ? 1 << l : 0; }

        /// Plays an ability someone used (from BtmRound.OnAbility).
        public static void Play(uint by, BtmAbility ability, Vector3 at, Vector3 dir)
        {
            Ensure();
            float size = PlayerSize.Current;
            if (ability == BtmAbility.FrostPatch) Frost(at, size);
            else if (ability == BtmAbility.WebShot) Web(by, at, dir, size);
        }

        // ------------------------------------------------------------------ frost
        static void Frost(Vector3 at, float size)
        {
            Vector3 c = at; Vector3 n = Vector3.up;
            if (Physics.Raycast(at + Vector3.up * 0.5f * size, Vector3.down, out var h, 4f * size, worldMask, QueryTriggerInteraction.Ignore)) { c = h.point; n = h.normal; }
            float r = FrostRadius * size;
            var go = new GameObject("Frost Patch");
            go.layer = 2;
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(c + n * 0.015f * size, Quaternion.FromToRotation(Vector3.up, n));
            var rends = new List<Renderer>();
            rends.Add(BtmUi.Shape(PrimitiveType.Cylinder, go.transform, "Ice", Vector3.zero, new Vector3(r * 2f, 0.008f * size, r * 2f), ice).GetComponent<Renderer>());
            rends.Add(BtmUi.Shape(PrimitiveType.Cylinder, go.transform, "Ice Core", Vector3.up * 0.004f * size, new Vector3(r * 1.2f, 0.008f * size, r * 1.2f), ice).GetComponent<Renderer>());
            var rnd = new System.Random((int)(Time.time * 1000));
            for (int i = 0; i < 14; i++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2f, d = (0.25f + (float)rnd.NextDouble() * 0.7f) * r;
                float hgt = (0.15f + (float)rnd.NextDouble() * 0.45f) * size;
                var s = BtmUi.Shape(PrimitiveType.Cube, go.transform, "Shard", new Vector3(Mathf.Cos(a) * d, hgt * 0.4f, Mathf.Sin(a) * d),
                    new Vector3(0.07f * size, hgt, 0.07f * size), iceDark);
                s.transform.localRotation = Quaternion.Euler((float)rnd.NextDouble() * 40f - 20f, (float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 40f - 20f) * Quaternion.Euler(0, 45f, 0);
                rends.Add(s.GetComponent<Renderer>());
            }
            // frost mist that hangs over it
            var mistGo = new GameObject("Frost Mist");
            mistGo.transform.SetParent(go.transform, false);
            var ps = mistGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = true; main.duration = 1f; main.startLifetime = 2.2f; main.startSpeed = 0.15f * size;
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f * size, 1.1f * size); main.startColor = new Color(0.8f, 0.92f, 1f, 0.22f);
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 40;
            var em = ps.emission; em.rateOverTime = 14f;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Circle; shape.radius = r * 0.85f; shape.rotation = new Vector3(-90, 0, 0);
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.3f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var pr = mistGo.GetComponent<ParticleSystemRenderer>();
            var pmat = new Material(Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            pr.sharedMaterial = pmat; pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();

            patches.Add(new Patch { go = go, center = c, radius = r, born = Time.time, until = Time.time + FrostSeconds, rends = rends.ToArray(), mist = ps });
            GameSounds.PlayAt(GameSounds.Get("Btm_Frost"), c, 0.8f, 3f * size, 35f * size);
        }

        /// How much an ice patch slows you at `feet` (1 = not at all, FrostSlow on the ice).
        public static float SlowAt(Vector3 feet)
        {
            if (!root) return 1f;
            float size = PlayerSize.Current;
            foreach (var p in patches)
            {
                if (!p.go) continue;
                Vector3 d = feet - p.center;
                if (Mathf.Abs(d.y) > 1.2f * size) continue;
                if (new Vector2(d.x, d.z).sqrMagnitude <= p.radius * p.radius) return FrostSlow;
            }
            return 1f;
        }

        // ------------------------------------------------------------------ web
        static void Web(uint by, Vector3 at, Vector3 dir, float size)
        {
            var w = new WebShot { by = by, pos = at, vel = dir.normalized * (BtmRound.Instance ? BtmRound.Instance.webSpeed : 16f) * size, until = Time.time + (BtmRound.Instance ? BtmRound.Instance.settings.webFlightSeconds : 1.5f) };
            w.ball = BtmUi.Shape(PrimitiveType.Sphere, root, "Web Ball", at, Vector3.one * 0.22f * size, webMat);
            for (int i = 0; i < 3; i++)
            {
                var s = BtmUi.Shape(PrimitiveType.Cylinder, w.ball.transform, "Strand", Vector3.zero, new Vector3(1.6f, 0.04f, 1.6f), webMat);
                s.transform.localRotation = Quaternion.Euler(i * 60f, i * 50f, 0);
            }
            var lineGo = new GameObject("Web Strand");
            lineGo.transform.SetParent(root, false);
            w.line = lineGo.AddComponent<LineRenderer>();
            w.line.positionCount = 2;
            w.line.widthMultiplier = 0.015f * size;
            w.line.sharedMaterial = webMat;
            w.line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            webs.Add(w);
            GameSounds.PlayAt(GameSounds.Get("Btm_WebShoot"), at, 0.8f, 3f * size, 30f * size, Random.Range(0.95f, 1.05f));
        }

        /// A web hit someone (from BtmRound.OnWebHit): the nearest web in flight stops there.
        public static void WebLanded(uint by, Vector3 at)
        {
            if (!root) return;
            float size = PlayerSize.Current;
            WebShot best = null; float bd = float.MaxValue;
            foreach (var w in webs) { if (w.by != by || w.stuck) continue; float d = (w.pos - at).sqrMagnitude; if (d < bd) { bd = d; best = w; } }
            if (best != null) { best.pos = at; best.stuck = true; best.stuckUntil = Time.time + 0.6f; }
            GameSounds.PlayAt(GameSounds.Get("Btm_WebHit"), at, 0.8f, 3f * size, 30f * size);
        }

        static void Tick()
        {
            float now = Time.time, dt = Time.deltaTime, size = PlayerSize.Current;
            for (int i = patches.Count - 1; i >= 0; i--)
            {
                var p = patches[i];
                if (!p.go) { patches.RemoveAt(i); continue; }
                float left = p.until - now;
                float grow = Mathf.Clamp01((now - p.born) * 3f);
                p.go.transform.localScale = Vector3.one * Mathf.Lerp(0.2f, 1f, grow) * (left < 1.5f ? Mathf.Max(0f, left / 1.5f) : 1f);
                if (left < 2f && p.mist.isEmitting) p.mist.Stop();
                if (left <= 0f) { Object.Destroy(p.go); patches.RemoveAt(i); }
            }
            for (int i = webs.Count - 1; i >= 0; i--)
            {
                var w = webs[i];
                Vector3 hand = w.pos;
                if (BtmPlayers.TryGetPose(w.by, out _, out _, out var rh)) hand = rh;
                if (!w.stuck)
                {
                    Vector3 next = w.pos + w.vel * dt;
                    w.vel += Vector3.down * (BtmRound.Instance ? BtmRound.Instance.webGravity : 4f) * size * dt;
                    if (Physics.Linecast(w.pos, next, out var h, worldMask, QueryTriggerInteraction.Ignore))
                    { next = h.point; w.stuck = true; w.stuckUntil = now + 1.2f; GameSounds.PlayAt(GameSounds.Get("Btm_WebHit"), h.point, 0.4f, 2f * size, 20f * size); }
                    w.pos = next;
                    if (now > w.until && !w.stuck) { w.stuck = true; w.stuckUntil = now + 0.3f; }
                }
                if (w.ball) w.ball.transform.position = w.pos;
                w.line.SetPosition(0, hand); w.line.SetPosition(1, w.pos);
                if (w.stuck && now > w.stuckUntil)
                {
                    if (w.ball) Object.Destroy(w.ball);
                    Object.Destroy(w.line.gameObject);
                    webs.RemoveAt(i);
                }
            }
        }

        /// Melts every patch and drops every web (a new round).
        public static void ClearAll()
        {
            foreach (var p in patches) if (p.go) Object.Destroy(p.go);
            foreach (var w in webs) { if (w.ball) Object.Destroy(w.ball); if (w.line) Object.Destroy(w.line.gameObject); }
            patches.Clear(); webs.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { root = null; patches.Clear(); webs.Clear(); }

        [AddComponentMenu("")]
        class Keeper : MonoBehaviour
        {
            public System.Action tick;
            void Update() => tick?.Invoke();
        }
    }
}
