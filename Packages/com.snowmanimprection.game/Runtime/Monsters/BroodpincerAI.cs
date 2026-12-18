// Snowman Imprection - Broodpincer chase AI
// The spider's brain. Each Broodpincer lives on ONE deep mine level and crawls over the floor, up the
// walls and across the ceiling of that level's rooms and tunnels (see SpiderSurfaceGraph). It can never
// leave its level: it only moves between points of its own level's surface map, it never steps over a
// drop-shaft hole, and it ignores players who aren't on its level (if you jump down a shaft or climb the
// ladder out, it loses you).
//
// What it does:
//   * Wander: no players on its level. It roams from room to room, sometimes on the ceiling, and pauses.
//   * Hunt: someone is on its level but it hasn't seen them. It always knows roughly where they are and
//     creeps towards them at its slow walking pace (the Walk clip). If they are far away (3 or more rooms
//     away, e.g. the other side of the level) it takes the LONGEST way round (the route that passes the
//     most rooms without going through any room twice), so it slowly circles in on them. Once that long
//     route is done, or once they are close, it comes the short way. If it hears someone running nearby it
//     stops taking the long way.
//   * Chase: it SEES someone: a raycast from its eyes reaches them inside its view (being close or noisy never
//     starts a chase; a player behind a wall or behind its back is not seen, however near). It runs at
//     its full Skitter speed straight for them: along its surface map when they're far, straight across
//     the floor when they're close, and it drops off the ceiling onto them when they walk underneath.
//     If it loses sight of them for a few seconds it goes back to hunting.
//   * Attack: in reach on the floor, it strikes with its pincers (BroodpincerAttack, 100 damage).
//
// Multiplayer: one headset runs it (the NetEntity owner) and sends its position, rotation, mode and
// animation to everyone. Strikes and drops are sent as events; every headset checks its own player against
// the pincers. If the owner leaves, another headset takes over and carries on.
//
// Needs on the same object: NetEntity, BroodpincerAttack (Build Game Scene adds everything).

using System.Collections.Generic;
using SnowmanImprection.Combat;
using SnowmanImprection.Net;
using UnityEngine;

namespace SnowmanImprection.Monsters
{
    [RequireComponent(typeof(NetEntity))]
    [DisallowMultipleComponent]
    public class BroodpincerAI : MonoBehaviour, INetEntityState, INetEntityEvents
    {
        public enum Mode : byte { Idle, Wander, Hunt, Chase, Drop, Attack }

        [Header("Its level")]
        [Tooltip("Which deep mine level it lives on (1, 2 or 3). 0 = the level of the nearest room marker.")]
        [Min(0)] public int level = 0;
        [Tooltip("Room markers are named this + level + \"_\" (Patrol_Deep1_23 = level 1, room 2,3).")]
        public string roomMarkerPrefix = "Patrol_Deep";
        [Tooltip("Without room markers (an old map) it stays on the floor within this distance of where it spawned.")]
        [Min(5f)] public float fallbackLeash = 25f;

        [Header("Senses")]
        [Tooltip("How far its sight rays go (metres). It only starts a chase when a ray from its eyes actually reaches you: walls, rock and its own back block it.")]
        [Min(0f)] public float sightRange = 60f;
        [Tooltip("Field of view in degrees. It has eight eyes, so it sees a long way round.")]
        [Range(10f, 360f)] public float sightAngle = 220f;
        [Tooltip("While chasing, it keeps seeing you (rays all round) up to this far.")]
        [Min(1f)] public float loseRange = 60f;
        [Tooltip("Players moving faster than noiseSpeed within this range are heard: it stops taking the long way to them.")]
        [Min(0f)] public float hearRange = 14f;
        [Min(0f)] public float noiseSpeed = 3.5f;
        [Tooltip("Height of its eyes above its feet.")]
        [Min(0f)] public float eyeHeight = 4.2f;
        [Tooltip("Layers that block its sight and that it can crawl on. Default: everything except players, monsters and the boss bars.")]
        public LayerMask surfaceLayers = 0;

        [Header("Hunting (it hasn't seen you)")]
        [Tooltip("Creeping speed while hunting (m/s). The Walk clip matches 1.6 (it plays faster to keep up).")]
        [Min(0.1f)] public float huntSpeed = 2.2f;
        [Tooltip("Takes the longest way round to a player who is at least this many rooms away.")]
        [Min(1)] public int longRouteRooms = 3;
        [Tooltip("Chance (0-1) that a hunting route prefers the ceiling.")]
        [Range(0f, 1f)] public float ceilingChance = 0.6f;
        [Tooltip("Seconds between checks on where its prey has gone.")]
        [Min(0.2f)] public float huntReplan = 1.5f;

