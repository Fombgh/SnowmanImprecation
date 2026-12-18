// Snowman Imprection - Be the Monster: the monster's hands (on your headset, while you are the monster)
// Your real hands are the weapons. This watches them and sends claims to the round's host (BtmRound), which
// checks them before anything happens:
//   PUNCH   swing a hand into a survivor fast enough (Monster Definition: punchSpeed). Slow touches don't
//           count, a hand has to leave the body before it can hit again, and each survivor can only be hit
//           once per knock-down. 3 punches eliminate.
//   GRAB    squeeze the grip with a hand touching a survivor: you hold them (they go where your hand goes).
//           Open the hand to let go: they're thrown with your hand's speed.
//   FINISHERS while holding someone:
//           - LIMB: grab their upper body / arm with your other hand and pull your hands apart: the arm nearer
//             your free hand stretches off (they live on without it; a survivor with no arms left is torn in two)
//           - HEAD: grab their head with your other hand and pull: the neck stretches and the head comes off
//           - HALVES: grab their lower body with your other hand and pull: they split down the middle
//           Everyone sees the stretch while you pull (BtmCarnage), and the snap when it goes.
//           - FULL BODY: slam the holding hand down hard into the ground
//           (no headset: keys 1 / 2 / 3)
//   DOORS   punch a closed blast door: harder punches do more damage; it bursts open in the end.
// The controllers' own speed is used (the mittens stop at walls, so their speed drops to 0 on impact).

