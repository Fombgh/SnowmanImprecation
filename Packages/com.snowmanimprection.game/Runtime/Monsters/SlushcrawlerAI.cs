// Snowman Imprection - Slushcrawler chase AI
// The zombie's brain. It wanders around its spawn, notices players (sees them in front of it, hears
// them when they're close or moving fast nearby), crawls after the one it picked along the NavMesh,
// slams them with SlushcrawlerAttack when in reach, and gives up when it loses them: it crawls to where
// it last saw them, looks around, then goes back to wandering.
//
// Multiplayer: one headset runs it (the NetEntity owner, picked by AuthorityBalancer). That headset moves
// it with a NavMeshAgent and sends its position, mode and animation to everyone. When it attacks, every
// headset plays the Attack clip and checks ITS OWN player against the slam, so damage counts once and
// dodging works for everyone. If the owner leaves, another headset takes over and carries on the chase.
//
// Needs on the same object: NetEntity, SlushcrawlerAttack. The NavMesh comes from MonsterNavMesh
// (Build Game Scene bakes it). Without a NavMesh it still works, crawling straight at its target.

using SnowmanImprection.Combat;
using SnowmanImprection.Net;
using UnityEngine;
using UnityEngine.AI;

namespace SnowmanImprection.Monsters
{
    [RequireComponent(typeof(NetEntity))]
    [DisallowMultipleComponent]
    public class SlushcrawlerAI : MonoBehaviour, INetEntityState, INetEntityEvents
    {
        public enum Mode : byte { Idle, Wander, Chase, Search, Attack }

        [Header("Senses")]
        [Tooltip("How far it can see a player (metres).")]
        [Min(0f)] public float sightRange = 20f;
        [Tooltip("Field of view, in degrees (it only sees players in front of it).")]
        [Range(10f, 360f)] public float sightAngle = 140f;
        [Tooltip("Players closer than this are always noticed, even behind it or through walls.")]
        [Min(0f)] public float feelRange = 4f;
        [Tooltip("Players moving faster than noiseSpeed within this range are heard (gorilla running is loud).")]
        [Min(0f)] public float hearRange = 10f;
        [Tooltip("Metres per second that counts as noisy.")]
        [Min(0f)] public float noiseSpeed = 3f;
        [Tooltip("Height of its eyes above its feet (for line of sight).")]
        [Min(0f)] public float eyeHeight = 0.7f;
        [Tooltip("Layers that block its sight. Default: everything except players, monsters, triggers and the boss-pen bars.")]
        public LayerMask sightBlockers = 0;

        [Header("Chasing")]
        [Tooltip("Crawl speed while chasing (m/s). The Crawl clip looks right at 0.83; faster plays it faster.")]
        [Min(0.1f)] public float chaseSpeed = 2.5f;
        [Tooltip("Stops chasing after this long without seeing its target, and goes to search where it last saw them.")]
        [Min(0f)] public float giveUpAfter = 6f;
        [Tooltip("Stops chasing anyone further than this.")]
        [Min(1f)] public float loseRange = 35f;
        [Tooltip("Gives up if it can't reach its target this long (they climbed a tree or a roof).")]
        [Min(0f)] public float giveUpUnreachableAfter = 15f;
        [Tooltip("Switches to another player when they are this much closer (0.6 = 40% closer).")]
        [Range(0.1f, 1f)] public float switchTargetRatio = 0.6f;
        [Tooltip("Won't chase further than this from where it spawned (0 = no limit).")]
        [Min(0f)] public float maxChaseFromHome = 0f;
        [Tooltip("Seconds it looks around where it lost you before going back to wandering.")]
        [Min(0f)] public float searchTime = 5f;

        [Header("Safe zone (the lobby spawn)")]
        [Tooltip("Players in this zone are ignored, and it won't wander into it. Empty = no safe zone.")]
        public Transform safeZone;
        [Min(0f)] public float safeZoneRadius = 8f;

        [Header("Wandering")]
        [Min(0.05f)] public float wanderSpeed = 0.8f;
        [Tooltip("Wanders within this distance of where it spawned.")]
        [Min(1f)] public float wanderRadius = 14f;
        [Min(0f)] public float pauseMin = 2f;
        [Min(0f)] public float pauseMax = 6f;

        [Header("Movement")]
        [Min(10f)] public float turnSpeed = 220f;
        [Min(0.1f)] public float acceleration = 8f;
        [Tooltip("Seconds between path updates while chasing.")]
        [Min(0.05f)] public float repathInterval = 0.3f;

