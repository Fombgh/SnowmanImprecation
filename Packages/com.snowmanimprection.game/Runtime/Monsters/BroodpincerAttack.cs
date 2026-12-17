// Snowman Imprection - Broodpincer attack
// The spider's pincer strike: it plays "PincerStrike" (left pincer snaps shut at 0.53 s, right at 1.17 s).
// When either pincer snaps near a player, that player takes 100 damage (a fresh player has 100 health, so
// one strike kills unless they found health upgrades). Each strike hurts a player at most once.
// Damage goes through the shared DamageDealer, so health, knockback, death, the jumpscare and respawn all
// work like every other monster. Touching the spider's body does not hurt: only the pincers do.
//
// BroodpincerAI decides when to strike and tells every headset; each headset checks ITS OWN player
// against the pincers, so a hit counts once and dodging works for everyone.

using System.Collections;
using SnowmanImprection.Combat;
using UnityEngine;

namespace SnowmanImprection.Monsters
{
    [DisallowMultipleComponent]
    public class BroodpincerAttack : MonoBehaviour
    {
        [Header("Damage")]
        [Tooltip("Health taken by a pincer hit. Players start with 100.")]
        [Min(0f)] public float damage = 100f;
        [Tooltip("The DamageDealer that hands out the damage (added automatically if empty).")]
        public DamageDealer dealer;

        [Header("When it strikes")]
        [Tooltip("Strikes when the player is this close (metres, flat distance from its body).")]
        [Min(0.5f)] public float attackRange = 4.5f;
        [Tooltip("Seconds between strikes.")]
        [Min(0f)] public float cooldown = 1.4f;
        [Min(0f)] public float turnSpeed = 220f;

        [Header("The pincers")]
        [Tooltip("Seconds into the PincerStrike clip when each pincer snaps shut.")]
        public float[] snapTimes = { 0.53f, 1.17f };
        [Tooltip("A player this close to a snapping pincer is hit (metres).")]
        [Min(0.1f)] public float hitRadius = 2.2f;
        public Transform pincerLeft, pincerRight;

        [Header("Animation")]
        public MonsterClipPlayer clipPlayer;
        public Animation legacyAnimation;
        public string strikeClip = "PincerStrike";
        [Min(0f)] public float crossFade = 0.12f;

        public bool IsAttacking { get; private set; }
        public bool CanAttack => !IsAttacking && Time.time >= nextAttack;
        float nextAttack;

        void Reset() { FindParts(); }

        void Awake()
        {
            FindParts();
            if (!dealer) dealer = GetComponent<DamageDealer>() ?? gameObject.AddComponent<DamageDealer>();
            dealer.damagePerHit = damage;
            dealer.onlyWhenArmed = true; // the body doesn't hurt, only the pincers
            dealer.armed = false;
            dealer.secondsBetweenHits = Mathf.Min(dealer.secondsBetweenHits, 0.5f);
            if (string.IsNullOrEmpty(dealer.sourceName)) dealer.sourceName = "Broodpincer";
        }

        void OnValidate() { if (dealer) dealer.damagePerHit = damage; }

        void FindParts()
        {
            if (!clipPlayer) clipPlayer = GetComponent<MonsterClipPlayer>();
            if (!legacyAnimation) legacyAnimation = GetComponentInChildren<Animation>();
            if (!pincerLeft) pincerLeft = SlushcrawlerAttack.FindDeep(transform, "Pincer_L");
            if (!pincerRight) pincerRight = SlushcrawlerAttack.FindDeep(transform, "Pincer_R");
        }

        /// Strike now, on this headset. turn = this headset runs the AI and turns the spider to face the target.
        public void DrivenAttack(bool turn, PlayerStats target)
        {
            if (IsAttacking) return;
            StartCoroutine(Strike(turn ? target : null, PlayerStats.Local));
        }

        IEnumerator Strike(PlayerStats faceTarget, PlayerStats victim)
        {
            IsAttacking = true;
            float start = Time.time;
            float length = Play(strikeClip);
            if (length <= 0f) length = 1.9f;
            bool hit = false;
            int next = 0;
            while (Time.time - start < length)
            {
                float t = Time.time - start;
                if (faceTarget && t < 0.5f) // swing round to face them as the pincers come up
                {
                    var to = Vector3.ProjectOnPlane(SlushcrawlerAI.PointOf(faceTarget) - transform.position, transform.up);
                    if (to.sqrMagnitude > 0.0001f)
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to, transform.up), turnSpeed * Time.deltaTime);
                }
                if (snapTimes != null && next < snapTimes.Length && t >= snapTimes[next])
                {
                    var pincer = next % 2 == 0 ? pincerLeft : pincerRight;
                    next++;
                    if (!hit && victim && !victim.IsDead && Near(pincer, victim, out var at))
                    {
                        hit = true;
                        dealer.damagePerHit = damage;
                        dealer.HitPlayer(victim, at);
                    }
                }
                yield return null;
            }
            nextAttack = Time.time + cooldown;
            IsAttacking = false;
        }

        bool Near(Transform pincer, PlayerStats victim, out Vector3 at)
        {
            at = pincer ? pincer.position : transform.position + transform.forward * attackRange * 0.75f + transform.up * 1.5f;
            var head = SlushcrawlerAI.PointOf(victim);
            // the player's body runs from their head down about a metre
            var body = head + Vector3.down * 0.9f;
            var closest = ClosestOnSegment(at, head, body);
            return Vector3.Distance(at, closest) <= hitRadius;
        }

        static Vector3 ClosestOnSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
            return a + ab * t;
        }

        float Play(string clip)
        {
            if (clipPlayer && clipPlayer.Has(clip)) return clipPlayer.Play(clip, crossFade, loop: false, restart: true);
            if (legacyAnimation && legacyAnimation[clip] != null)
            {
                var st = legacyAnimation[clip];
                st.wrapMode = WrapMode.Once;
                legacyAnimation.CrossFade(clip, crossFade);
                return st.length;
            }
            return 0f;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, attackRange);
            if (pincerLeft) Gizmos.DrawWireSphere(pincerLeft.position, hitRadius);
            if (pincerRight) Gizmos.DrawWireSphere(pincerRight.position, hitRadius);
        }
    }
}
