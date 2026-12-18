// Snowman Imprection - Be the Monster: damage you can see on a snowman
// BtmRound puts this on every snowman (yours and the other players') in the Be the Monster scene. It runs
// after SnowmanAvatar has posed the snowman each frame and shows what the round did to them:
//   * punches cave the snowman in where they landed: the snow itself is dented (BtmSnowmanMesh), deeper with
//     every hit, no stickers or cracks floating in front of anyone
//   * both arms gone for 20 seconds: they grow back (the round decides; this shows them springing back out
//     of the shoulders in a puff of snow)
//   * the coal eyes bulge with how loud they talk (BtmSnowmanMesh)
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
            mesh = BtmSnowmanMesh.For(GetComponent<SnowmanAvatar>(), id, id == BtmPlayers.LocalId);
        }

        BtmSnowmanMesh mesh;
        readonly float[] regrowAt = { -9f, -9f };
        const float RegrowSeconds = 0.9f;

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
            Wound(point, PlayerSize.Current, push);
        }

        void WebHit(uint victim, Vector3 point, Vector3 push, int hits, bool elim, uint by)
        {
            if (victim != PlayerId || elim) return;
            Wound(point, PlayerSize.Current * 0.7f, push);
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
            BtmFx.LoseArm(shoulder, dir, PlayerSize.Current, body, PlayerId == BtmPlayers.LocalId, PlayerId, left, by);
        }

        void StateChanged(BtmRoundState old, BtmRoundState s)
        {
            var e = s.Find(PlayerId);
            bool fresh = !s.InRound || e == null || !e.InRound || (e.Role == BtmRole.Monster && e.LostArms == 0);
            if (fresh && (old.Phase != s.Phase || old.RoundId != s.RoundId)) { ClearMarks(); webUntil = 0f; }
        }

        // ------------------------------------------------------------------ marks
        /// A punch caves the snow in where it landed (harder punches, deeper dents).
        void Wound(Vector3 point, float size, Vector3 push = default)
        {
            if (!body) return;
            Vector3 c = head ? head.position - Vector3.up * 0.45f * PlayerSize.Current : body.position;
            if (push.sqrMagnitude < 1e-4f) push = c - point;
            float strength = Mathf.Clamp01(push.magnitude / (6f * PlayerSize.Current));
            if (mesh) mesh.Dent(point, push, Mathf.Max(0.35f, strength) * Mathf.Clamp01(size / PlayerSize.Current));
            BtmFx.SnowPuff(point, -push.normalized, 0.5f * PlayerSize.Current); // packed snow knocked loose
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
            if (mesh) mesh.Restore();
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
                // an arm came back (both were gone for 20 s): it springs out of the shoulder
                for (int k = 0; k < 2; k++)
                {
                    int bit = 1 << k;
                    if ((shownArms & bit) != 0 && (arms & bit) == 0 && s.InRound)
                    {
                        regrowAt[k] = Time.time;
                        var a = k == 0 ? armL : armR;
                        if (a)
                        {
                            BtmFx.SnowPuff(a.position, a.position - (head ? head.position : body.position), size);
                            Audio.GameSounds.PlayAt(Audio.GameSounds.Get("Btm_Frost"), a.position, 0.5f, 2f * size, 20f * size, 1.4f);
                        }
                    }
                }
                if ((shownArms & 1) != 0 && (arms & 1) == 0 && handL) handL.localScale = handLScale;
                if ((shownArms & 2) != 0 && (arms & 2) == 0 && handR) handR.localScale = handRScale;
                if ((arms & 1) != 0 && !stumpL && body) stumpL = BtmGore.Stump(body, armL ? armL.position : body.position, armL && head ? armL.position - (head.position - Vector3.up * 0.45f * size) : Vector3.left, size);
                if ((arms & 2) != 0 && !stumpR && body) stumpR = BtmGore.Stump(body, armR ? armR.position : body.position, armR && head ? armR.position - (head.position - Vector3.up * 0.45f * size) : Vector3.right, size);
                if ((arms & 1) == 0 && stumpL) { Destroy(stumpL); stumpL = null; }
                if ((arms & 2) == 0 && stumpR) { Destroy(stumpR); stumpR = null; }
                shownArms = arms;
            }
            if (web && Time.time > webUntil) { Destroy(web); web = null; }
            // regrowing arms: an elastic pop from nothing (overshoots a little, settles)
            for (int k = 0; k < 2; k++)
            {
                float t = (Time.time - regrowAt[k]) / RegrowSeconds;
                if (t < 0f || t > 1.2f) continue;
                float g = t >= 1f ? 1f : Mathf.Max(0f, 1f - Mathf.Exp(-5f * t) * Mathf.Cos(t * 11f));
                var a = k == 0 ? armL : armR; var h = k == 0 ? handL : handR;
                if (a) a.localScale *= g;
                if (h) h.localScale = (k == 0 ? handLScale : handRScale) * g;
            }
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