using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    [DefaultExecutionOrder(60)]
    public class MonsterHands : MonoBehaviour
    {
        [Tooltip("Grip above this grabs, below Release At lets go (0..1).")]
        [Range(0, 1)] public float grabAt = 0.7f, releaseAt = 0.35f;
        [Tooltip("How far outside a survivor's body your hand can be and still grab (snowman heights).")]
        public float grabReach = 0.22f;
        [Tooltip("Hand radius for punches (snowman heights).")]
        public float handRadius = 0.1f;
        [Tooltip("How far your hands must move apart while both hold a survivor to tear (snowman heights).")]
        public float tearDistance = 0.6f;
        [Tooltip("Downward hand speed for the slam finisher (m/s, real size).")]
        public float slamSpeed = 3.2f;
        [Tooltip("Seconds before the same survivor can be punched again by you (the host also checks).")]
        public float punchCooldown = 0.6f;

        class Hand
        {
            public bool left;
            public Transform controller, visual;
            public readonly Vector3[] pos = new Vector3[6];
            public readonly float[] time = new float[6];
            public int idx;
            public Vector3 velocity;
            public float grip;
            public bool gripping, wasGripping;
            public uint inside;        // survivor this hand is inside right now (punch latch)
            public int doorInside = -1;
            public Vector3 Pos => visual ? visual.position : controller.position;
        }

        readonly Hand left = new() { left = true }, right = new() { left = false };
        BtmLocalPlayer me;
        BtmRound round;
        uint pendingGrab; float pendingGrabUntil;
        ElimStyle tearStyle; bool tearLeft;
        bool tearing, tearHead, finisherSent; float tearStart, releaseSentAt = -9f;
        readonly System.Collections.Generic.Dictionary<uint, float> punchedAt = new();
        readonly System.Collections.Generic.Dictionary<int, float> doorAt = new();

        void Start()
        {
            me = GetComponent<BtmLocalPlayer>();
            round = BtmRound.Instance;
            var loco = me ? me.Loco : null;
            if (!loco) { enabled = false; return; }
            left.controller = loco.leftController; left.visual = loco.leftHandVisual;
            right.controller = loco.rightController; right.visual = loco.rightHandVisual;
        }

        void Update()
        {
            if (!round || !me) return;
            Track(left); Track(right);
            var s = round.State;
            var mine = s.Find(BtmPlayers.LocalId);
            if (mine == null || mine.Role != BtmRole.Monster || s.Phase != BtmPhase.Hunt || mine.Eliminated || mine.Disguised)
            {
                tearing = false; pendingGrab = 0;
                return;
            }
            float size = Player.PlayerSize.Current;
            var def = round.MonsterOf(BtmPlayers.LocalId);
            var holding = HeldVictim(s);
            Hand holdHand = holding != null ? (holding.HeldHand == 0 ? left : right) : null;

            if (holding != null) Holding(holding, holdHand, holdHand == left ? right : left, size);
            else
            {
                tearing = false; finisherSent = false;
                if (pendingGrab != 0 && Time.time > pendingGrabUntil) pendingGrab = 0;
                TryGrab(left, s, size);
                if (pendingGrab == 0) TryGrab(right, s, size);
            }
            Punches(left, s, size, def, holdHand);
            Punches(right, s, size, def, holdHand);
            Doors(left, size, def);
            Doors(right, size, def);
        }

        void Track(Hand h)
        {
            if (!h.controller) return;
            h.idx = (h.idx + 1) % h.pos.Length;
            h.pos[h.idx] = h.controller.position;
            h.time[h.idx] = Time.time;
            int old = (h.idx + 3) % h.pos.Length; // 3 frames back
            float dt = h.time[h.idx] - h.time[old];
            h.velocity = dt > 0.0001f && h.time[old] > 0f ? (h.pos[h.idx] - h.pos[old]) / dt : Vector3.zero;
            h.wasGripping = h.gripping;
            h.grip = BtmInput.Grip(h.left);
            h.gripping = h.gripping ? h.grip > releaseAt : h.grip >= grabAt;
        }

        BtmPlayerEntry HeldVictim(BtmRoundState s)
        {
            foreach (var p in s.Players) if (p.HeldBy == BtmPlayers.LocalId && p.AliveSurvivor) return p;
            return null;
        }

        // ------------------------------------------------------------------ grab
        void TryGrab(Hand h, BtmRoundState s, float size)
        {
            if (pendingGrab != 0 || !h.gripping || h.wasGripping) return;
            uint best = 0; float bestD = float.MaxValue;
            foreach (var p in s.Players)
            {
                if (!p.AliveSurvivor || p.HeldBy != 0 || !BtmPlayers.TryGetPose(p.Id, out var head, out _, out _)) continue;
                BtmPlayers.BodyCapsule(head, out var a, out var b, out float rad);
                float d = BtmPlayers.DistanceToSegment(h.Pos, a, b) - rad;
                if (d < grabReach * size && d < bestD) { bestD = d; best = p.Id; }
            }
            if (best == 0) return;
            pendingGrab = best; pendingGrabUntil = Time.time + 0.6f;
            round.ClaimGrab(best, h.left);
            BtmUi.Buzz(h.left, 0.6f, 0.12f);
        }

        // ------------------------------------------------------------------ holding + finishers
        void Holding(BtmPlayerEntry victim, Hand hold, Hand other, float size)
        {
            pendingGrab = 0;
            if (!hold.gripping)
            {
                if (Time.time - releaseSentAt > 0.5f)
                {
                    releaseSentAt = Time.time;
                    round.ClaimRelease(Vector3.ClampMagnitude(hold.velocity, 12f * size));
                }
                tearing = false;
                return;
            }
            if (finisherSent) return;

            if (BtmInput.DebugFinisherPressed) { BtmInput.DebugFinisherPressed = false; Finish(BtmInput.DebugFinisher, Vector3.up, ArmNearest(victim, other.Pos)); return; }

            // slam: the holding hand driven down hard, close to the ground
            if (hold.velocity.y < -slamSpeed * size &&
                Physics.Raycast(hold.Pos, Vector3.down, out _, 0.9f * size, me.Loco.climbableLayers, QueryTriggerInteraction.Ignore))
            {
                Finish(ElimStyle.Body, Vector3.down, true);
                return;
            }

            // tear: the free hand grabs the survivor too, then both hands pull apart
            if (!BtmPlayers.TryGetPose(victim.Id, out var head, out _, out _)) return;
            if (!tearing && other.gripping && !other.wasGripping)
            {
                BtmPlayers.BodyCapsule(head, out var a, out var b, out float rad);
                if (BtmPlayers.DistanceToSegment(other.Pos, a, b) - rad < grabReach * size * 1.5f)
                {
                    tearing = true;
                    tearHead = Vector3.Distance(other.Pos, head) < 0.42f * size;
                    float along = Vector3.Dot(other.Pos - a, b - a) / Mathf.Max(1e-6f, (b - a).sqrMagnitude);
                    tearStyle = tearHead ? ElimStyle.Head : along > 0.55f ? ElimStyle.Body : ElimStyle.Limb;
                    tearLeft = ArmNearest(victim, other.Pos);
                    tearStart = Vector3.Distance(hold.Pos, other.Pos);
                    round.ClaimPull(tearStyle, tearLeft, true);
                    BtmUi.Buzz(other.left, 0.5f, 0.1f);
                }
            }
            if (tearing && !other.gripping) { tearing = false; round.ClaimPull(tearStyle, tearLeft, false); }
            if (tearing)
            {
                float apart = Vector3.Distance(hold.Pos, other.Pos) - tearStart;
                float k = Mathf.Clamp01(apart / (tearDistance * size));
                BtmUi.Buzz(other.left, 0.15f + k * 0.6f, 0.02f); // it gets harder (and buzzier) the further it stretches
                BtmUi.Buzz(hold.left, k * 0.4f, 0.02f);
                if (apart > tearDistance * size)
                    Finish(tearStyle, (other.Pos - hold.Pos).normalized, tearLeft);
            }
        }

        /// Which of the survivor's arms is nearer `p` (true = their left).
        static bool ArmNearest(BtmPlayerEntry v, Vector3 p)
        {
            if (!BtmPlayers.TryGetPose(v.Id, out var head, out var l, out var r)) return true;
            // the stick arms run from the shoulders to the hands: compare with the middle of each arm
            Vector3 sh = head - Vector3.up * 0.4f * Player.PlayerSize.Current;
            bool left = (Vector3.Lerp(sh, l, 0.5f) - p).sqrMagnitude <= (Vector3.Lerp(sh, r, 0.5f) - p).sqrMagnitude;
            if (v.LostArm(left)) left = !left;
            return left;
        }

        void Finish(ElimStyle style, Vector3 dir, bool leftArm)
        {
            finisherSent = true;
            tearing = false;
            round.ClaimExecute(style, dir, leftArm);
            BtmUi.Buzz(null, 1f, 0.3f);
        }

        // ------------------------------------------------------------------ punches
        void Punches(Hand h, BtmRoundState s, float size, MonsterDefinition def, Hand holdHand)
        {
            if (h == holdHand || h.gripping) { h.inside = 0; return; }
            float need = (def != null ? def.punchSpeed : 2.2f) * size;
            uint nowInside = 0;
            foreach (var p in s.Players)
            {
                if (!p.AliveSurvivor || !BtmPlayers.TryGetPose(p.Id, out var head, out _, out _)) continue;
                BtmPlayers.BodyCapsule(head, out var a, out var b, out float rad);
                Vector3 hp = h.Pos;
                float d = BtmPlayers.DistanceToSegment(hp, a, b);
                if (d > rad + handRadius * size) continue;
                nowInside = p.Id;
                if (h.inside == p.Id) break; // still in from the last hit: one contact counts once
                if (p.HeldBy != 0 || Time.time < p.KnockedUntil) break;
                if (punchedAt.TryGetValue(p.Id, out var t) && Time.time - t < punchCooldown) break;
                float speed = h.velocity.magnitude;
                Vector3 toBody = BtmPlayers.ClosestOnSegment(hp, a, b) - (hp - h.velocity * 0.05f);
                if (speed < need || Vector3.Dot(h.velocity, toBody) <= 0f) break; // too slow, or moving away
                punchedAt[p.Id] = Time.time;
                round.ClaimPunch(p.Id, h.left, hp, h.velocity);
                BtmUi.Buzz(h.left, 1f, 0.12f);
                break;
            }
            h.inside = nowInside;
        }

        // ------------------------------------------------------------------ doors
        void Doors(Hand h, float size, MonsterDefinition def)
        {
            int nowInside = -1;
            var doors = round.Doors;
            for (int i = 0; i < doors.Count; i++)
            {
                var door = doors[i];
                if (!door || round.DoorStateOf(i) != DoorState.Closed) continue;
                var bounds = door.SlabBounds;
                if (bounds.SqrDistance(h.Pos) > (0.2f * size) * (0.2f * size)) continue;
                nowInside = i;
                if (h.doorInside == i) break;
                if (doorAt.TryGetValue(i, out var t) && Time.time - t < 0.3f) break;
                float speed = h.velocity.magnitude / size;
                float need = def != null ? def.punchSpeed : 2.2f;
                if (speed < need) break;
                int strength = speed < need * 1.6f ? 1 : speed < need * 2.4f ? 2 : 3;
                doorAt[i] = Time.time;
                round.ClaimDoorHit(i, strength, bounds.ClosestPoint(h.Pos), h.velocity.normalized);
                BtmUi.Buzz(h.left, 1f, 0.15f);
                break;
            }
            h.doorInside = nowInside;
        }
    }
}