        [Header("Chasing (it has seen you)")]
        [Tooltip("Running speed while chasing (m/s). The Skitter clip matches 6.3 (it plays faster to keep up).")]
        [Min(0.1f)] public float chaseSpeed = 8f;
        [Tooltip("Goes back to hunting after this long without seeing its target.")]
        [Min(0f)] public float giveUpAfter = 5f;
        [Tooltip("Runs straight across the floor at players closer than this (instead of following its map).")]
        [Min(0f)] public float directRange = 12f;
        [Tooltip("Drops off the ceiling onto a player who is within this flat distance below it.")]
        [Min(0f)] public float dropRange = 4.5f;
        [Tooltip("Switches to another player when they are this much closer (0.6 = 40% closer).")]
        [Range(0.1f, 1f)] public float switchTargetRatio = 0.6f;
        [Min(0.05f)] public float repathInterval = 0.35f;

        [Header("Wandering (nobody on its level)")]
        [Min(0.05f)] public float wanderSpeed = 1.6f;
        [Min(0f)] public float pauseMin = 2f;
        [Min(0f)] public float pauseMax = 6f;

        [Header("Movement")]
        [Tooltip("How quickly it turns and tips over onto walls and ceilings.")]
        [Min(1f)] public float turnSharpness = 10f;

        [Header("Animation")]
        public string idleClip = "Idle";
        public string walkClip = "Walk";
        public string runClip = "Skitter";
        public string dropClip = "Pounce";
        [Min(0.05f)] public float walkClipSpeed = 1.6f;
        [Min(0.05f)] public float runClipSpeed = 6.3f;
        [Min(1f)] public float maxAnimSpeed = 2.5f;
        [Min(0f)] public float crossFade = 0.2f;

        [Header("Live (read only)")]
        [SerializeField] Mode mode = Mode.Wander;
        [SerializeField] string targetName = "";
        [SerializeField] string huntName = "";
        [SerializeField] int roomsOnLevel;
        [SerializeField] int tunnelsOnLevel;
        [SerializeField] bool takingLongRoute;
        [SerializeField] int routeRooms;

        public Mode CurrentMode => mode;
        public PlayerStats Target => target;
        public SpiderSurfaceGraph Graph => graph;

        const byte EvStrike = 1, EvDrop = 2;

        NetEntity net;
        BroodpincerAttack attack;
        MonsterClipPlayer clipPlayer;
        Animation legacyAnimation;
        SpiderSurfaceGraph graph;
        bool graphTried;

        PlayerStats target, prey, noisy;
        uint targetPeer;
        Vector3 home, lastKnown;
        float lastSeen, nextSense, nextRepath, pauseUntil, directBlockedUntil;
        bool wasOwner;

        // path following
        List<int> path; int pathIndex; Vector3 segFrom, segFromN; float segS;
        int plannedRoom = -1; float lastHuntPlan = -10f;
        float speedNow;
        float pausedUntil;

        // dropping off the ceiling
        Vector3 dropFrom, dropTo; Quaternion dropRot; float dropT, dropDur;

        // animation state (sent to the other headsets)
        byte animState; float animSpeed = 1f;
        int playingState = -1; float playingSpeed = -1f; float oneShotUntil;

        readonly Dictionary<PlayerStats, (Vector3 pos, float t, float speed)> motion = new();

        void Awake()
        {
            MonsterSounds.On(gameObject).UseBroodpincer(this); // chase / ambient / footstep sounds
            net = GetComponent<NetEntity>();
            attack = GetComponent<BroodpincerAttack>();
            clipPlayer = GetComponent<MonsterClipPlayer>();
            legacyAnimation = GetComponentInChildren<Animation>();
            if (surfaceLayers.value == 0) surfaceLayers = DefaultLayers();
            home = transform.position;
        }

        static LayerMask DefaultLayers()
        {
            int mask = Physics.DefaultRaycastLayers;
            foreach (var n in new[] { "Player", "PlayerBody", "Monster", "BossOnly" })
            {
                int l = LayerMask.NameToLayer(n);
                if (l >= 0) mask &= ~(1 << l);
            }
            return mask;
        }

        void Update()
        {
            bool owner = net == null || net.IsOwner;
            if (owner != wasOwner) { wasOwner = owner; if (owner) TakeOver(); }
            if (owner) Think();
            Animate();
        }

        // ======================= its level =======================

