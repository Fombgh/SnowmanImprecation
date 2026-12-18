// Snowman Imprection - Slushcrawler attack
// When the local player is in reach, the Slushcrawler plays its "Attack" clip (rears up and slams the
// severed arm down in front of it). Damage only happens when the slam lands (0.57 s into the clip) and
// only if the player is near where the mitten hits, so you can dodge it. Touching the body does not hurt.
// One slam kills (oneShot, on by default), whatever your health. With oneShot off it takes "damage".
// Damage is dealt through the shared DamageDealer, so health, knockback, death,
// the jumpscare and respawn all go through PlayerStats / PlayerDeath like every other monster.
//
// Works with either a legacy Animation component (glTFast's default import) or an Animator whose
// states are named after the clips ("Attack", "Idle", "Crawl").

using System.Collections;
using SnowmanImprection.Combat;
using UnityEngine;

namespace SnowmanImprection.Monsters
{
    [DisallowMultipleComponent]
    public class SlushcrawlerAttack : MonoBehaviour
    {
        [Header("Damage")]
        [Tooltip("A slam that lands kills you outright, even with health upgrades.")]
        public bool oneShot = true;
        [Tooltip("Health taken per slam when One Shot is off. Players start with 100.")]
        [Min(0f)] public float damage = 50f;
        [Tooltip("The DamageDealer that hands out the damage (added automatically if empty).")]
        public DamageDealer dealer;

        [Header("When it attacks")]
        [Tooltip("Starts an attack when the player is this close (metres, flat distance from its body).")]
        [Min(0.1f)] public float attackRange = 2.3f;
        [Tooltip("Only attacks players in front of it, within this angle either side.")]
        [Range(10f, 180f)] public float attackAngle = 70f;
        [Tooltip("Seconds between attacks.")]
        [Min(0f)] public float cooldown = 1.2f;
        [Tooltip("Turn to face the player before swinging.")]
        public bool turnToPlayer = true;
        [Min(0f)] public float turnSpeed = 240f;

        [Header("The slam")]
        [Tooltip("Seconds into the Attack clip when the arm hits the ground.")]
        [Min(0f)] public float slamTime = 0.57f;
        [Tooltip("The player is hit if within this distance of where the mitten lands (metres).")]
        [Min(0.1f)] public float hitRadius = 1.0f;
        [Tooltip("The bone at the end of the stolen arm (found by name if empty).")]
        public Transform slamPoint;

        [Header("Animation")]
        public Animation legacyAnimation;
        public Animator animator;
        [Tooltip("Plays the model's clips without an Animator Controller (Build Game Scene adds it).")]
        public MonsterClipPlayer clipPlayer;
        public string attackClip = "Attack";
        [Tooltip("Clip to go back to after attacking (Idle or Crawl).")]
        public string afterAttackClip = "Idle";
        [Min(0f)] public float crossFade = 0.12f;

        public bool IsAttacking { get; private set; }
        /// Not attacking and the cooldown is over.
        public bool CanAttack => !IsAttacking && Time.time >= nextAttack;
        /// Set by SlushcrawlerAI: it decides when to attack (and tells every headset), so this script
        /// doesn't start attacks by itself.
        [HideInInspector] public bool drivenByAI;
        float nextAttack;

        void Reset() { FindParts(); }

        void Awake()
        {
            FindParts();
            if (!dealer) dealer = GetComponent<DamageDealer>() ?? gameObject.AddComponent<DamageDealer>();
            dealer.damagePerHit = damage;
            dealer.instantKill = oneShot;
            dealer.onlyWhenArmed = true; // touching the body doesn't hurt: only the slam does
            dealer.armed = false;
            dealer.secondsBetweenHits = Mathf.Min(dealer.secondsBetweenHits, 0.5f);
            if (string.IsNullOrEmpty(dealer.sourceName)) dealer.sourceName = "Slushcrawler";
        }

        void Start() { Play(afterAttackClip); }

        void OnValidate() { if (dealer) { dealer.damagePerHit = damage; dealer.instantKill = oneShot; } }