        [Header("Animation")]
        public string idleClip = "Idle";
        public string crawlClip = "Crawl";
        [Tooltip("Ground speed (m/s) that the Crawl clip matches at normal playback speed.")]
        [Min(0.05f)] public float crawlClipSpeed = 0.83f;
        [Min(1f)] public float maxAnimSpeed = 2.5f;
        [Min(0f)] public float crossFade = 0.2f;

        [Header("Live (read only)")]
        [SerializeField] Mode mode = Mode.Wander;
        [SerializeField] string targetName = "";
        [SerializeField] bool onNavMesh;

        public Mode CurrentMode => mode;

        /// Freeze the brain for a while (the infection cutscene plays where it stands). Any headset.
        public void HoldFor(float seconds) { holdUntil = Mathf.Max(holdUntil, Time.time + seconds); }
        float holdUntil;
        public PlayerStats Target => target;

        const byte EvAttack = 1;

        NetEntity net;
        SlushcrawlerAttack attack;
        NavMeshAgent agent;
        Animation legacyAnimation;
        Animator animator;
        MonsterClipPlayer clipPlayer;

        PlayerStats target;
        uint targetPeer;
        Vector3 home, lastKnown, wanderPoint;
        float lastSeen, nextSense, nextRepath, pauseUntil, searchUntil, unreachableSince = -1f;
        bool hasWanderPoint, wasOwner;
        Vector3 fallbackVelocity;

        // animation state (sent to other headsets)
        byte animState; float animSpeed = 1f;
        string playingClip; float playingSpeed = -1f;

        readonly System.Collections.Generic.Dictionary<PlayerStats, (Vector3 pos, float t, float speed)> motion = new();

        void Awake()
        {
            MonsterSounds.On(gameObject).UseSlushcrawler(this); // chase / ambient / footstep sounds
            net = GetComponent<NetEntity>();
            attack = GetComponent<SlushcrawlerAttack>();
            if (attack) attack.drivenByAI = true; // it attacks when the AI says so, on every headset
            legacyAnimation = GetComponentInChildren<Animation>();
            animator = GetComponentInChildren<Animator>();
            clipPlayer = GetComponent<MonsterClipPlayer>();
            agent = GetComponent<NavMeshAgent>();
            if (!agent) agent = gameObject.AddComponent<NavMeshAgent>();
            agent.enabled = false;
            agent.updateRotation = false;
            agent.autoBraking = true;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            if (MonsterNavMesh.Instance) { agent.radius = MonsterNavMesh.Instance.agentRadius; agent.height = MonsterNavMesh.Instance.agentHeight; }
            if (sightBlockers.value == 0) sightBlockers = DefaultBlockers();
            home = transform.position;
        }

        static LayerMask DefaultBlockers()
        {
            int mask = Physics.DefaultRaycastLayers;
            foreach (var n in new[] { "Player", "PlayerBody", "Monster", "BossOnly" })
            {
                int l = LayerMask.NameToLayer(n);
                if (l >= 0) mask &= ~(1 << l);
            }
            return mask;
        }

        void OnDisable() { if (agent) agent.enabled = false; }

        void Update()
        {
            bool owner = net == null || net.IsOwner;
            if (owner != wasOwner) { wasOwner = owner; if (owner) TakeOver(); else agent.enabled = false; }
            if (owner) Think();
            Animate();
        }

        // ======================= owner: the brain =======================

        void TakeOver()
        {
            // Another headset was running it until now: carry on from the last synced state.
            target = targetPeer != 0 || mode == Mode.Chase ? PlayerStats.Of(targetPeer) : null;
            if (mode == Mode.Attack) mode = target ? Mode.Chase : Mode.Wander;
            if (mode == Mode.Chase && !target) mode = Mode.Wander;
            lastSeen = Time.time;
            hasWanderPoint = false;
        }