        void EnsureGraph()
        {
            if (graphTried) return;
            graphTried = true;
            var all = FindObjectsOfType<Transform>(true);
            if (level <= 0) level = GuessLevel(all);
            var markers = new List<Transform>();
            string prefix = roomMarkerPrefix + level + "_";
            foreach (var t in all) if (t.name.StartsWith(prefix)) markers.Add(t);
            markers.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            if (markers.Count == 0)
            {
                Debug.Log($"[Broodpincer] {name}: no {prefix}* room markers in the scene, so it stays on the floor near where it spawned.");
                return;
            }
            graph = SpiderSurfaceGraph.Build(markers, surfaceLayers);
            roomsOnLevel = graph.RoomCount;
            tunnelsOnLevel = graph.areas.Count - graph.RoomCount;
            Debug.Log($"[Broodpincer] {name}: deep level {level}, {roomsOnLevel} rooms, {tunnelsOnLevel} tunnels, {graph.nodes.Count} crawl points.");
            if (!graph.IsValid) graph = null;
            else
            {
                // stand on the floor (spawn markers float a little above it)
                if (Physics.Raycast(transform.position + Vector3.up, Vector3.down, out var g, 4f, surfaceLayers, QueryTriggerInteraction.Ignore))
                    transform.position = g.point;
            }
        }

        int GuessLevel(Transform[] all)
        {
            int best = 1; float bd = float.MaxValue;
            foreach (var t in all)
            {
                if (!t.name.StartsWith(roomMarkerPrefix)) continue;
                int n = 0, i = roomMarkerPrefix.Length;
                while (i < t.name.Length && char.IsDigit(t.name[i])) { n = n * 10 + (t.name[i] - '0'); i++; }
                if (n == 0) continue;
                float d = (t.position - transform.position).sqrMagnitude;
                if (d < bd) { bd = d; best = n; }
            }
            return best;
        }

        /// Is this point on the spider's level? (Players anywhere else are ignored.)
        public bool OnMyLevel(Vector3 p)
        {
            if (graph != null) return graph.OnLevel(p);
            return Vector3.Distance(Flat(p), Flat(home)) <= fallbackLeash && Mathf.Abs(p.y - home.y) < 8f;
        }

        // ======================= owner: the brain =======================

        void TakeOver()
        {
            // another headset was running it: carry on from the last synced state
            target = targetPeer != 0 ? PlayerStats.Of(targetPeer) : null;
            if (mode == Mode.Attack || mode == Mode.Drop) mode = target ? Mode.Chase : Mode.Hunt;
            if (mode == Mode.Chase && !target) mode = Mode.Hunt;
            lastSeen = Time.time;
            path = null;
        }

        void Think()
        {
            EnsureGraph();
            if (Time.time >= nextSense)
            {
                nextSense = Time.time + 0.2f;
                TrackMotion();
                Sense();
            }

            // stopped to spin a web (BroodpincerWebSpinner): stands still unless it starts a chase
            if (Time.time < pausedUntil && (mode == Mode.Wander || mode == Mode.Hunt || mode == Mode.Idle))
            {
                speedNow = 0f;
                return;
            }

            switch (mode)
            {
                case Mode.Attack:
                    speedNow = 0f;
                    if (attack == null || !attack.IsAttacking) mode = target ? Mode.Chase : Mode.Hunt;
                    break;
                case Mode.Drop: UpdateDrop(); break;
                case Mode.Chase: UpdateChase(); break;
                case Mode.Hunt: UpdateHunt(); break;
                default: UpdateWander(); break;
            }

            targetPeer = target ? target.PeerId : 0;
            targetName = target ? target.DisplayName : "";
            huntName = prey ? prey.DisplayName : "";
        }

