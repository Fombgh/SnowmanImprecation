// Snowman Imprection - the pickaxe as a weapon
// Swing the shop's pickaxe into a monster and the prong that touches it does `damage` (10). The headset holding
// the pickaxe finds the spot on the monster's skin, then the hit goes through the network: the monster's owner
// takes the health off (MonsterHealth), and every headset sees it flinch and get a wound hole there
// (MonsterHitReaction). Each monster can be hit once per `hitCooldown`, and only by a real swing, not by
// resting the pickaxe against it. It also mines ores (OreNode): one hit counts as one break.

using System.Collections.Generic;
using SnowmanImprection.Lobby;
using SnowmanImprection.Mining;
using SnowmanImprection.Monsters;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.Combat
{
    [RequireComponent(typeof(Grabbable))]
    [DefaultExecutionOrder(120)] // after Grabbable has moved it into the hand and MonsterHitReaction has posed the monsters
    public class PickaxeWeapon : MonoBehaviour
    {
        [Tooltip("Damage per hit.")]
        public float damage = 10f;
        [Tooltip("The prong tip must move at least this fast (m/s, scaled by player size) to count as a hit.")]
        public float minSwingSpeed = 1.2f;
        [Tooltip("Seconds before the same monster can be hit again.")]
        public float hitCooldown = 0.35f;
        [Tooltip("Optional: points that hurt (prong tips). Empty = worked out from the model.")]
        public Transform[] hitPoints;
        [Tooltip("How hard the controller buzzes on a hit.")]
        [Range(0, 1)] public float hitBuzz = 0.8f;

        Grabbable grab;
        Vector3[] localPoints;
        Vector3[] prev, cur;
        bool hadPrev;
        readonly Dictionary<MonsterHitReaction, float> lastHit = new();
        readonly Dictionary<OreNode, float> lastOreHit = new();

        void Awake()
        {
            grab = GetComponent<Grabbable>();
            localPoints = hitPoints != null && hitPoints.Length > 0 ? null : PointsFromModel();
            int n = localPoints != null ? localPoints.Length : hitPoints.Length;
            prev = new Vector3[n]; cur = new Vector3[n];
        }

        /// The two prong tips and the middle of each prong, from the model's bounds: the prongs run along the axis
        /// whose bounds are widest on both sides of the grip, and the head is at the far end of the handle.
        Vector3[] PointsFromModel()
        {
            var mf = GetComponentInChildren<MeshFilter>();
            if (!mf || !mf.sharedMesh) return new[] { new Vector3(0, 0.6f, 0) };
            Bounds b = mf.sharedMesh.bounds;
            Vector3 min = b.min, max = b.max;
            int prong = 0; float bestSym = -1f;
            for (int a = 0; a < 3; a++) { float sym = Mathf.Min(Mathf.Abs(min[a]), Mathf.Abs(max[a])); if (sym > bestSym) { bestSym = sym; prong = a; } }
            int handle = -1; float bestLen = -1f;
            for (int a = 0; a < 3; a++) { if (a == prong) continue; float len = max[a] - min[a]; if (len > bestLen) { bestLen = len; handle = a; } }
            float far = Mathf.Abs(max[handle]) >= Mathf.Abs(min[handle]) ? max[handle] : min[handle];
            float inward = -Mathf.Sign(far);
            float half = bestSym;
            Vector3 head = Vector3.zero; head[handle] = far + inward * 0.17f * half;
            Vector3 tipA = head; tipA[prong] = max[prong]; tipA[handle] = far + inward * 0.49f * half;
            Vector3 tipB = tipA; tipB[prong] = min[prong];
            var pts = new[] { tipA, tipB, Vector3.Lerp(head, tipA, 0.5f), Vector3.Lerp(head, tipB, 0.5f) };
            for (int i = 0; i < pts.Length; i++) pts[i] = transform.InverseTransformPoint(mf.transform.TransformPoint(pts[i]));
            return pts;
        }

        KeyPresser HoldingHand()
        {
            KeyPresser best = null; float bd = float.MaxValue;
            foreach (var k in FindObjectsOfType<KeyPresser>())
            {
                if (k.isLeftHand != grab.IsHeldLeft) continue;
                float d = (k.transform.position - transform.position).sqrMagnitude;
                if (d < bd) { bd = d; best = k; }
            }
            return best;
        }

        Vector3 Point(int i) => localPoints != null ? transform.TransformPoint(localPoints[i]) : (hitPoints[i] ? hitPoints[i].position : transform.position);

        void LateUpdate()
        {
            if (!grab.IsHeld) { hadPrev = false; return; }
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            float fastest = 0f;
            for (int i = 0; i < cur.Length; i++)
            {
                cur[i] = Point(i);
                if (hadPrev) fastest = Mathf.Max(fastest, (cur[i] - prev[i]).magnitude / dt);
            }
            if (hadPrev && fastest >= minSwingSpeed * PlayerSize.Current) TryHit(fastest);
            for (int i = 0; i < cur.Length; i++) prev[i] = cur[i];
            hadPrev = true;
        }

        void TryHit(float speed)
        {
            float size = PlayerSize.Current;
            var monsters = MonsterHitReaction.All;
            for (int m = monsters.Count - 1; m >= 0; m--)
            {
                var mon = monsters[m];
                if (!mon || !mon.CanBeHit) continue;
                if (lastHit.TryGetValue(mon, out float t) && Time.time - t < hitCooldown) continue;
                if (!mon.TestSweep(prev, cur, 0.03f * size, 0.25f * size, out var hit)) continue;

                lastHit[mon] = Time.time;
                Vector3 dir = cur[hit.sample] - prev[hit.sample];
                if (dir.sqrMagnitude < 1e-8f) dir = -hit.normal;
                if (mon.Health) mon.Health.Damage(damage);
                mon.SendHit(hit, dir, Mathf.Clamp(speed / (4f * size), 0.5f, 1.4f));
                var hand = HoldingHand();
                if (hand) hand.Buzz(hitBuzz, 0.08f);
            }

            // Ores in the mines: only the pickaxe can break them (each hit counts once per hitCooldown).
            var ores = OreNode.All;
            for (int o = ores.Count - 1; o >= 0; o--)
            {
                var ore = ores[o];
                if (!ore) continue;
                if (lastOreHit.TryGetValue(ore, out float t) && Time.time - t < hitCooldown) continue;
                if (!ore.TestSweep(prev, cur, 0.06f * size, out var point)) continue;
                lastOreHit[ore] = Time.time;
                ore.Hit(point);
                var hand = HoldingHand();
                if (hand) hand.Buzz(hitBuzz, 0.06f);
            }
        }
    }
}
