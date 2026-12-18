// Snowman Imprection - Be the Monster: damage you can see on a snowman
// BtmRound puts this on every snowman (yours and the other players') in the Be the Monster scene. It runs
// after SnowmanAvatar has posed the snowman each frame and shows what the round did to them:
//   * punches leave wounds where they landed: a dented, cracked crater in the snow with blood in it, which
//     moves with the body (more hits, more wounds)
//   * a torn-off arm is gone (stick and mitten), with a bloody stump at the shoulder
//   * blood from any gore close by stains them (BtmFx calls StainNearby), and stays for the round
//   * a web hit leaves sticky web on them while they're down
// It all clears when the player is back in the lobby for the next vote.

using System.Collections.Generic;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    [DefaultExecutionOrder(250)] // after SnowmanAvatar (200) poses the bones
    public class BtmSnowmanDamage : MonoBehaviour
    {
        static readonly List<BtmSnowmanDamage> all = new();
        static readonly List<MonsterAvatarView> monsters = new();

        public uint PlayerId { get; private set; }
        Transform body, head, armL, armR, handL, handR;
        Vector3 armLScale, armRScale, handLScale, handRScale;
        readonly List<GameObject> marks = new();
        GameObject stumpL, stumpR, web;
        BtmRound round;
        byte shownArms;
        float webUntil;

        public static void Track(MonsterAvatarView v) { if (v && !monsters.Contains(v)) monsters.Add(v); }
        public static void Untrack(MonsterAvatarView v) { monsters.Remove(v); }

        public void Init(uint id)
        {
            PlayerId = id;
            body = Find("Body"); head = Find("Head");
            armL = Find("Arm_L"); armR = Find("Arm_R"); handL = Find("Hand_L"); handR = Find("Hand_R");
            if (armL) armLScale = armL.localScale; if (armR) armRScale = armR.localScale;
            if (handL) handLScale = handL.localScale; if (handR) handRScale = handR.localScale;
            if (round) { round.OnPunched -= Punched; round.OnWebHit -= WebHit; round.OnLimbLost -= LimbLost; round.OnStateChanged -= StateChanged; }
            round = BtmRound.Instance;
            if (round)
            {
                round.OnPunched += Punched; round.OnWebHit += WebHit; round.OnLimbLost += LimbLost; round.OnStateChanged += StateChanged;
            }
            if (!all.Contains(this)) all.Add(this);
        }

        void OnDestroy()
        {
            all.Remove(this);
            if (round) { round.OnPunched -= Punched; round.OnWebHit -= WebHit; round.OnLimbLost -= LimbLost; round.OnStateChanged -= StateChanged; }
            ClearMarks();
            RestoreArms();
        }

        // ------------------------------------------------------------------ events
        void Punched(uint victim, Vector3 point, Vector3 push, int hits, bool elim, uint by)
        {
            if (victim != PlayerId || elim) return;
            Wound(point, PlayerSize.Current);
        }

        void WebHit(uint victim, Vector3 point, Vector3 push, int hits, bool elim, uint by)
        {
            if (victim != PlayerId || elim) return;
            Wound(point, PlayerSize.Current * 0.7f);
            webUntil = Time.time + (round ? round.settings.webKnockSeconds : 3f);
            if (!web && body)
            {
                web = new GameObject("Web");
                web.transform.SetParent(body, false);
                var mat = BtmUi.Fade(new Color(0.92f, 0.92f, 0.95f, 0.65f), 3001);
                float s = 1f / Mathf.Max(1e-4f, body.lossyScale.x) * PlayerSize.Current;
                for (int i = 0; i < 7; i++)
                {
                    var c = BtmUi.Shape(PrimitiveType.Cylinder, web.transform, "Strand", Vector3.zero, new Vector3(0.75f, 0.012f, 0.75f) * s, mat);
                    c.transform.position = body.position + Vector3.down * (0.1f + i * 0.12f) * PlayerSize.Current;
                    c.transform.rotation = Quaternion.Euler(Random.Range(-35f, 35f), Random.Range(0f, 360f), Random.Range(-35f, 35f));
                }
            }
        }

        void LimbLost(uint victim, bool left, Vector3 at, Vector3 dir, uint by)
        {
            if (victim != PlayerId) return;
            var arm = left ? armL : armR;
            Vector3 shoulder = arm ? arm.position : (head ? head.position : transform.position) + Vector3.down * 0.4f * PlayerSize.Current;
            BtmFx.LoseArm(shoulder, dir, PlayerSize.Current, body, PlayerId == BtmPlayers.LocalId);
        }

        void StateChanged(BtmRoundState old, BtmRoundState s)
        {
            var e = s.Find(PlayerId);
            bool fresh = !s.InRound || e == null || !e.InRound || (e.Role == BtmRole.Monster && e.LostArms == 0);
            if (fresh && (old.Phase != s.Phase || old.RoundId != s.RoundId)) { ClearMarks(); webUntil = 0f; }
        }

        // ------------------------------------------------------------------ marks
        /// A punch wound at the body surface nearest `point`.
        void Wound(Vector3 point, float size)
        {
            if (!body) return;
            Transform on = body;
            Vector3 eye = head ? head.position : body.position + Vector3.up * 0.5f * size;
            Vector3[] centers = { eye - Vector3.up * 0.02f * size, eye - Vector3.up * 0.42f * size, eye - Vector3.up * 0.92f * size };
            float[] radius = { 0.2f, 0.3f, 0.39f };
            int best = 1; float bd = float.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                float d = Mathf.Abs(Vector3.Distance(point, centers[i]) - radius[i] * size);
                if (d < bd) { bd = d; best = i; }
            }
            if (best == 0 && head) on = head;
            Vector3 n = point - centers[best];
            if (n.sqrMagnitude < 1e-6f) n = Vector3.forward;
            n.Normalize();
            Vector3 at = centers[best] + n * radius[best] * size * 0.97f;

            var w = new GameObject("Wound");
            w.layer = 2;
            w.transform.SetPositionAndRotation(at, Quaternion.LookRotation(n) * Quaternion.Euler(0, 0, Random.Range(0f, 360f)));
            w.transform.SetParent(on, true);
            var inv = new Vector3(1f / Mathf.Max(1e-4f, on.lossyScale.x), 1f / Mathf.Max(1e-4f, on.lossyScale.y), 1f / Mathf.Max(1e-4f, on.lossyScale.z));
            void Bit(PrimitiveType t, Vector3 p, Vector3 sc, Vector3 euler, Material m)
            {
                var b = GameObject.CreatePrimitive(t);
                Object.Destroy(b.GetComponent<Collider>());
                b.layer = 2;
                b.transform.SetParent(w.transform, false);
                b.transform.localPosition = Vector3.Scale(p * size, inv);
                b.transform.localRotation = Quaternion.Euler(euler);
                b.transform.localScale = Vector3.Scale(sc * size, inv);
                var r = b.GetComponent<Renderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var dark = BtmGore.Get(BtmGore.Mat.Dark);
            // crater rim (grey packed snow), the hole, blood in it, cracks out from it, a drip running down
            Bit(PrimitiveType.Sphere, Vector3.zero, new Vector3(0.17f, 0.15f, 0.04f), Vector3.zero, BtmUi.Flat(new Color(0.55f, 0.58f, 0.66f)));
            Bit(PrimitiveType.Sphere, new Vector3(0, 0, 0.006f), new Vector3(0.11f, 0.1f, 0.03f), Vector3.zero, BtmGore.Get(BtmGore.Mat.Flesh));
            Bit(PrimitiveType.Sphere, new Vector3(0.01f, -0.01f, 0.012f), new Vector3(0.07f, 0.06f, 0.02f), Vector3.zero, BtmGore.Get(BtmGore.Mat.Blood));
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f + Random.Range(-30f, 30f);
                var dir = Quaternion.Euler(0, 0, a) * Vector3.right;
                Bit(PrimitiveType.Cube, dir * 0.11f, new Vector3(0.09f + Random.value * 0.05f, 0.007f, 0.006f), new Vector3(0, 0, a), dark);
            }
            // the drip runs straight down the body (world down, in the wound's space)
            Vector3 downLocal = Quaternion.Inverse(w.transform.rotation) * Vector3.down;
            Vector3 dripPos = downLocal * 0.09f;
            Bit(PrimitiveType.Capsule, new Vector3(dripPos.x, dripPos.y, 0.004f), new Vector3(0.018f, 0.06f, 0.012f), new Vector3(0, 0, Mathf.Atan2(downLocal.y, downLocal.x) * Mathf.Rad2Deg + 90f), BtmGore.Get(BtmGore.Mat.Blood));
            marks.Add(w);
            if (marks.Count > 14) { if (marks[0]) Destroy(marks[0]); marks.RemoveAt(0); }
        }

        /// Blood from gore at `at` lands on everyone within `radius` (snowmen and monsters).
        public static void StainNearby(Vector3 at, float radius, float size)
        {
            foreach (var d in all)
            {
                if (!d || !d.body) continue;
                Vector3 c = d.head ? d.head.position - Vector3.up * 0.45f * size : d.body.position;
                float dist = Vector3.Distance(c, at);
                if (dist > radius || dist < 0.05f * size) continue; // (the victim themselves is torn apart anyway)
                int n = dist < radius * 0.5f ? 3 : 1;
                for (int i = 0; i < n; i++)
                {
                    Vector3 dir = (at - c).normalized;
                    dir = (dir + Random.insideUnitSphere * 0.6f).normalized;
                    var mark = BtmGore.StainOn(d.body, c + dir * 0.33f * size, c + dir * size, size);
                    if (mark) d.marks.Add(mark);
                }
            }
            for (int i = monsters.Count - 1; i >= 0; i--)
            {
                var m = monsters[i];
                if (!m) { monsters.RemoveAt(i); continue; }
                if (!m.Rig) continue;
                var chest = m.Rig.Chest;
                if (!chest) continue;
                Vector3 p = chest.position;
                for (int k = 0; k < 2; k++)
                {
                    var h = m.Rig.HandBone(k == 0);
                    if (h && Vector3.Distance(h.position, at) < radius) m.Stain(h.position, at, size);
                }
                if (Vector3.Distance(p, at) < radius * 1.5f) m.Stain(Vector3.Lerp(p, at, 0.3f), at, size);
            }
        }

        void ClearMarks()
        {
            foreach (var m in marks) if (m) Destroy(m);
            marks.Clear();
            if (stumpL) Destroy(stumpL);
            if (stumpR) Destroy(stumpR);
            if (web) Destroy(web);
            stumpL = stumpR = web = null;
        }

        void RestoreArms()
        {
            if (armL) armL.localScale = armLScale; if (armR) armR.localScale = armRScale;
            if (handL) handL.localScale = handLScale; if (handR) handR.localScale = handRScale;
        }

        // ------------------------------------------------------------------ every frame
        void LateUpdate()
        {
            if (!round) return;
            var s = round.State;
            var e = s.Find(PlayerId);
            byte arms = e != null && s.InRound && e.Role == BtmRole.Survivor ? e.LostArms : (byte)0;
            float size = PlayerSize.Current;
            // a lost arm: no stick, no mitten (SnowmanAvatar sets them again every frame, so this runs after it)
            if ((arms & 1) != 0) { if (armL) armL.localScale = Vector3.zero; if (handL) handL.localScale = Vector3.zero; }
            if ((arms & 2) != 0) { if (armR) armR.localScale = Vector3.zero; if (handR) handR.localScale = Vector3.zero; }
            if (arms != shownArms)
            {
                if ((shownArms & 1) != 0 && (arms & 1) == 0 && handL) handL.localScale = handLScale;
                if ((shownArms & 2) != 0 && (arms & 2) == 0 && handR) handR.localScale = handRScale;
                if ((arms & 1) != 0 && !stumpL && body) stumpL = BtmGore.Stump(body, armL ? armL.position : body.position, armL && head ? armL.position - (head.position - Vector3.up * 0.45f * size) : Vector3.left, size);
                if ((arms & 2) != 0 && !stumpR && body) stumpR = BtmGore.Stump(body, armR ? armR.position : body.position, armR && head ? armR.position - (head.position - Vector3.up * 0.45f * size) : Vector3.right, size);
                if ((arms & 1) == 0 && stumpL) { Destroy(stumpL); stumpL = null; }
                if ((arms & 2) == 0 && stumpR) { Destroy(stumpR); stumpR = null; }
                shownArms = arms;
            }
            if (web && Time.time > webUntil) { Destroy(web); web = null; }
        }

        Transform Find(string n) => FindDeep(transform, n);
        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n && !t.GetComponent<Renderer>()) return t;
            for (int i = 0; i < t.childCount; i++) { var r = FindDeep(t.GetChild(i), n); if (r) return r; }
            return null;
        }
    }
}