        void Sense()
        {
            if (mode == Mode.Attack || mode == Mode.Drop) return;
            PlayerStats seen = null; float seenDist = float.MaxValue;
            bool targetSeen = false; float targetDist = float.MaxValue;
            PlayerStats nearest = null; float nearestDist = float.MaxValue;
            noisy = null;

            foreach (var p in PlayerStats.All)
            {
                if (!p || p.IsDead) continue;
                var head = SlushcrawlerAI.PointOf(p);
                if (!OnMyLevel(head)) continue;
                float d = Vector3.Distance(Eye, head);
                if (d < nearestDist) { nearestDist = d; nearest = p; }
                bool chasingThem = p == target && mode == Mode.Chase;
                if (Sees(p, chasingThem))
                {
                    if (p == target) { targetSeen = true; targetDist = d; }
                    if (d < seenDist) { seenDist = d; seen = p; }
                }
                else if (d <= hearRange && motion.TryGetValue(p, out var m) && m.speed >= noiseSpeed) noisy = p;
            }

            // whoever it chases must still be alive and on its level
            if (target && (target.IsDead || !OnMyLevel(SlushcrawlerAI.PointOf(target))))
            {
                target = null; path = null;
                if (mode == Mode.Chase) mode = Mode.Hunt;
            }

            if (target && targetSeen)
            {
                lastSeen = Time.time; lastKnown = SlushcrawlerAI.PointOf(target);
                if (seen && seen != target && seenDist < targetDist * switchTargetRatio) StartChase(seen);
            }
            else if (seen) StartChase(seen);
            else if (target && mode == Mode.Chase && Time.time - lastSeen > giveUpAfter)
            {
                // lost them: back to hunting them (it's close now, so the short way)
                prey = target; target = null; mode = Mode.Hunt; path = null;
            }

            // hunting: whoever on its level is nearest
            if (mode != Mode.Chase)
            {
                if (nearest != prey) { prey = nearest; path = null; takingLongRoute = false; }
                if (prey && (mode == Mode.Wander || mode == Mode.Idle)) { mode = Mode.Hunt; path = null; }
                if (!prey && mode == Mode.Hunt) { mode = Mode.Wander; path = null; }
            }
        }

        /// Raycast sight only (no "too close" or noise triggers): rays from its eyes must reach the player.
        bool Sees(PlayerStats p, bool alreadyChasing)
        {
            return alreadyChasing
                ? MonsterSight.InView(Eye, transform.forward, transform.up, p, loseRange, 360f, surfaceLayers)
                : MonsterSight.InView(Eye, transform.forward, transform.up, p, sightRange, sightAngle, surfaceLayers);
        }

        void StartChase(PlayerStats p)
        {
            bool fresh = target != p || mode != Mode.Chase;
            target = p; prey = p; takingLongRoute = false;
            lastSeen = Time.time; lastKnown = SlushcrawlerAI.PointOf(p);
            if (mode != Mode.Attack && mode != Mode.Drop) mode = Mode.Chase;
            if (fresh) { path = null; nextRepath = 0f; }
        }

        // ---- chase

        void UpdateChase()
        {
            if (!target) { mode = Mode.Hunt; path = null; return; }
            var head = SlushcrawlerAI.PointOf(target);
            bool visible = Time.time - lastSeen < 0.5f;
            var surface = CurrentSurface();

            // in reach on the floor: strike
            if (surface == SpiderSurfaceGraph.Surface.Floor && attack && visible)
            {
                var rel = head - transform.position;
                float h = Vector3.Dot(rel, transform.up);
                var flat = Vector3.ProjectOnPlane(rel, transform.up);
                if (flat.magnitude <= attack.attackRange && h > -1.5f && h < 6.5f)
                {
                    speedNow = 0f;
                    if (attack.CanAttack) StartAttack();
                    else Turn(flat);
                    return;
                }
            }

            // on the ceiling near them: crawl across the ceiling until it is right above them, then jump down onto
            // the floor. If it can't get any closer across the ceiling (a hole, a ledge), it jumps down anyway.
            if (surface == SpiderSurfaceGraph.Surface.Ceiling && visible)
            {
                float across = Flat(head - transform.position).magnitude;
                if (across <= dropRange && TryStartDrop()) return;
                if (across <= directRange)
                {
                    if (DirectStep(new Vector3(head.x, transform.position.y, head.z), chaseSpeed, dropRange * 0.5f)) { path = null; return; }
                    if (TryStartDrop()) return;
                }
            }

            // close and on the floor: run straight at them
            if (surface == SpiderSurfaceGraph.Surface.Floor && visible && Time.time >= directBlockedUntil
                && Vector3.Distance(head, transform.position) <= directRange)
            {
                if (DirectStep(head, chaseSpeed, attack ? attack.attackRange * 0.8f : 2f)) { path = null; return; }
                directBlockedUntil = Time.time + 1f;
            }

            if (graph == null) { if (!DirectStep(visible ? head : lastKnown, chaseSpeed)) speedNow = 0f; return; }

            if (path == null || Time.time >= nextRepath)
            {
                nextRepath = Time.time + repathInterval;
                PlanTo(visible ? head : lastKnown, SpiderSurfaceGraph.Costs.Even, null);
            }
            FollowPath(chaseSpeed);
            if (speedNow <= 0f && visible) Turn(head - transform.position); // nowhere left to go: stare at them, don't spin
        }

        void StartAttack()
        {
            mode = Mode.Attack;
            speedNow = 0f;
            path = null;
            uint peer = target ? target.PeerId : 0;
            if (net) net.SendEventToAll(EvStrike, w => w.U32(peer));
            else OnStrikeEvent(peer);
        }

