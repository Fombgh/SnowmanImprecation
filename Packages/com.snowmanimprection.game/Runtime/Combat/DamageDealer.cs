// Snowman Imprection - damage dealer (the "hit" script)
// Put this on anything that hurts players: a monster's hands/jaws/body, a sword, spikes, a trap.
// It needs a Collider on the same object (or set "Hit Colliders" on a child). Tick "Is Trigger"
// on it if the monster should pass through players, leave it off for solid hits.
//
// Every number is editable in the Inspector: damage per hit, time between hits, knockback,
// one-hit kill, and whether it only hurts while "armed" (turn Armed on/off from an attack
// animation event or AI script so a monster only hurts while actually swinging).
//
// Multiplayer: each headset checks only ITS OWN player against the monster (the monster's
// position is synced to everyone), so a hit is counted once, by the person who got hit.
// Scripted hits (AI says "bite now") can call HitPlayer(stats) on any headset; a hit on a remote
// player is sent to that player's headset.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace SnowmanImprection.Combat
{
    public class DamageDealer : MonoBehaviour
    {
        [Header("Damage")]
        [Tooltip("Health taken away per hit. Players start with 100 (PlayerStats.startingHealth), more with upgrades.")]
        [Min(0f)] public float damagePerHit = 25f;
        [Tooltip("Kill in one hit, whatever the damage number says.")]
        public bool instantKill = false;
        [Tooltip("Name shown as the killer (empty = the monster's name).")]
        public string sourceName = "";

        [Header("When a hit happens")]
        [Tooltip("Hit once when touching starts, or keep hitting every 'Seconds Between Hits' while touching.")]
        public HitMode hitMode = HitMode.EveryIntervalWhileTouching;
        [Tooltip("Seconds before the same player can be hit by this again.")]
        [Min(0.05f)] public float secondsBetweenHits = 1f;
        [Tooltip("Only hurts while Armed is on. Turn it on/off from attack animation events (SetArmed) or AI.")]
        public bool onlyWhenArmed = false;
        [Tooltip("Current armed state (used when 'Only When Armed' is ticked).")]
        public bool armed = true;

        [Header("Knockback")]
        [Tooltip("Speed (m/s) the player is knocked away from the hit.")]
        [Min(0f)] public float knockback = 3f;
        [Tooltip("Extra upward speed added to the knockback.")]
        [Min(0f)] public float knockbackUp = 1.5f;

        [Header("Jumpscare")]
        [Tooltip("What jumps at the player's face if this hit kills them. Empty = a copy of this monster (see MonsterRoot).")]
        public GameObject jumpscareModel;
        [Tooltip("Scream played with the jumpscare. Empty = PlayerDeath's default sound.")]
        public AudioClip jumpscareSound;

        [Header("What counts as touching")]
        [Tooltip("Off: only the player's body counts. On: touching it with a mitten hurts too.")]
        public bool handsCountAsHits = false;

        [Header("Optional")]
        [Tooltip("Extra colliders that count as this weapon (e.g. both hands). Empty = colliders on this object.")]
        public Collider[] hitColliders;
        public UnityEvent<PlayerStats> onHitPlayer;

        public enum HitMode { OnceWhenTouchStarts, EveryIntervalWhileTouching }

        readonly Dictionary<PlayerStats, float> nextHit = new();

        void Awake()
        {
            if (hitColliders != null)
                foreach (var c in hitColliders)
                    if (c && c.gameObject != gameObject && !c.GetComponent<DamageRelay>())
                        c.gameObject.AddComponent<DamageRelay>().owner = this;
        }

        public void SetArmed(bool on) => armed = on;
        public void Arm() => armed = true;
        public void Disarm() => armed = false;

        public string SourceName => string.IsNullOrEmpty(sourceName) ? MonsterRoot.name : sourceName;

        /// The whole monster this belongs to: the highest parent with an Animator or NetEntity, else this object.
        public GameObject MonsterRoot
        {
            get
            {
                Transform best = transform;
                for (var t = transform; t != null; t = t.parent)
                    if (t.GetComponent<Animator>() || t.GetComponent<SnowmanImprection.Net.NetEntity>()) best = t;
                return best.gameObject;
            }
        }

        // ---- contact (Unity physics) ----
        void OnTriggerEnter(Collider other) => Touch(other, true);
        void OnTriggerStay(Collider other) => Touch(other, false);
        void OnCollisionEnter(Collision c) => Touch(c.collider, true);
        void OnCollisionStay(Collision c) => Touch(c.collider, false);

        internal void Touch(Collider other, bool justStarted)
        {
            if (!enabled || (onlyWhenArmed && !armed)) return;
            var stats = other.GetComponentInParent<PlayerStats>();
            if (stats == null || !stats.IsLocal) return; // each headset only checks its own player
            if (!handsCountAsHits && other.transform != stats.transform) return; // body collider sits on the rig root
            if (hitMode == HitMode.OnceWhenTouchStarts && !justStarted) return;
            HitPlayer(stats, other.ClosestPoint(transform.position));
        }

        /// Hit a player now (respects the cooldown). Use from AI / animation events for scripted attacks.
        public bool HitPlayer(PlayerStats stats) => HitPlayer(stats, stats ? stats.transform.position : Vector3.zero);

        public bool HitPlayer(PlayerStats stats, Vector3 point)
        {
            if (stats == null || stats.IsDead) return false;
            if (nextHit.TryGetValue(stats, out var t) && Time.time < t) return false;
            nextHit[stats] = Time.time + secondsBetweenHits;

            Vector3 away = Vector3.ProjectOnPlane(stats.transform.position - transform.position, Vector3.up);
            away = away.sqrMagnitude > 0.0001f ? away.normalized : -transform.forward;
            var hit = new DamageInfo
            {
                amount = damagePerHit,
                instantKill = instantKill,
                source = SourceName,
                point = point,
                push = away * knockback + Vector3.up * knockbackUp,
            };

            hit.dealer = this;
            stats.TakeDamage(hit); // a remote player's hit goes to their headset
            onHitPlayer?.Invoke(stats);
            return true;
        }

        void OnDisable() => nextHit.Clear();
    }
}
