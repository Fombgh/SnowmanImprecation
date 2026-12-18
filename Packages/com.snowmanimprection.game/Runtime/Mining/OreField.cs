// Snowman Imprection - ores in the deep mines
// One object runs every ore spot on the map (the OreSpawn_L<layer>_* markers on the deep levels' walls).
// Which ore grows where is rolled by rarity per mine layer:
//   layer 1: lots of carbon, a bit of iron       layer 2: more iron, less carbon, a tiny bit of gold
//   layer 3: lots of gold and iron, few carbon
// and its size (level 1, 2 or 3) by levelWeights. Only the pickaxe breaks ores (PickaxeWeapon calls OreNode).
// Hits to break: carbon 3/6/12, iron 5/10/15, gold 6/12/18 (level 1/2/3). A broken ore drops as many ore
// items as its level (physical items you pick up with the grip, see OreItem), and 5 minutes later a new ore is rolled on an empty spot of the same layer.
//
// Multiplayer: the headset that owns this NetEntity decides everything (spawns, hit counts, breaks, who picked
// up an item) and tells everyone with events; a rolling snapshot of the spots keeps late joiners in step.

using System;
using System.Collections.Generic;
using SnowmanImprection.Audio;
using SnowmanImprection.Net;
using UnityEngine;

namespace SnowmanImprection.Mining
{
    public enum OreKind : byte { None = 0, Carbon = 1, Iron = 2, Gold = 3 }

    [Serializable]
    public struct OreSpot
    {
        public Vector3 position;
        [Tooltip("Up = out of the wall.")]
        public Quaternion rotation;
        [Tooltip("Deep mine layer 1, 2 or 3.")]
        public int layer;
    }

    [RequireComponent(typeof(NetEntity))]
    [DisallowMultipleComponent]
    public class OreField : MonoBehaviour, INetEntityState, INetEntityEvents
    {
        public OreSpot[] spots = new OreSpot[0];

        [Header("Models")]
        [Tooltip("Carbon L1-3, Iron L1-3, Gold L1-3 (Samples~/Ores).")]
        public GameObject[] oreModels = new GameObject[9];
        [Tooltip("Dropped item for Carbon, Iron, Gold.")]
        public GameObject[] itemModels = new GameObject[3];
        [Tooltip("Dropped items are scaled by this (the models are about 12 cm).")]
        public float itemScale = 1.6f;

        [Header("Rarity per layer (weights: x = carbon, y = iron, z = gold)")]
        public Vector3 layer1 = new Vector3(80, 20, 0);
        public Vector3 layer2 = new Vector3(35, 55, 10);
        public Vector3 layer3 = new Vector3(15, 40, 45);
        [Tooltip("Weights for ore level 1, 2, 3.")]
        public Vector3 levelWeights = new Vector3(55, 30, 15);
        [Tooltip("Share of each layer's spots that have an ore.")]
        [Range(0.1f, 1f)] public float fill = 0.7f;

        [Header("Breaking")]
        public int[] carbonHits = { 3, 6, 12 };
        [UnityEngine.Serialization.FormerlySerializedAs("silverHits")]
        public int[] ironHits = { 5, 10, 15 };
        public int[] goldHits = { 6, 12, 18 };
        [Tooltip("Seconds until a broken ore grows back (on an empty spot of the same layer).")]
        public float respawnSeconds = 300f;
        [Tooltip("Seconds a dropped item stays before it disappears.")]
        public float itemLifetime = 300f;

        public static OreField Instance { get; private set; }

        const byte EvHit = 40, EvHitFx = 41, EvBreak = 42, EvSpawn = 43, EvCollect = 44, EvCollected = 45,
                   EvItemGrab = 46, EvItemPose = 47, EvItemRest = 48;
        const int SnapshotPerSend = 24;

        NetEntity net;
        byte[] code;        // 0 = empty, else (kind-1)*3 + level
        byte[] hits;
        float[] lastEvent;
        OreNode[] nodes;
        readonly List<float>[] respawnAt = { new(), new(), new(), new() };
        readonly Dictionary<uint, OreItem> items = new();
        readonly HashSet<uint> taken = new();
        uint serial;
        int snapCursor;
        float nextFillCheck;
        System.Random rng;