        // ---- drop off the ceiling

        bool TryStartDrop()
        {
            var from = transform.position + transform.up * 0.5f;
            if (!Physics.Raycast(from, Vector3.down, out var g, 30f, surfaceLayers, QueryTriggerInteraction.Ignore) || g.normal.y < 0.7f) return false;
            if (!OnMyLevel(g.point + Vector3.up * 0.5f)) return false; // never through a shaft into another level
            dropFrom = transform.position; dropTo = g.point; dropRot = transform.rotation;
            dropT = 0f; dropDur = Mathf.Clamp(Mathf.Sqrt(2f * Mathf.Max(0.5f, dropFrom.y - dropTo.y) / 9.81f), 0.35f, 1.6f);
            mode = Mode.Drop; path = null; speedNow = 0f;
            if (net) net.SendEventToAll(EvDrop); else OnDropEvent();
            return true;
        }

        void UpdateDrop()
        {
            dropT += Time.deltaTime;
            float k = Mathf.Clamp01(dropT / dropDur);
            transform.position = Vector3.Lerp(dropFrom, dropTo, k * k); // falls faster and faster
            var face = target ? Flat(SlushcrawlerAI.PointOf(target) - dropTo) : Flat(transform.forward);
            if (face.sqrMagnitude < 0.01f) face = Flat(dropRot * Vector3.forward);
            if (face.sqrMagnitude < 0.01f) face = Vector3.forward;
            transform.rotation = Quaternion.Slerp(dropRot, Quaternion.LookRotation(face, Vector3.up), Mathf.Clamp01(dropT / (dropDur * 0.7f)));
            if (k >= 1f) { mode = target ? Mode.Chase : Mode.Hunt; path = null; directBlockedUntil = 0f; }
        }

        // ---- hunt (hasn't seen anyone)

        void UpdateHunt()
        {
            if (!prey) { mode = Mode.Wander; path = null; return; }
            var preyPos = SlushcrawlerAI.PointOf(prey);
            if (graph == null)
            {
                if (!DirectStep(preyPos, huntSpeed)) speedNow = 0f;
                return;
            }

            bool done = path == null || pathIndex >= path.Count;
            if (Time.time >= nextRepath || (done && Time.time >= lastHuntPlan + 0.5f))
            {
                nextRepath = Time.time + huntReplan;
                int preyArea = graph.AreaOf(preyPos);
                int preyRoom = graph.RoomOf(preyArea, preyPos);
                bool replan = done
                    || (plannedRoom >= 0 && preyRoom >= 0 && graph.RoomHops(plannedRoom, preyRoom) >= 2)  // they moved away from where it was heading
                    || (takingLongRoute && noisy == prey)                                                   // heard them: stop going the long way
                    || (!takingLongRoute && plannedRoom != preyRoom);                                       // the short way follows them closely
                if (replan) PlanHunt(preyPos, preyArea, preyRoom, done && takingLongRoute);
            }
            FollowPath(huntSpeed);
        }

        void PlanHunt(Vector3 preyPos, int preyArea, int preyRoom, bool longRouteJustFinished)
        {
            var here = transform.position + transform.up * 0.5f;
            int myArea = graph.AreaOf(here);
            if (myArea < 0) { int n = graph.NearestNode(transform.position); myArea = n >= 0 ? graph.nodes[n].area : -1; }
            int myRoom = graph.RoomOf(myArea, here);
            int hops = myRoom >= 0 && preyRoom >= 0 ? graph.RoomHops(myRoom, preyRoom) : 0;

            // far away and it hasn't just finished a long tour: take the longest way round
            List<int> route = null;
            if (hops != int.MaxValue && hops >= longRouteRooms && !longRouteJustFinished && noisy != prey)
                route = graph.LongestRoomRoute(myRoom, preyRoom);
            bool[] allowed = null;
            if (route != null)
            {
                allowed = graph.AreasOfRoute(route);
                if (myArea >= 0) allowed[myArea] = true;
                if (preyArea >= 0) allowed[preyArea] = true;
            }

            var costs = Random.value < ceilingChance
                ? new SpiderSurfaceGraph.Costs { floor = 1.6f, wall = 1f, ceiling = 0.6f }   // creep along the ceiling
                : new SpiderSurfaceGraph.Costs { floor = 0.8f, wall = 1.2f, ceiling = 1.4f };
            PlanTo(preyPos, costs, allowed);
            if (path == null && allowed != null) { route = null; PlanTo(preyPos, costs, null); }

            takingLongRoute = route != null;
            routeRooms = route != null ? route.Count : (hops == int.MaxValue ? 0 : hops + 1);
            plannedRoom = preyRoom;
            lastHuntPlan = Time.time;
        }