        void FindParts()
        {
            if (!legacyAnimation) legacyAnimation = GetComponentInChildren<Animation>();
            if (!animator) animator = GetComponentInChildren<Animator>();
            if (!clipPlayer) clipPlayer = GetComponent<MonsterClipPlayer>();
            if (!slamPoint) slamPoint = FindDeep(transform, "SeveredHand");
        }

        void Update()
        {
            if (drivenByAI || IsAttacking || Time.time < nextAttack) return;
            var target = PlayerStats.Local;
            if (!target || target.IsDead) return;
            Vector3 to = Vector3.ProjectOnPlane(SlushcrawlerAI.PointOf(target) - transform.position, Vector3.up);
            if (to.magnitude > attackRange) return;
            if (!turnToPlayer && Vector3.Angle(transform.forward, to) > attackAngle) return;
            StartCoroutine(AttackRoutine(target, true, target));
        }

        /// Attack right now (for AI scripts), whoever is in front.
        public void AttackNow() { if (!IsAttacking) StartCoroutine(AttackRoutine(PlayerStats.Local, true, PlayerStats.Local)); }

        /// Attack started by SlushcrawlerAI on every headset. Only the headset running the AI turns the
        /// monster (the others see the turn through the network); each headset checks its OWN player
        /// against the slam, so a hit counts once and anyone standing there can be hit.
        public void DrivenAttack(bool turn, PlayerStats target)
        {
            if (IsAttacking) return;
            StartCoroutine(AttackRoutine(target, turn, PlayerStats.Local));
        }

        IEnumerator AttackRoutine(PlayerStats target, bool turn, PlayerStats victim)
        {
            IsAttacking = true;
            // swing round to face the player first
            if (turn && turnToPlayer && target)
            {
                float t = 0f;
                while (t < 0.6f && target)
                {
                    Vector3 to = Vector3.ProjectOnPlane(SlushcrawlerAI.PointOf(target) - transform.position, Vector3.up);
                    if (to.sqrMagnitude < 0.0001f || Vector3.Angle(transform.forward, to) < 8f) break;
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), turnSpeed * Time.deltaTime);
                    t += Time.deltaTime;
                    yield return null;
                }
            }

            float length = Play(attackClip);
            yield return new WaitForSeconds(slamTime);

            // the slam lands: hit the player if they are where the mitten came down
            if (victim && !victim.IsDead)
            {
                Vector3 hitAt = slamPoint ? slamPoint.position : transform.position + transform.forward * attackRange * 0.8f;
                Vector3 d = SlushcrawlerAI.PointOf(victim) - hitAt; d.y = 0f;
                if (d.magnitude <= hitRadius && SlushcrawlerAI.PointOf(victim).y - hitAt.y < 4.5f) dealer.HitPlayer(victim, hitAt);
            }

            yield return new WaitForSeconds(Mathf.Max(0f, length - slamTime));
            Play(afterAttackClip);
            nextAttack = Time.time + cooldown;
            IsAttacking = false;
        }

        float Play(string clip)
        {
            if (string.IsNullOrEmpty(clip)) return 0f;
            if (clipPlayer && clipPlayer.Has(clip))
                return clipPlayer.Play(clip, crossFade, loop: clip != attackClip, restart: clip == attackClip);
            if (legacyAnimation && legacyAnimation[clip] != null)
            {
                var st = legacyAnimation[clip];
                st.wrapMode = clip == attackClip ? WrapMode.Once : WrapMode.Loop;
                legacyAnimation.CrossFade(clip, crossFade);
                return st.length;
            }
            if (animator && animator.isActiveAndEnabled)
            {
                animator.CrossFadeInFixedTime(clip, crossFade);
                foreach (var c in animator.runtimeAnimatorController ? animator.runtimeAnimatorController.animationClips : new AnimationClip[0])
                    if (c.name == clip || c.name.EndsWith("|" + clip)) return c.length;
                return 1.4f;
            }
            return 1.4f;
        }

        internal static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var r = FindDeep(c, name); if (r) return r; }
            return null;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, attackRange);
            if (slamPoint) Gizmos.DrawWireSphere(slamPoint.position, hitRadius);
        }
    }
}
