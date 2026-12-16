// Snowman Imprection - health upgrade pickup
// Put it on an object with a Collider (it turns the collider into a trigger itself).
// Touch it (body or mittens) and your max health goes up by "Extra Max Health", for good: you keep it
// when you die and respawn. Players spawn with 100 (PlayerStats.startingHealth).
//
// Who can take it:
//   Each Player Once  - every player can grab it once; it disappears only for whoever took it.
//   Shared            - first one to touch it gets it, it disappears for everyone (needs a NetEntity on the
//                       same object in multiplayer), and comes back after "Respawn Seconds" (0 = never).

using SnowmanImprection.Net;
using UnityEngine;
using UnityEngine.Events;

namespace SnowmanImprection.Combat
{
    [RequireComponent(typeof(Collider))]
    public class HealthUpgrade : MonoBehaviour, INetEntityEvents
    {
        public enum Mode { EachPlayerOnce, Shared }

        [Header("Upgrade")]
        [Tooltip("How much max health this adds.")]
        [Min(1f)] public float extraMaxHealth = 25f;
        [Tooltip("Also add the same amount to your current health.")]
        public bool healToo = true;

        [Header("Pickup")]
        public Mode mode = Mode.EachPlayerOnce;
        [Tooltip("Shared mode: seconds until it comes back (0 = never).")]
        [Min(0f)] public float respawnSeconds = 60f;
        [Tooltip("What disappears when taken. Empty = every renderer on this object and its children.")]
        public Renderer[] visuals;
        public AudioClip pickupSound;

        [Header("Look")]
        [Tooltip("Degrees per second it spins.")]
        public float spin = 60f;
        [Tooltip("Metres it bobs up and down.")]
        public float bob = 0.08f;

        public UnityEvent<PlayerStats> onPickedUp;

        public bool Available { get; private set; } = true;

        Collider col;
        NetEntity netEntity;
        Vector3 basePos;
        float backAt = -1f;
        const byte TakenEvent = 1;

        void Awake()
        {
            col = GetComponent<Collider>();
            col.isTrigger = true;
            netEntity = GetComponent<NetEntity>();
            if (visuals == null || visuals.Length == 0) visuals = GetComponentsInChildren<Renderer>(true);
            basePos = transform.localPosition;
        }

        void Update()
        {
            if (Available)
            {
                if (spin != 0f) transform.Rotate(0f, spin * Time.deltaTime, 0f, Space.World);
                if (bob > 0f && (netEntity == null || netEntity.IsOwner))
                    transform.localPosition = basePos + Vector3.up * Mathf.Sin(Time.time * 2f) * bob;
            }
            else if (backAt > 0f && Time.time >= backAt) Show(true);
        }

        void OnTriggerEnter(Collider other)
        {
            if (!Available) return;
            var stats = other.GetComponentInParent<PlayerStats>();
            if (stats == null || !stats.IsLocal || stats.IsDead) return;
            if (!stats.AddMaxHealth(extraMaxHealth, healToo)) return; // already at the cap: leave it for someone else
            if (pickupSound) AudioSource.PlayClipAtPoint(pickupSound, transform.position);
            onPickedUp?.Invoke(stats);

            if (mode == Mode.EachPlayerOnce) { Show(false); backAt = -1f; return; } // gone for you only
            if (netEntity) netEntity.SendEventToAll(TakenEvent);
            else Taken();
        }

        public void OnNetEvent(uint fromPeer, byte eventId, NetReader r)
        {
            if (eventId == TakenEvent && mode == Mode.Shared) Taken();
        }

        void Taken()
        {
            Show(false);
            backAt = respawnSeconds > 0f ? Time.time + respawnSeconds : -1f;
        }

        void Show(bool on)
        {
            Available = on;
            col.enabled = on;
            foreach (var v in visuals) if (v) v.enabled = on;
            if (on) backAt = -1f;
        }
    }
}