        // ---- wander (nobody on its level)

        void UpdateWander()
        {
            if (Time.time < pauseUntil) { mode = Mode.Idle; speedNow = 0f; return; }
            mode = Mode.Wander;
            if (graph == null) { WanderOnFloor(); return; }
            if (path == null || pathIndex >= path.Count)
            {
                if (path != null) { path = null; pauseUntil = Time.time + Random.Range(pauseMin, pauseMax); speedNow = 0f; return; }
                var room = graph.areas[Random.Range(0, graph.RoomCount)];
                bool up = Random.value < 0.4f;
                var spot = up ? room.center + Vector3.up * (room.ceilY - room.floorY) : room.center;
                spot += new Vector3(Random.Range(-6f, 6f), 0f, Random.Range(-6f, 6f));
                PlanTo(spot, up ? new SpiderSurfaceGraph.Costs { floor = 1.5f, wall = 1f, ceiling = 0.7f } : SpiderSurfaceGraph.Costs.Even, null);
                takingLongRoute = false; plannedRoom = -1;
                if (path == null) { pauseUntil = Time.time + 1f; return; }
            }
            FollowPath(wanderSpeed);
        }

        Vector3 wanderPoint; bool hasWanderPoint;

        void WanderOnFloor()
        {
            if (!hasWanderPoint)
            {
                var c = Random.insideUnitCircle * fallbackLeash * 0.6f;
                wanderPoint = home + new Vector3(c.x, 0f, c.y);
                hasWanderPoint = true;
            }
            if (!DirectStep(wanderPoint, wanderSpeed) || Flat(wanderPoint - transform.position).magnitude < 1.5f)
            {
                hasWanderPoint = false; speedNow = 0f;
                pauseUntil = Time.time + Random.Range(pauseMin, pauseMax);
            }
        }

        // ======================= movement =======================

        SpiderSurfaceGraph.Surface CurrentSurface()
        {
            float y = transform.up.y;
            return y > 0.7f ? SpiderSurfaceGraph.Surface.Floor : y < -0.7f ? SpiderSurfaceGraph.Surface.Ceiling : SpiderSurfaceGraph.Surface.Wall;
        }

        /// Plans a crawl along the surface map to the point nearest `goal` (on the floor or ceiling of the
        /// goal's room or tunnel). allowed = rooms/tunnels it may pass through (null = anywhere on its level).
        void PlanTo(Vector3 goal, SpiderSurfaceGraph.Costs costs, bool[] allowed)
        {
            path = null;
            if (graph == null) return;
            var starts = StartNodes(allowed);
            if (starts.Count == 0) return;
            graph.Run(starts, costs, allowed);

            int goalArea = graph.AreaOf(goal);
            int best = PickGoal(goal, goalArea);
            if (best < 0 && goalArea >= 0) best = PickGoal(goal, -1);
            if (best < 0) return;
            path = graph.PathTo(best);
            pathIndex = 0; segS = 0f;
            // skip points it is already standing on (replanning every moment would otherwise make it twitch round)
            while (path != null && pathIndex < path.Count - 1 && Vector3.Distance(graph.nodes[path[pathIndex]].pos, transform.position) < 0.6f) pathIndex++;
            segFrom = transform.position; segFromN = transform.up;
        }

        int PickGoal(Vector3 goal, int area)
        {
            int best = -1; float bestScore = float.MaxValue;
            foreach (var n in graph.nodes)
            {
                if (n.surface == SpiderSurfaceGraph.Surface.Wall) continue;
                if (area >= 0 && n.area != area) continue;
                float d = graph.DistanceTo(n.id);
                if (d == float.MaxValue) continue;
                float score = d + 3f * Flat(n.pos - goal).magnitude;
                if (score < bestScore) { bestScore = score; best = n.id; }
            }
            return best;
        }

        /// Points it can crawl to from where it is right now: on the same kind of surface, nearby, nothing in between.
        List<(int, float)> StartNodes(bool[] allowed)
        {
            var list = new List<(int, float)>();
            var up = transform.up; var pos = transform.position;
            foreach (var n in graph.nodes)
            {
                if (allowed != null && !allowed[n.area]) continue;
                if (Vector3.Dot(n.normal, up) < 0.5f) continue;
                float d = Vector3.Distance(n.pos, pos);
                if (d > 14f) continue;
                if (Physics.Linecast(pos + up * 0.6f, n.pos + n.normal * 0.6f, surfaceLayers, QueryTriggerInteraction.Ignore)) continue;
                list.Add((n.id, d));
            }
            if (list.Count == 0)
            {
                int n = graph.NearestNode(pos, x => allowed == null || allowed[x.area]);
                if (n >= 0) list.Add((n, Vector3.Distance(graph.nodes[n].pos, pos) * 3f));
            }
            return list;
        }