        public static int Code(OreKind k, int level) => k == OreKind.None ? 0 : ((int)k - 1) * 3 + Mathf.Clamp(level, 1, 3);
        public static OreKind KindOf(int code) => code <= 0 ? OreKind.None : (OreKind)((code - 1) / 3 + 1);
        public static int LevelOf(int code) => code <= 0 ? 0 : (code - 1) % 3 + 1;
        static uint LocalPeer => SnowmanNetwork.Instance ? SnowmanNetwork.Instance.LocalId : 0;

        public int HitsToBreak(OreKind k, int level)
        {
            var t = k == OreKind.Gold ? goldHits : k == OreKind.Iron ? ironHits : carbonHits;
            return Mathf.Max(1, t[Mathf.Clamp(level - 1, 0, t.Length - 1)]);
        }

        void Awake()
        {
            Instance = this;
            net = GetComponent<NetEntity>();
            int n = spots.Length;
            code = new byte[n]; hits = new byte[n]; lastEvent = new float[n]; nodes = new OreNode[n];
            rng = new System.Random(Environment.TickCount);
            serial = (uint)rng.Next(1, 1 << 20) << 8;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void Start()
        {
            // Everyone rolls a first layout so single player works at once; in a room the owner's snapshot wins.
            for (int layer = 1; layer <= 3; layer++)
            {
                var list = SpotsOf(layer);
                Shuffle(list);
                int want = Mathf.RoundToInt(list.Count * fill);
                for (int i = 0; i < want; i++) SetSpot(list[i], (byte)Roll(layer), 0);
            }
        }

        // ------------------------------------------------------------------ rolling
        List<int> SpotsOf(int layer)
        {
            var l = new List<int>();
            for (int i = 0; i < spots.Length; i++) if (spots[i].layer == layer) l.Add(i);
            return l;
        }

        void Shuffle(List<int> l) { for (int i = l.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (l[i], l[j]) = (l[j], l[i]); } }

        int Pick(Vector3 w)
        {
            float total = Mathf.Max(0, w.x) + Mathf.Max(0, w.y) + Mathf.Max(0, w.z);
            if (total <= 0) return 0;
            double r = rng.NextDouble() * total;
            if ((r -= Mathf.Max(0, w.x)) < 0) return 0;
            if ((r -= Mathf.Max(0, w.y)) < 0) return 1;
            return 2;
        }

        int Roll(int layer)
        {
            var w = layer <= 1 ? layer1 : layer == 2 ? layer2 : layer3;
            var kind = (OreKind)(Pick(w) + 1);
            int level = Pick(levelWeights) + 1;
            return Code(kind, level);
        }

        // ------------------------------------------------------------------ showing a spot
        void SetSpot(int i, byte c, byte h)
        {
            hits[i] = h;
            if (code[i] == c && (c == 0 || nodes[i])) return;
            code[i] = c;
            if (nodes[i]) { nodes[i].gameObject.SetActive(false); Destroy(nodes[i].gameObject); nodes[i] = null; }
            if (c == 0) return;
            var model = c - 1 < oreModels.Length ? oreModels[c - 1] : null;
            GameObject go = model ? Instantiate(model, spots[i].position, spots[i].rotation, transform)
                                  : Placeholder(c, spots[i]);
            go.name = $"Ore_{KindOf(c)}_L{LevelOf(c)} #{i}";
            var node = go.AddComponent<OreNode>();
            node.Init(this, i, KindOf(c), LevelOf(c));
            nodes[i] = node;
        }

        GameObject Placeholder(int c, OreSpot s)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(s.position + s.rotation * Vector3.up * 0.2f, s.rotation);
            go.transform.localScale = Vector3.one * (0.3f + 0.15f * LevelOf(c));
            var k = KindOf(c);
            go.GetComponent<Renderer>().material.color = k == OreKind.Gold ? new Color(1f, 0.75f, 0.2f) : k == OreKind.Iron ? new Color(0.45f, 0.42f, 0.4f) : new Color(0.05f, 0.05f, 0.06f);
            return go;
        }

        // ------------------------------------------------------------------ hits (called by OreNode)
        /// The local pickaxe hit this ore: play it here now, and let the owner count it.
        internal void LocalHit(OreNode node, Vector3 point)
        {
            PlayHit(node, point);
            net.SendEventToOwner(EvHit, w => { w.U16((ushort)node.Spot); w.U8(code[node.Spot]); w.U32(LocalPeer); w.Vec3(point); });
        }

