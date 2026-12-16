// Snowman Imprection - player stats
// Everything about ONE player: health, max health, dead or alive, deaths, who hurt them last,
// how long they've been alive. Everyone spawns with startingHealth (100); health upgrades found in
// the world (HealthUpgrade, or AddMaxHealth from any script) raise max health, and that stays
// through deaths and respawns. Every player has one:
//   Local:  on your Player rig (next to ArmLocomotion + NetPlayer). This headset owns your health,
//           so only your own headset changes it, then tells everyone else.
//   Remote: on the remote snowman prefab. It shows another player's health as their headset
//           reports it. Damaging a remote player sends the hit to THEIR headset, which applies it.
// Other scripts use PlayerStats.Local, PlayerStats.Of(peerId) or PlayerStats.All.
// Damage comes from DamageDealer (monsters, traps); PlayerDeath does the jumpscare + respawn.

using System;
using System.Collections.Generic;
using SnowmanImprection.Net;
using UnityEngine;

namespace SnowmanImprection.Combat
{
    public struct DamageInfo
    {
        public float amount;
        public string source;    // what hit you ("Slushcrawler", "Spikes")
        public uint fromPeer;    // headset that sent the hit (0 = this headset)
        public Vector3 point;    // where it hit (world)
        public Vector3 push;     // knockback velocity added to the player
        public bool instantKill;
        /// The DamageDealer that hit (this headset only, not sent over the network). Its jumpscare is used on death.
        public DamageDealer dealer;
    }

    [DefaultExecutionOrder(-40)]
    public class PlayerStats : MonoBehaviour
    {
        [Header("Health")]
        [Tooltip("Health every player spawns with before any upgrades.")]
        [Min(1f)] public float startingHealth = 100f;
        [Tooltip("Upgrades can't push max health above this.")]
        [Min(1f)] public float maxHealthCap = 500f;
        [Tooltip("Seconds after a hit where you can't be hit again (stops one bite counting 10 times).")]
        [Min(0f)] public float invulnerableAfterHit = 0.5f;
        [Tooltip("Seconds after spawning where nothing can hurt you.")]
        [Min(0f)] public float spawnProtection = 2f;

        [Header("Regeneration (0 = off)")]
        [Min(0f)] public float regenPerSecond = 0f;
        [Tooltip("Regen only starts this many seconds after the last hit.")]
        [Min(0f)] public float regenDelay = 5f;

        [Header("Live values (read only)")]
        [SerializeField] float health = 100f;
        [Tooltip("startingHealth + upgrades. You respawn with this much.")]
        [SerializeField] float maxHealth = 100f;
        [Tooltip("Extra max health from upgrades found in the world. Kept when you die and respawn.")]
        [SerializeField] float upgradeBonus;
        [SerializeField] int upgradesFound;
        [SerializeField] bool isDead;
        [SerializeField] int deaths;
        [SerializeField] string lastDamageSource = "";

        /// The hit that killed you last (local player). PlayerDeath reads it for the jumpscare.
        public DamageInfo LastHit { get; private set; }

        // ---------------- read-only info ----------------
        public float Health => health;
        public float MaxHealth => maxHealth;
        public float UpgradeBonus => upgradeBonus;
        public int UpgradesFound => upgradesFound;
        public float Health01 => maxHealth > 0 ? Mathf.Clamp01(health / maxHealth) : 0f;
        public bool IsDead => isDead;
        public bool IsAlive => !isDead;
        public int Deaths => deaths;
        public string LastDamageSource => lastDamageSource;
        public float TimeAlive => isDead ? 0f : Time.time - spawnTime;
        public bool IsInvulnerable => isDead || Time.time < invulnerableUntil;
        /// True for the player on this headset.
        public bool IsLocal => netPlayer == null || netPlayer.IsLocal;
        /// Network id of this player (your own = SnowmanNetwork.LocalId, 0 when offline).
        public uint PeerId => IsLocal ? (SnowmanNetwork.Instance ? SnowmanNetwork.Instance.LocalId : 0) : netPlayer.PeerId;
        public string DisplayName => SnowmanNetwork.Instance ? SnowmanNetwork.Instance.NameOf(PeerId) : name;

        // ---------------- events ----------------
        /// (health, maxHealth) whenever health changes, on every headset.
        public event Action<float, float> OnHealthChanged;
        /// Max health changed (an upgrade was found, or upgrades were reset). On every headset.
        public event Action<float> OnMaxHealthChanged;
        /// A hit landed (local player only: remote players only report their health).
        public event Action<DamageInfo> OnDamaged;
        /// Health reached 0. Fires on every headset.
        public event Action<PlayerStats> OnDied;
        /// Back at full health after a respawn. Fires on every headset.
        public event Action<PlayerStats> OnRespawned;
        /// Any player's stats changed (for scoreboards, the lobby computer).
        public static event Action<PlayerStats> OnAnyChanged;