        void FollowPath(float speed)
        {
            if (path == null || pathIndex >= path.Count) { speedNow = 0f; return; }
            float move = speed * Time.deltaTime;
            while (move > 0f && pathIndex < path.Count)
            {
                var n = graph.nodes[path[pathIndex]];
                float segLen = Mathf.Max(0.0001f, Vector3.Distance(segFrom, n.pos));
                float left = segLen - segS;
                if (move >= left) { move -= left; segFrom = n.pos; segFromN = n.normal; segS = 0f; pathIndex++; continue; }
                segS += move; move = 0f;
            }

            Vector3 pos, up, dir;
            if (pathIndex < path.Count)
            {
                var n = graph.nodes[path[pathIndex]];
                float t = segS / Mathf.Max(0.0001f, Vector3.Distance(segFrom, n.pos));
                pos = Vector3.Lerp(segFrom, n.pos, t);
                up = Vector3.Slerp(segFromN, n.normal, t).normalized;
                dir = n.pos - segFrom;
                if (dir.sqrMagnitude < 0.25f) dir = transform.forward; // a tiny hop to a point it's already on: don't spin round
            }
            else { pos = segFrom; up = segFromN; dir = transform.forward; }
            transform.position = pos;
            Pose(up, dir);
            speedNow = pathIndex < path.Count ? speed : 0f;
        }

        /// Runs straight across the floor at a point. Returns false if it can't (a wall, an edge, a hole,
        /// or the edge of its level is in the way).
        /// Works on the floor and upside down on the ceiling: it moves across whatever surface it is on.
        bool DirectStep(Vector3 point, float speed) => DirectStep(point, speed, attack ? attack.attackRange * 0.8f : 2f);

        bool DirectStep(Vector3 point, float speed, float stopAt)
        {
            var pos = transform.position;
            var up = transform.up.y >= 0f ? Vector3.up : Vector3.down; // floor or ceiling
            var to = Vector3.ProjectOnPlane(point - pos, up);
            float dist = to.magnitude;
            if (dist <= stopAt) { speedNow = 0f; Turn(to); return true; }
            var dir = to / dist;
            float step = Mathf.Min(speed * Time.deltaTime, dist - stopAt);
            if (Physics.SphereCast(pos + up * 2f, 1.2f, dir, out _, step + 2f, surfaceLayers, QueryTriggerInteraction.Ignore)) return false;
            var next = pos + dir * step;
            if (!Physics.Raycast(next + up * 2f, -up, out var g, 3.5f, surfaceLayers, QueryTriggerInteraction.Ignore) || Vector3.Dot(g.normal, up) < 0.6f) return false;
            if (!OnMyLevel(g.point + up * 0.5f)) return false;
            transform.position = g.point;
            Pose(g.normal, dir);
            speedNow = step / Mathf.Max(0.0001f, Time.deltaTime);
            return true;
        }

        void Pose(Vector3 up, Vector3 dir)
        {
            var fwd = Vector3.ProjectOnPlane(dir, up);
            if (fwd.sqrMagnitude < 0.0004f) fwd = Vector3.ProjectOnPlane(transform.forward, up);
            if (fwd.sqrMagnitude < 0.0004f) fwd = Vector3.ProjectOnPlane(-transform.up, up);
            if (fwd.sqrMagnitude < 0.0004f) return;
            var want = Quaternion.LookRotation(fwd, up);
            transform.rotation = Quaternion.Slerp(transform.rotation, want, 1f - Mathf.Exp(-turnSharpness * Time.deltaTime));
        }

        void Turn(Vector3 flatDir)
        {
            var fwd = Vector3.ProjectOnPlane(flatDir, transform.up);
            if (fwd.sqrMagnitude < 0.0004f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(fwd, transform.up), 1f - Mathf.Exp(-turnSharpness * Time.deltaTime));
        }

        // ======================= senses helpers =======================

        Vector3 Eye => transform.position + transform.up * eyeHeight;

        bool CanSee(Vector3 point)
        {
            var from = Eye;
            var d = point - from;
            return !Physics.Raycast(from, d.normalized, d.magnitude - 0.2f, surfaceLayers, QueryTriggerInteraction.Ignore);
        }