        void Think()
        {
            EnsureAgent();
            if (Time.time < holdUntil) { Stop(); target = null; mode = Mode.Idle; targetPeer = 0; return; }

            if (Time.time >= nextSense)
            {
                nextSense = Time.time + 0.2f;
                TrackMotion();
                Sense();
            }

            switch (mode)
            {
                case Mode.Attack:
                    Stop();
                    if (attack == null || !attack.IsAttacking) mode = target ? Mode.Chase : Mode.Wander;
                    break;

                case Mode.Chase:
                    if (!target || target.IsDead) { LoseTarget(); break; }
                    var head = PointOf(target);
                    var to = Flat(head - transform.position);
                    bool reachableHeight = head.y - transform.position.y < 4.5f && head.y - transform.position.y > -2f;
                    if (attack && to.magnitude <= attack.attackRange * 0.9f && reachableHeight && CanSee(head))
                    {
                        if (attack.CanAttack) StartAttack();
                        else { Stop(); Face(to); } // catching its breath between slams: keep staring at them
                        break;
                    }
                    // follow them while we can see them, otherwise go to where they were last seen
                    MoveTo(Time.time - lastSeen < 1f ? head : lastKnown, chaseSpeed, attack ? attack.attackRange * 0.7f : 1f);
                    if (!reachableHeight || (onNavMesh && agent.pathStatus == NavMeshPathStatus.PathPartial && Arrived(1.5f)))
                    {
                        if (unreachableSince < 0f) unreachableSince = Time.time;
                        else if (Time.time - unreachableSince > giveUpUnreachableAfter) { LoseTarget(); break; }
                    }
                    else unreachableSince = -1f;
                    break;

                case Mode.Search:
                    if (!Arrived(1f)) { MoveTo(lastKnown, wanderSpeed * 1.5f, 0.5f); searchUntil = Time.time + searchTime; break; }
                    Stop();
                    transform.Rotate(0f, 60f * Time.deltaTime, 0f); // look around
                    if (Time.time > searchUntil) { mode = Mode.Wander; hasWanderPoint = false; }
                    break;

                case Mode.Idle:
                case Mode.Wander:
                    Wander();
                    break;
            }

            targetName = target ? target.DisplayName : "";
            targetPeer = target ? target.PeerId : 0;
        }

        void Sense()
        {
            if (mode == Mode.Attack) return;
            PlayerStats best = null; float bestDist = float.MaxValue;
            bool currentSensed = false; float currentDist = float.MaxValue;

            foreach (var p in PlayerStats.All)
            {
                if (!p || p.IsDead || InSafeZone(PointOf(p))) continue;
                float d = Vector3.Distance(Eye, PointOf(p));
                if (!Notices(p, d, p == target)) continue;
                if (p == target) { currentSensed = true; currentDist = d; }
                if (d < bestDist) { best = p; bestDist = d; }
            }

            if (target && (target.IsDead || InSafeZone(PointOf(target)) || TooFarFromHome(PointOf(target)))) { LoseTarget(); }

            if (target && currentSensed)
            {
                lastSeen = Time.time; lastKnown = PointOf(target);
                if (best && best != target && bestDist < currentDist * switchTargetRatio) SetTarget(best);
            }
            else if (best && !TooFarFromHome(PointOf(best))) SetTarget(best);
            else if (target && mode == Mode.Chase && Time.time - lastSeen > giveUpAfter)
            {
                mode = Mode.Search; target = null; searchUntil = Time.time + searchTime;
            }
        }

        bool Notices(PlayerStats p, float dist, bool alreadyChasing)
        {
            if (dist <= feelRange) return true;
            if (alreadyChasing) return dist <= loseRange && CanSee(PointOf(p));
            if (dist <= hearRange && motion.TryGetValue(p, out var m) && m.speed >= noiseSpeed) return true;
            if (dist > sightRange) return false;
            var to = Flat(PointOf(p) - transform.position);
            if (to.sqrMagnitude > 0.01f && Vector3.Angle(transform.forward, to) > sightAngle * 0.5f) return false;
            return CanSee(PointOf(p));
        }

        void SetTarget(PlayerStats p)
        {
            if (target != p) unreachableSince = -1f;
            target = p; lastSeen = Time.time; lastKnown = PointOf(p);
            if (mode != Mode.Attack) mode = Mode.Chase;
        }

        void LoseTarget()
        {
            bool hadOne = target;
            target = null;
            unreachableSince = -1f;
            if (hadOne) { mode = Mode.Search; searchUntil = Time.time + searchTime; }
            else { mode = Mode.Wander; hasWanderPoint = false; }
        }

        void StartAttack()
        {
            mode = Mode.Attack;
            Stop();
            uint peer = target ? target.PeerId : 0;
            if (net) net.SendEventToAll(EvAttack, w => w.U32(peer));
            else OnAttackEvent(peer);
        }

        void Wander()
        {
            if (Time.time < pauseUntil) { Stop(); mode = Mode.Idle; return; }
            mode = Mode.Wander;
            if (!hasWanderPoint || Arrived(0.6f))
            {
                if (hasWanderPoint) { hasWanderPoint = false; pauseUntil = Time.time + Random.Range(pauseMin, pauseMax); Stop(); return; }
                hasWanderPoint = PickWanderPoint(out wanderPoint);
                if (!hasWanderPoint) { pauseUntil = Time.time + 1f; return; }
            }
            MoveTo(wanderPoint, wanderSpeed, 0.3f);
        }