        // ---------------- registry ----------------
        static readonly List<PlayerStats> all = new();
        public static IReadOnlyList<PlayerStats> All => all;
        public static PlayerStats Local { get; private set; }
        public static PlayerStats Of(uint peerId)
        {
            foreach (var s in all) if (s.PeerId == peerId) return s;
            return null;
        }

        NetPlayer netPlayer;
        Rigidbody body;
        float invulnerableUntil, lastHitTime = -999f, spawnTime, nextHeartbeat;
        bool dirty;

        void Awake()
        {
            netPlayer = GetComponent<NetPlayer>();
            body = GetComponent<Rigidbody>();
            maxHealth = Mathf.Min(startingHealth, maxHealthCap);
            health = maxHealth;
            spawnTime = Time.time;
            invulnerableUntil = Time.time + spawnProtection;
        }

        void OnEnable()
        {
            all.Add(this);
            if (IsLocal) Local = this;
            NetHooks.Ensure();
        }

        void OnDisable()
        {
            all.Remove(this);
            if (Local == this) Local = null;
        }

        void Update()
        {
            if (!IsLocal) return;
            if (!isDead && regenPerSecond > 0f && health < maxHealth && Time.time - lastHitTime > regenDelay)
                SetHealth(Mathf.Min(maxHealth, health + regenPerSecond * Time.deltaTime), quiet: true);

            // Tell the room about changes (and a slow heartbeat so late joiners catch up).
            if (dirty || Time.unscaledTime > nextHeartbeat)
            {
                dirty = false;
                nextHeartbeat = Time.unscaledTime + 3f;
                NetHooks.Broadcast(this);
            }
        }

        // ================= public API =================

        /// Hurt this player. Works on any player: a remote player's hit is sent to their headset.
        public void TakeDamage(DamageInfo hit)
        {
            if (hit.amount <= 0f && !hit.instantKill) return;
            if (!IsLocal) { NetHooks.SendDamage(this, hit); return; }
            if (isDead || Time.time < invulnerableUntil) return;

            lastHitTime = Time.time;
            invulnerableUntil = Time.time + invulnerableAfterHit;
            lastDamageSource = hit.source ?? "";
            LastHit = hit;
            if (body && hit.push.sqrMagnitude > 0f && !body.isKinematic)
            {
#if UNITY_6000_0_OR_NEWER
                body.linearVelocity += hit.push;
#else
                body.velocity += hit.push;
#endif
            }
            OnDamaged?.Invoke(hit);
            SetHealth(hit.instantKill ? 0f : health - hit.amount);
        }

        public void TakeDamage(float amount, string source = "") => TakeDamage(new DamageInfo { amount = amount, source = source });

        public void Kill(string source = "") => TakeDamage(new DamageInfo { instantKill = true, source = source });

        public void Heal(float amount)
        {
            if (!IsLocal || isDead || amount <= 0f) return;
            SetHealth(Mathf.Min(maxHealth, health + amount));
        }

        /// A health upgrade was found: max health goes up by `amount` (up to maxHealthCap) and stays up through
        /// deaths and respawns. healToo also adds the same amount to current health. Returns false if already at the cap.
        /// Works on any player: a remote player's upgrade is sent to their headset.
        public bool AddMaxHealth(float amount, bool healToo = true)
        {
            if (amount <= 0f) return false;
            if (!IsLocal) { NetHooks.SendUpgrade(this, amount, healToo); return true; }
            float newMax = Mathf.Min(maxHealthCap, startingHealth + upgradeBonus + amount);
            float gained = newMax - maxHealth;
            if (gained <= 0.001f) return false;
            upgradeBonus = newMax - startingHealth;
            upgradesFound++;
            maxHealth = newMax;
            OnMaxHealthChanged?.Invoke(maxHealth);
            SetHealth(isDead ? health : healToo ? health + gained : health);
            dirty = true;
            OnAnyChanged?.Invoke(this);
            return true;
        }

        /// Removes all upgrades (e.g. a new round). Health is capped to the new max.
        public void ResetUpgrades()
        {
            if (!IsLocal) return;
            upgradeBonus = 0f; upgradesFound = 0;
            maxHealth = Mathf.Min(startingHealth, maxHealthCap);
            OnMaxHealthChanged?.Invoke(maxHealth);
            SetHealth(Mathf.Min(health, maxHealth));
            dirty = true;
            OnAnyChanged?.Invoke(this);
        }

        /// Full health, alive again, spawn protection on. PlayerDeath calls this after the respawn.
        public void Respawn()
        {
            if (!IsLocal) return;
            isDead = false;
            spawnTime = Time.time;
            invulnerableUntil = Time.time + spawnProtection;
            lastHitTime = -999f;
            SetHealth(maxHealth);
            OnRespawned?.Invoke(this);
        }