        void TrackMotion()
        {
            foreach (var p in PlayerStats.All)
            {
                if (!p) continue;
                var pos = SlushcrawlerAI.PointOf(p);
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

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        // ======================= animation (every headset) =======================

        void Animate()
        {
            bool owner = net == null || net.IsOwner;
            if (owner)
            {
                float v = speedNow;
                if (v < 0.05f) { animState = 0; animSpeed = 1f; }
                else if (v > (walkClipSpeed + runClipSpeed) * 0.5f) { animState = 2; animSpeed = Mathf.Clamp(v / runClipSpeed, 0.4f, maxAnimSpeed); }
                else { animState = 1; animSpeed = Mathf.Clamp(v / walkClipSpeed, 0.4f, maxAnimSpeed); }
            }
            if ((attack && attack.IsAttacking) || Time.time < oneShotUntil) { playingState = -1; return; } // a strike or a drop is playing
            if (animState == playingState && Mathf.Abs(animSpeed - playingSpeed) < 0.05f) return;
            string clip = animState == 2 ? runClip : animState == 1 ? walkClip : idleClip;
            bool speedOnly = animState == playingState;
            if (clipPlayer && clipPlayer.Has(clip))
            {
                if (speedOnly) clipPlayer.SetSpeed(animSpeed);
                else clipPlayer.Play(clip, crossFade, true, false, animSpeed);
            }
            else if (legacyAnimation && legacyAnimation[clip] != null)
            {
                var st = legacyAnimation[clip];
                st.wrapMode = WrapMode.Loop;
                st.speed = animSpeed;
                if (!speedOnly) legacyAnimation.CrossFade(clip, crossFade);
            }
            playingState = animState; playingSpeed = animSpeed;
        }

        /// Stands still for a moment (roaming or hunting only; seeing someone still starts a chase).
        public void PauseFor(float seconds) { pausedUntil = Mathf.Max(pausedUntil, Time.time + seconds); }

        /// Plays a one-shot clip (WebSpit) over its walk/idle for up to maxSeconds, on this headset.
        public void PlayOneShot(string clip, float maxSeconds)
        {
            if ((attack && attack.IsAttacking) || mode == Mode.Drop) return;
            float len = 0f;
            if (clipPlayer && clipPlayer.Has(clip)) len = clipPlayer.Play(clip, 0.15f, loop: false, restart: true);
            else if (legacyAnimation && legacyAnimation[clip] != null) { legacyAnimation[clip].wrapMode = WrapMode.Once; legacyAnimation.CrossFade(clip, 0.15f); len = legacyAnimation[clip].length; }
            if (len > 0f) oneShotUntil = Time.time + Mathf.Min(len, maxSeconds);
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
            if (eventId == EvStrike) OnStrikeEvent(r.U32());
            else if (eventId == EvDrop) OnDropEvent();
        }

        void OnStrikeEvent(uint peer)
        {
            if (!attack) return;
            bool owner = net == null || net.IsOwner;
            attack.DrivenAttack(owner, PlayerStats.Of(peer));
        }

        void OnDropEvent()
        {
            float len = 0f;
            if (clipPlayer && clipPlayer.Has(dropClip)) len = clipPlayer.Play(dropClip, 0.1f, loop: false, restart: true);
            else if (legacyAnimation && legacyAnimation[dropClip] != null) { legacyAnimation[dropClip].wrapMode = WrapMode.Once; legacyAnimation.CrossFade(dropClip, 0.1f); len = legacyAnimation[dropClip].length; }
            oneShotUntil = Time.time + Mathf.Min(len, 1.3f);
        }

        // ======================= editor view =======================

        void OnDrawGizmosSelected()
        {
            if (graph == null) return;
            foreach (var n in graph.nodes)
            {
                Gizmos.color = n.surface == SpiderSurfaceGraph.Surface.Floor ? new Color(0.3f, 1f, 0.3f, 0.6f)
                    : n.surface == SpiderSurfaceGraph.Surface.Ceiling ? new Color(0.4f, 0.6f, 1f, 0.6f) : new Color(1f, 0.8f, 0.2f, 0.6f);
                Gizmos.DrawSphere(n.pos, 0.25f);
                foreach (var m in n.links) if (m > n.id) Gizmos.DrawLine(n.pos, graph.nodes[m].pos);
            }
            if (path != null)
            {
                Gizmos.color = Color.red;
                var prev = transform.position;
                for (int i = pathIndex; i < path.Count; i++) { var p = graph.nodes[path[i]].pos; Gizmos.DrawLine(prev, p); prev = p; }
            }
            Gizmos.color = new Color(1f, 0.9f, 0.2f, 0.25f);
            Gizmos.DrawWireSphere(transform.position, sightRange);
        }
    }
}