        void PlayHit(OreNode node, Vector3 point)
        {
            GameSounds.PlayAt(GameSounds.Pick($"Ore_{node.Kind}_Hit"), point, 0.9f, 1.5f, 25f, UnityEngine.Random.Range(0.94f, 1.06f));
            node.Shake();
        }

        public void OnNetEvent(uint fromPeer, byte eventId, NetReader r)
        {
            switch (eventId)
            {
                case EvHit:
                {
                    if (!net.IsOwner) return;
                    int i = r.U16(); byte c = r.U8(); uint hitter = r.U32(); Vector3 p = r.Vec3();
                    if (i >= spots.Length || code[i] == 0 || code[i] != c) return;
                    int h = hits[i] + 1;
                    if (h >= HitsToBreak(KindOf(c), LevelOf(c)))
                    {
                        uint s = ++serial;
                        net.SendEventToAll(EvBreak, w => { w.U16((ushort)i); w.U8(c); w.U32(s); });
                    }
                    else net.SendEventToAll(EvHitFx, w => { w.U16((ushort)i); w.U8((byte)h); w.U32(hitter); w.Vec3(p); });
                    break;
                }
                case EvHitFx:
                {
                    int i = r.U16(); byte h = r.U8(); uint hitter = r.U32(); Vector3 p = r.Vec3();
                    if (i >= spots.Length) return;
                    hits[i] = h; lastEvent[i] = Time.time;
                    if (hitter != LocalPeer && nodes[i]) PlayHit(nodes[i], p);
                    break;
                }
                case EvBreak:
                {
                    int i = r.U16(); byte c = r.U8(); uint s = r.U32();
                    if (i >= spots.Length) return;
                    Break(i, c, s);
                    break;
                }
                case EvSpawn:
                {
                    int i = r.U16(); byte c = r.U8(); bool regrow = r.Bool();
                    if (i >= spots.Length) return;
                    lastEvent[i] = Time.time;
                    SetSpot(i, c, 0);
                    var q = respawnAt[Mathf.Clamp(spots[i].layer, 0, 3)];
                    if (regrow && q.Count > 0) q.RemoveAt(0);
                    break;
                }
                case EvCollect:
                {
                    if (!net.IsOwner) return;
                    uint id = r.U32(); bool toInv = r.Remaining > 0 && r.Bool();
                    if (taken.Contains(id) || !items.TryGetValue(id, out var it) || !it) return;
                    taken.Add(id);
                    byte kind = (byte)it.Kind;
                    net.SendEventToAll(EvCollected, w => { w.U32(id); w.U32(fromPeer); w.U8(kind); w.Bool(toInv); });
                    break;
                }
                case EvCollected:
                {
                    uint id = r.U32(); uint who = r.U32(); var kind = (OreKind)r.U8(); bool toInv = r.Remaining > 0 && r.Bool();
                    taken.Add(id);
                    Vector3 at = transform.position;
                    if (items.TryGetValue(id, out var it) && it) { at = it.transform.position; Destroy(it.gameObject); }
                    items.Remove(id);
                    if (who == LocalPeer && toInv)
                    {
                        int total = OreInventory.Add(kind, 1);
                        GameSounds.PlayAt(GameSounds.Get("Ore_Pickup"), at, 0.8f, 1f, 8f);
                        OreItem.Popup(at, $"+1 {OreInventory.Name(kind)}  ({total})", kind);
                    }
                    break;
                }
                case EvItemGrab:
                {
                    uint id = r.U32();
                    if (fromPeer == LocalPeer || !items.TryGetValue(id, out var it) || !it) return;
                    it.RemoteGrabbed(fromPeer < LocalPeer);
                    break;
                }
                case EvItemPose:
                {
                    uint id = r.U32(); Vector3 p = r.Vec3(); Quaternion q = r.Quat();
                    if (fromPeer == LocalPeer || !items.TryGetValue(id, out var it) || !it) return;
                    it.RemotePose(p, q);
                    break;
                }
                case EvItemRest:
                {
                    uint id = r.U32(); Vector3 p = r.Vec3(); Quaternion q = r.Quat();
                    if (fromPeer == LocalPeer || !items.TryGetValue(id, out var it) || !it) return;
                    it.RemoteRest(p, q);
                    break;
                }
            }
        }