        // ================= internals =================

        void SetHealth(float h, bool quiet = false)
        {
            float old = health;
            health = Mathf.Clamp(h, 0f, maxHealth);
            if (!Mathf.Approximately(old, health))
            {
                OnHealthChanged?.Invoke(health, maxHealth);
                OnAnyChanged?.Invoke(this);
                if (!quiet) dirty = true; // regen ticks ride on the heartbeat instead of spamming the network
            }
            if (!isDead && health <= 0f)
            {
                isDead = true;
                deaths++;
                dirty = true;
                OnDied?.Invoke(this);
                OnAnyChanged?.Invoke(this);
            }
        }

        /// A remote player's headset reported their stats.
        internal void ApplyRemote(float h, float max, bool dead, int deathCount, string source)
        {
            bool wasDead = isDead;
            float old = health;
            if (!Mathf.Approximately(maxHealth, max)) { maxHealth = max; OnMaxHealthChanged?.Invoke(max); }
            health = h; isDead = dead; deaths = deathCount; lastDamageSource = source;
            if (!Mathf.Approximately(old, h)) OnHealthChanged?.Invoke(health, maxHealth);
            if (dead && !wasDead) OnDied?.Invoke(this);
            if (!dead && wasDead) { spawnTime = Time.time; OnRespawned?.Invoke(this); }
            OnAnyChanged?.Invoke(this);
        }

        // ================= networking =================
        // PlayerStats (7):  health f32, max f32, dead bool, deaths u16, lastSource str   (sender's own stats)
        // PlayerDamage (8): amount f32, instantKill bool, point vec3, push vec3, source str  (sent to the victim)
        //                  amount < 0 means "max health upgrade of -amount" (healToo = instantKill byte)
        static class NetHooks
        {
            static SnowmanNetwork hooked;

            public static void Ensure()
            {
                var net = SnowmanNetwork.Instance;
                if (net == null || net == hooked) return;
                hooked = net;
                net.RegisterHandler(NetMsg.PlayerStats, OnStats);
                net.RegisterHandler(NetMsg.PlayerDamage, OnDamage);
                net.OnPeerJoined += _ => { if (Local) Local.dirty = true; };
            }

            public static void Broadcast(PlayerStats s)
            {
                var net = SnowmanNetwork.Instance;
                if (net == null || net.Status != NetStatus.InRoom) return;
                Ensure();
                var w = net.Begin(NetMsg.PlayerStats);
                w.F32(s.health); w.F32(s.maxHealth); w.Bool(s.isDead);
                w.U16((ushort)Mathf.Clamp(s.deaths, 0, ushort.MaxValue));
                w.Str(Trim(s.lastDamageSource));
                net.SendToAll(w, true);
            }

            public static void SendDamage(PlayerStats victim, DamageInfo hit)
            {
                var net = SnowmanNetwork.Instance;
                if (net == null || net.Status != NetStatus.InRoom || victim.isDead) return;
                Ensure();
                var w = net.Begin(NetMsg.PlayerDamage);
                w.F32(hit.amount); w.Bool(hit.instantKill); w.Vec3(hit.point); w.Vec3(hit.push); w.Str(Trim(hit.source));
                net.SendTo(victim.PeerId, w, true);
            }

            static void OnStats(uint from, NetReader r)
            {
                var s = Of(from);
                if (s == null || s.IsLocal) return;
                float h = r.F32(), max = r.F32(); bool dead = r.Bool(); int d = r.U16(); string src = r.Str();
                s.ApplyRemote(h, Mathf.Max(1f, max), dead, d, src);
            }

            public static void SendUpgrade(PlayerStats target, float amount, bool healToo)
            {
                var net = SnowmanNetwork.Instance;
                if (net == null || net.Status != NetStatus.InRoom) return;
                Ensure();
                var w = net.Begin(NetMsg.PlayerDamage);
                w.F32(-amount); w.Bool(healToo); w.Vec3(Vector3.zero); w.Vec3(Vector3.zero); w.Str("upgrade");
                net.SendTo(target.PeerId, w, true);
            }

            static void OnDamage(uint from, NetReader r)
            {
                if (Local == null) return;
                float amount = r.F32();
                if (amount < 0f)
                {
                    bool heal = r.Bool();
                    Local.AddMaxHealth(Mathf.Min(-amount, 1000f), heal);
                    return;
                }
                var hit = new DamageInfo
                {
                    amount = Mathf.Min(amount, 10000f), instantKill = r.Bool(),
                    point = r.Vec3(), push = Vector3.ClampMagnitude(r.Vec3(), 20f), source = r.Str(), fromPeer = from,
                };
                Local.TakeDamage(hit);
            }

            static string Trim(string s) => string.IsNullOrEmpty(s) ? "" : s.Length > 40 ? s.Substring(0, 40) : s;
        }
    }
}
