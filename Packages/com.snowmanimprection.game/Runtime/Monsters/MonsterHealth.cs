// Snowman Imprection - monster health
// Health for a networked monster (the Slushcrawler starts with 20, the Broodpincer 150; the pickaxe does 10). Weapons call Damage() on any
// headset; the hit is sent to the headset that runs the monster, which subtracts it and tells everyone.
// At 0 every headset plays the Death clip, the AI and attack stop, and after a few seconds it disappears.
//
// For weapons: GetComponentInParent<MonsterHealth>()?.Damage(amount) on whatever you hit.

using System;
using SnowmanImprection.Net;
using UnityEngine;
using UnityEngine.Events;

namespace SnowmanImprection.Monsters
{
    [RequireComponent(typeof(NetEntity))]
    [DisallowMultipleComponent]
    public class MonsterHealth : MonoBehaviour, INetEntityState, INetEntityEvents
    {
        [Min(1f)] public float maxHealth = 20f;
        [Tooltip("Clip played when it dies.")]
        public string deathClip = "Death";
        [Tooltip("Seconds after dying before it disappears (0 = stays as a corpse).")]
        [Min(0f)] public float removeAfter = 6f;
        [Tooltip("Destroy it when removed (spawned zombies) instead of just hiding it.")]
        public bool destroyWhenRemoved;

        [Header("Live (read only)")]
        [SerializeField] float health;
        [SerializeField] bool dead;

        public float Health => health;
        public float Health01 => maxHealth > 0 ? Mathf.Clamp01(health / maxHealth) : 0f;
        public bool IsDead => dead;

        /// (amount, fromPeer) on the owner headset when a hit lands.
        public event Action<float, uint> OnDamaged;
        /// On every headset when it dies.
        public event Action<MonsterHealth> OnDied;
        public UnityEvent onDied;

        const byte EvDamage = 20, EvDied = 21;

        NetEntity net;

        void Awake()
        {
            net = GetComponent<NetEntity>();
            health = maxHealth;
        }

        /// Hurt the monster. Works on any headset (sent to the one running it).
        public void Damage(float amount)
        {
            if (dead || amount <= 0f) return;
            net.SendEventToOwner(EvDamage, w => w.F32(amount));
        }

        /// Kill it straight away (any headset).
        public void Kill() => Damage(health + 1f);

        public void WriteState(NetWriter w) { w.F32(health); w.Bool(dead); }

        public void ReadState(NetReader r)
        {
            health = r.F32();
            bool d = r.Bool();
            if (d && !dead) Die(); // joined late or missed the event
        }

        public void OnNetEvent(uint fromPeer, byte eventId, NetReader r)
        {
            if (eventId == EvDamage)
            {
                if (!net.IsOwner || dead) return;
                float amount = r.F32();
                health = Mathf.Max(0f, health - amount);
                OnDamaged?.Invoke(amount, fromPeer);
                if (health <= 0f) net.SendEventToAll(EvDied);
            }
            else if (eventId == EvDied && !dead) Die();
        }

        void Die()
        {
            dead = true; health = 0f;
            var ai = GetComponent<SlushcrawlerAI>();
            if (ai) ai.enabled = false;
            var atk = GetComponent<SlushcrawlerAttack>();
            if (atk) { atk.StopAllCoroutines(); atk.enabled = false; }
            var spider = GetComponent<BroodpincerAI>();
            if (spider) { spider.StopAllCoroutines(); spider.enabled = false; }
            var pincers = GetComponent<BroodpincerAttack>();
            if (pincers) { pincers.StopAllCoroutines(); pincers.enabled = false; }
            var agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent) agent.enabled = false;
            foreach (var d in GetComponentsInChildren<Combat.DamageDealer>()) d.enabled = false;

            var clips = GetComponent<MonsterClipPlayer>();
            var legacy = GetComponentInChildren<Animation>();
            if (clips && clips.Has(deathClip)) clips.Play(deathClip, 0.15f, loop: false, restart: true);
            else if (legacy && legacy[deathClip] != null) { legacy[deathClip].wrapMode = WrapMode.ClampForever; legacy.CrossFade(deathClip, 0.15f); }

            OnDied?.Invoke(this);
            onDied?.Invoke();
            if (removeAfter > 0f) Invoke(nameof(Remove), removeAfter);
        }

        void Remove()
        {
            if (destroyWhenRemoved) Destroy(gameObject);
            else gameObject.SetActive(false);
        }
    }
}