        void Break(int i, byte c, uint s)
        {
            lastEvent[i] = Time.time;
            var spot = spots[i];
            Vector3 center = spot.position + spot.rotation * Vector3.up * 0.25f;
            if (nodes[i]) { center = nodes[i].Center; nodes[i].gameObject.SetActive(false); Destroy(nodes[i].gameObject); nodes[i] = null; }
            code[i] = 0; hits[i] = 0;
            var kind = KindOf(c); int level = LevelOf(c);
            if (kind == OreKind.None) return;
            GameSounds.PlayAt(GameSounds.Get($"Ore_{kind}_Break"), center, 1f, 2f, 30f);
            respawnAt[Mathf.Clamp(spot.layer, 0, 3)].Add(Time.time + respawnSeconds);
            // level 1 drops 1 item, level 2 drops 2, level 3 drops 3
            var rand = new System.Random((int)(s * 2654435761u) ^ i);
            Vector3 outward = spot.rotation * Vector3.up;
            for (int j = 0; j < level; j++)
            {
                uint id = s * 4 + (uint)j;
                if (taken.Contains(id)) continue;
                var model = itemModels.Length > (int)kind - 1 ? itemModels[(int)kind - 1] : null;
                var item = OreItem.Create(this, id, kind, model, itemScale, center, outward, rand, itemLifetime);
                items[id] = item;
            }
        }

        // ------------------------------------------------------------------ items (called by OreItem)
        internal void RequestCollect(OreItem item, bool toInventory) => net.SendEventToOwner(EvCollect, w => { w.U32(item.Id); w.Bool(toInventory); });
        internal void SendItemGrab(OreItem item) => net.SendEventToAll(EvItemGrab, w => w.U32(item.Id));
        internal void SendItemPose(OreItem item, Vector3 p, Quaternion q) => net.SendEventToAll(EvItemPose, w => { w.U32(item.Id); w.Vec3(p); w.Quat(q); });
        internal void SendItemRest(OreItem item, Vector3 p, Quaternion q) => net.SendEventToAll(EvItemRest, w => { w.U32(item.Id); w.Vec3(p); w.Quat(q); });
        internal void ItemExpired(OreItem item) { items.Remove(item.Id); }

        // ------------------------------------------------------------------ regrowing (owner)
        void Update()
        {
            if (!net.IsOwner) return;
            for (int layer = 1; layer <= 3; layer++)
            {
                var q = respawnAt[layer];
                if (q.Count == 0 || q[0] > Time.time) continue;
                var empty = new List<int>();
                for (int i = 0; i < spots.Length; i++) if (spots[i].layer == layer && code[i] == 0) empty.Add(i);
                if (empty.Count == 0) { q.RemoveAt(0); continue; }
                int spot = empty[rng.Next(empty.Count)];
                byte c = (byte)Roll(layer);
                net.SendEventToAll(EvSpawn, w => { w.U16((ushort)spot); w.U8(c); w.Bool(true); });
            }
            // A headset that took over (or joined late) has no timers for ores broken before: keep each layer topped up.
            if (Time.time < nextFillCheck) return;
            nextFillCheck = Time.time + 10f;
            for (int layer = 1; layer <= 3; layer++)
            {
                int total = 0, full = 0;
                for (int i = 0; i < spots.Length; i++) if (spots[i].layer == layer) { total++; if (code[i] != 0) full++; }
                int missing = Mathf.RoundToInt(total * fill) - full - respawnAt[layer].Count;
                for (int k = 0; k < missing; k++) respawnAt[layer].Add(Time.time + respawnSeconds);
            }
        }

        // ------------------------------------------------------------------ snapshot for late joiners
        public void WriteState(NetWriter w)
        {
            int n = spots.Length;
            int count = Mathf.Min(SnapshotPerSend, n);
            w.U16((ushort)snapCursor); w.U8((byte)count);
            for (int k = 0; k < count; k++) { int i = (snapCursor + k) % n; w.U8(code[i]); w.U8(hits[i]); }
            snapCursor = n > 0 ? (snapCursor + count) % n : 0;
        }

        public void ReadState(NetReader r)
        {
            int start = r.U16(), count = r.U8(), n = spots.Length;
            for (int k = 0; k < count; k++)
            {
                byte c = r.U8(), h = r.U8();
                if (n == 0) continue;
                int i = (start + k) % n;
                if (Time.time - lastEvent[i] < 3f) continue; // a newer event beat this snapshot here
                SetSpot(i, c, h);
            }
        }
    }
}