        bool PickWanderPoint(out Vector3 p)
        {
            for (int i = 0; i < 8; i++)
            {
                var c = Random.insideUnitCircle * wanderRadius;
                var guess = home + new Vector3(c.x, 0f, c.y);
                if (InSafeZone(guess)) continue;
                if (!onNavMesh) { p = guess; return true; }
                if (NavMesh.SamplePosition(guess, out var hit, 3f, NavMesh.AllAreas))
                {
                    var path = new NavMeshPath();
                    if (NavMesh.CalculatePath(transform.position, hit.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
                    { p = hit.position; return true; }
                }
            }
            p = home; return false;
        }

        // ======================= movement =======================

        void EnsureAgent()
        {
            if (agent.enabled) { onNavMesh = agent.isOnNavMesh; return; }
            onNavMesh = false;
            if (NavMesh.SamplePosition(transform.position, out var hit, 3f, NavMesh.AllAreas))
            {
                transform.position = hit.position;
                agent.enabled = true;
                agent.Warp(hit.position);
                onNavMesh = agent.isOnNavMesh;
            }
        }

        Vector3 destination; bool hasDestination;

        void MoveTo(Vector3 point, float speed, float stopAt)
        {
            if (onNavMesh)
            {
                agent.isStopped = false;
                agent.speed = speed;
                agent.acceleration = acceleration;
                agent.stoppingDistance = stopAt;
                if (Time.time >= nextRepath || (point - destination).sqrMagnitude > 1f || !hasDestination)
                {
                    nextRepath = Time.time + repathInterval;
                    destination = point; hasDestination = true;
                    if (NavMesh.SamplePosition(point, out var hit, 5f, NavMesh.AllAreas)) agent.SetDestination(hit.position);
                    else agent.SetDestination(point);
                }
                Face(agent.velocity.sqrMagnitude > 0.01f ? agent.velocity : agent.desiredVelocity);
            }
            else
            {
                // No NavMesh: crawl straight at it and stick to the ground.
                destination = point; hasDestination = true;
                var to = Flat(point - transform.position);
                var want = to.magnitude > stopAt ? to.normalized * speed : Vector3.zero;
                fallbackVelocity = Vector3.MoveTowards(fallbackVelocity, want, acceleration * Time.deltaTime);
                var pos = transform.position + fallbackVelocity * Time.deltaTime;
                if (Physics.Raycast(pos + Vector3.up * 1.5f, Vector3.down, out var g, 4f, sightBlockers, QueryTriggerInteraction.Ignore)) pos.y = g.point.y;
                transform.position = pos;
                Face(fallbackVelocity);
            }
        }

        void Stop()
        {
            hasDestination = false;
            fallbackVelocity = Vector3.zero;
            if (onNavMesh && agent.enabled) { agent.isStopped = true; agent.ResetPath(); agent.velocity = Vector3.zero; }
        }

        bool Arrived(float within)
        {
            if (!hasDestination) return true;
            if (onNavMesh)
                return !agent.pathPending && agent.remainingDistance <= Mathf.Max(within, agent.stoppingDistance + 0.05f);
            return Flat(destination - transform.position).magnitude <= within;
        }

        void Face(Vector3 dir)
        {
            dir = Flat(dir);
            if (dir.sqrMagnitude < 0.0004f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * Time.deltaTime);
        }

        float CurrentSpeed => onNavMesh && agent.enabled ? Flat(agent.velocity).magnitude : fallbackVelocity.magnitude;

        // ======================= senses helpers =======================

        Vector3 Eye => transform.position + Vector3.up * eyeHeight;

        bool CanSee(Vector3 point)
        {
            var from = Eye;
            var d = point - from;
            return !Physics.Raycast(from, d.normalized, d.magnitude - 0.2f, sightBlockers, QueryTriggerInteraction.Ignore);
        }

        void TrackMotion()
        {
            foreach (var p in PlayerStats.All)
            {
                if (!p) continue;
                var pos = PointOf(p);
                if (motion.TryGetValue(p, out var m))
                {
                    float dt = Time.time - m.t;
                    float s = dt > 0.0001f ? Flat(pos - m.pos).magnitude / dt : m.speed;
                    if (s > 30f) s = 0f; // a teleport (respawn), not running
                    motion[p] = (pos, Time.time, Mathf.Lerp(m.speed, s, 0.6f));
                }
                else motion[p] = (pos, Time.time, 0f);
            }
        }

        bool InSafeZone(Vector3 p) => safeZone && Flat(p - safeZone.position).magnitude < safeZoneRadius;
        bool TooFarFromHome(Vector3 p) => maxChaseFromHome > 0f && Flat(p - home).magnitude > maxChaseFromHome;

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// Where a player really is: their head (in VR you walk around inside your play space, so the
        /// rig's root isn't where you are). Falls back to the object's position.
        public static Vector3 PointOf(PlayerStats p)
        {
            if (!p) return Vector3.zero;
            var np = p.GetComponent<NetPlayer>();
            return np && np.head ? np.head.position : p.transform.position;
        }

        // ======================= animation (every headset) =======================

        void Animate()
        {
            bool owner = net == null || net.IsOwner;
            if (owner)
            {
                float v = CurrentSpeed;
                animState = (byte)(v > 0.08f ? 1 : 0);
                animSpeed = animState == 1 ? Mathf.Clamp(v / crawlClipSpeed, 0.4f, maxAnimSpeed) : 1f;
            }
            if (attack && attack.IsAttacking) { playingClip = null; return; } // Attack clip is playing
            string clip = animState == 1 ? crawlClip : idleClip;
            if (clip == playingClip && Mathf.Abs(animSpeed - playingSpeed) < 0.05f) return;
            Play(clip, clip == playingClip);
            playingClip = clip; playingSpeed = animSpeed;
        }

        void Play(string clip, bool speedOnly)
        {
            float speed = clip == crawlClip ? animSpeed : 1f;
            if (clipPlayer && clipPlayer.Has(clip))
            {
                if (speedOnly) clipPlayer.SetSpeed(speed);
                else clipPlayer.Play(clip, crossFade, true, false, speed);
            }
            else if (legacyAnimation && legacyAnimation[clip] != null)
            {
                var st = legacyAnimation[clip];
                st.wrapMode = WrapMode.Loop;
                st.speed = clip == crawlClip ? animSpeed : 1f;
                if (!speedOnly) legacyAnimation.CrossFade(clip, crossFade);
            }
            else if (animator && animator.isActiveAndEnabled)
            {
                animator.speed = clip == crawlClip ? animSpeed : 1f;
                if (!speedOnly) animator.CrossFadeInFixedTime(clip, crossFade);
            }
        }

        // ======================= network =======================

        public void WriteState(NetWriter w)
        {
            w.U8((byte)mode);
            w.U8(animState);
            w.U8((byte)Mathf.Clamp(Mathf.RoundToInt(animSpeed * 50f), 0, 255));
            w.U32(targetPeer);
        }

        public void ReadState(NetReader r)
        {
            mode = (Mode)r.U8();
            animState = r.U8();
            animSpeed = r.U8() / 50f;
            targetPeer = r.U32();
            var t = PlayerStats.Of(targetPeer);
            targetName = targetPeer != 0 && t ? t.DisplayName : "";
        }

        public void OnNetEvent(uint fromPeer, byte eventId, NetReader r)
        {
            if (eventId == EvAttack) OnAttackEvent(r.U32());
        }

        void OnAttackEvent(uint peer)
        {
            if (!attack) return;
            bool owner = net == null || net.IsOwner;
            // Only the owner turns it (everyone else sees the turn through the synced rotation);
            // every headset checks its own player against the slam.
            attack.DrivenAttack(owner, PlayerStats.Of(peer));
        }

        void OnDrawGizmosSelected()
        {
            var h = Application.isPlaying ? home : transform.position;
            Gizmos.color = new Color(0.4f, 1f, 0.4f, 0.35f);
            Gizmos.DrawWireSphere(h, wanderRadius);
            Gizmos.color = new Color(1f, 0.9f, 0.2f, 0.35f);
            Gizmos.DrawWireSphere(transform.position, sightRange);
            Gizmos.color = new Color(1f, 0.4f, 0.2f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, feelRange);
            if (safeZone) { Gizmos.color = new Color(0.3f, 0.6f, 1f, 0.5f); Gizmos.DrawWireSphere(safeZone.position, safeZoneRadius); }
            if (Application.isPlaying && agent && agent.enabled && agent.hasPath)
            {
                Gizmos.color = Color.red;
                var c = agent.path.corners;
                for (int i = 1; i < c.Length; i++) Gizmos.DrawLine(c[i - 1], c[i]);
            }
        }
    }
}
