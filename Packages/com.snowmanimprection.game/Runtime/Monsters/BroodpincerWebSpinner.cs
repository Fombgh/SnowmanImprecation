// Snowman Imprection - the Broodpincer spins sticky webs
// Every now and then the spider in the mines plays its WebSpit clip and leaves a sticky web on the floor:
//   * while it roams or hunts, it stops for a moment and spins one where it stands (or on the floor below it
//     when it's on the ceiling), so its tunnels fill up with webs over time;
//   * while it chases someone it can see, it spits one at their feet instead.
// Anyone who touches a web is slowed (SpiderWeb + WebSlow). Webs fall apart after a while, and each spider
// keeps at most a few. The headset running the spider decides when and where; every headset makes the web.
//
// Put it on the Broodpincer next to BroodpincerAI (Build Game Scene does this).

using System.Collections.Generic;
using SnowmanImprection.Net;
using UnityEngine;

namespace SnowmanImprection.Monsters
{
    [RequireComponent(typeof(BroodpincerAI))]
    [DisallowMultipleComponent]
    public class BroodpincerWebSpinner : MonoBehaviour, INetEntityEvents
    {
        [Header("When")]
        [Tooltip("Seconds between webs while it roams or hunts (random between the two).")]
        [Min(1f)] public float minInterval = 16f;
        [Min(1f)] public float maxInterval = 32f;
        [Tooltip("Seconds between webs spat at someone it is chasing.")]
        [Min(1f)] public float chaseInterval = 9f;
        [Tooltip("It only spits at players within this range (metres).")]
        [Min(1f)] public float spitRange = 16f;
        [Tooltip("How long it stops to spin a web (seconds).")]
        [Min(0f)] public float spinPause = 1.6f;

        [Header("The webs")]
        [Min(0.5f)] public float webRadius = 3.2f;
        [Tooltip("Seconds before a web falls apart.")]
        [Min(5f)] public float webLifetime = 150f;
        [Tooltip("Most webs this spider keeps at once (the oldest goes first).")]
        [Min(1)] public int maxWebs = 6;
        [Tooltip("Top speed of a stuck player (m/s, before player size).")]
        [Min(0.1f)] public float slowSpeed = 1.1f;
        [Tooltip("Build Game Scene gives it the same silk material as the mines' webs.")]
        public Material webMaterial;

        [Header("Animation")]
        public string spinClip = "WebSpit";

        const byte EvWeb = 40;

        NetEntity net;
        BroodpincerAI ai;
        float nextWeb, nextSpit;
        int count;
        readonly Queue<SpiderWeb> webs = new();

        void Awake()
        {
            net = GetComponent<NetEntity>();
            ai = GetComponent<BroodpincerAI>();
        }

        void Start()
        {
            nextWeb = Time.time + Random.Range(6f, maxInterval);
            nextSpit = Time.time + chaseInterval * 0.5f;
        }

        void Update()
        {
            if (net && !net.IsOwner) return;
            var health = GetComponent<MonsterHealth>();
            if (health && health.IsDead) return;
            var mode = ai.CurrentMode;

            if (mode == BroodpincerAI.Mode.Chase && ai.Target && Time.time >= nextSpit)
            {
                nextSpit = Time.time + chaseInterval;
                var head = SlushcrawlerAI.PointOf(ai.Target);
                if (Vector3.Distance(head, transform.position) <= spitRange && FloorBelow(head, out var p, out var n))
                    Send(p, n, false);
                return;
            }

            if ((mode == BroodpincerAI.Mode.Wander || mode == BroodpincerAI.Mode.Hunt) && Time.time >= nextWeb)
            {
                nextWeb = Time.time + Random.Range(minInterval, Mathf.Max(minInterval, maxInterval));
                if (FloorBelow(transform.position + transform.up * 0.5f, out var p, out var n)) Send(p, n, true);
            }
        }

        bool FloorBelow(Vector3 from, out Vector3 point, out Vector3 normal)
        {
            point = normal = default;
            int mask = ai.surfaceLayers.value != 0 ? ai.surfaceLayers.value : Physics.DefaultRaycastLayers;
            if (!Physics.Raycast(from, Vector3.down, out var hit, 30f, mask, QueryTriggerInteraction.Ignore)) return false;
            if (hit.normal.y < 0.6f || !ai.OnMyLevel(hit.point + Vector3.up * 0.5f)) return false;
            point = hit.point; normal = hit.normal;
            return true;
        }

        void Send(Vector3 p, Vector3 n, bool pause)
        {
            if (pause) ai.PauseFor(spinPause);
            if (net) net.SendEventToAll(EvWeb, w => { w.Vec3(p); w.Vec3(n); });
            else MakeWeb(p, n);
        }

        public void OnNetEvent(uint fromPeer, byte eventId, NetReader r)
        {
            if (eventId != EvWeb) return;
            var p = r.Vec3(); var n = r.Vec3();
            MakeWeb(p, n);
        }

        void MakeWeb(Vector3 p, Vector3 n)
        {
            ai.PlayOneShot(spinClip, 1.4f);
            var web = SpiderWeb.Spawn(p, n, webRadius, webMaterial, webLifetime, unchecked((int)(GetInstanceID() * 7 + count++)));
            web.slowSpeed = slowSpeed;
            webs.Enqueue(web);
            while (webs.Count > maxWebs)
            {
                var old = webs.Dequeue();
                if (old) old.lifetime = old.Age + 1.5f; // the oldest shrivels away over the next 1.5 s
            }
        }

        void OnDestroy()
        {
            foreach (var w in webs) if (w) Destroy(w.gameObject);
        }
    }
}
