// Snowman Imprection - multiplayer tools (pickaxe, torch, anything you can pick up and carry)
// Put on a Grabbable prefab (Build Game Scene does it for the pickaxe and torch). Then the item is shared:
//  - when you take one out of the shop box, everyone in the room gets the same item;
//  - everyone sees it in your mitten, on your back, or lying where you dropped it;
//  - anyone can pick it up when it's lying around (or waiting in the box). Whoever grabs it last runs it.
//
// Back stash: let go of a tool while your hand is behind your shoulder and it clips onto your back
// (left hand -> over the left shoulder, right hand -> over the right; two tools fit). Reach over your
// shoulder and grab to take it back. Other players see it on your back but can't take it off you.
//
// Ownership: the headset of the player who last grabbed (or bought) the item sends its state. Each grab
// bumps a version number; if two players grab at the same moment the lower player id wins and the other
// one's hand lets go. When a player leaves, the items they had drop where they were and the player with
// the lowest id carries on running them.
// Late joiners get every item straight away (each owner sends its items when a new headset links up).

using System.Collections.Generic;
using SnowmanImprection.Lobby;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.Net
{
    [DefaultExecutionOrder(200)] // after the avatars and remote players have been posed this frame
    [RequireComponent(typeof(Grabbable))]
    public class NetItem : MonoBehaviour
    {
        [Tooltip("Same on every headset: how other headsets find the prefab to spawn. Empty = the object's name.")]
        public string kind = "";
        [Tooltip("Can be clipped onto your back (tools). Off for things like ore chunks.")]
        public bool stashable = true;
        [Tooltip("How far (metres, scaled by PlayerSize) the grip sits below the middle of your back when stashed.")]
        public float stashGripDrop = 0.12f;
        [Tooltip("How far the tool leans towards the shoulder when stashed (degrees).")]
        public float stashTilt = 35f;
        [Tooltip("How far out from your head (flat, metres, scaled by PlayerSize) your hand can be to stash a tool.")]
        public float stashReach = 0.75f;
        [Tooltip("Your hand must be at least this far behind your eyes (metres, scaled; negative = behind). 0.05 lets a hand right beside your ear count.")]
        public float stashBehind = 0.05f;

        public enum Mode : byte { Free = 0, HeldLeft = 1, HeldRight = 2, Back = 3 }

        public uint Id { get; private set; }
        /// This headset runs the item (it's yours or nobody else's).
        public bool IsMine => mine;
        public Mode Current => mode;
        public bool IsStashed => mine && mode == Mode.Back;

        // ------------------------------------------------------------------ registry
        static readonly Dictionary<uint, NetItem> items = new();
        static readonly List<GameObject> extraPrefabs = new();
        static bool spawningRemote; static uint spawningId;
        static readonly System.Random rng = new(System.Environment.TickCount ^ 0x5a17);

        /// Extra prefabs remote headsets may need to spawn (the shop box's items are found on their own).
        public static void RegisterPrefab(GameObject prefab) { if (prefab && !extraPrefabs.Contains(prefab)) extraPrefabs.Add(prefab); }

        /// Remove an item for everyone (selling it, using it up). Plain Destroy only removes your copy.
        public static void DestroyEverywhere(GameObject go)
        {
            if (!go) return;
            var ni = go.GetComponent<NetItem>();
            var net = SnowmanNetwork.Instance;
            if (ni && net && net.Status == NetStatus.InRoom)
            {
                var w = net.Begin(NetMsg.Item); w.U8(OpDespawn); w.U32(ni.Id);
                net.SendToAll(w, true);
            }
            Destroy(go);
        }

        // ------------------------------------------------------------------ state
        Grabbable grab; Rigidbody rb; Collider[] cols;
        bool mine = true, losing, registered;
        uint owner; ushort version;
        Mode mode = Mode.Free;
        int stashSlot = -1;          // 0 = over the left shoulder, 1 = over the right
        Vector3 netPos, relPos; Quaternion netRot = Quaternion.identity, relRot = Quaternion.identity;
        bool hasNet, hasRel;
        float nextSend;
        RigidbodyInterpolation interp;

        void Awake()
        {
            grab = GetComponent<Grabbable>(); rb = GetComponent<Rigidbody>(); cols = GetComponentsInChildren<Collider>(true);
            interp = rb ? rb.interpolation : RigidbodyInterpolation.None;
            grab.OnGrabbed += Grabbed;
            grab.OnReleased += Released;
            if (spawningRemote) { Id = spawningId; mine = false; Register(); }
        }

        void Start()
        {
            if (string.IsNullOrEmpty(kind)) kind = CleanName(name);
            if (registered) return;
            // spawned on this headset (bought from the box): a new item that everyone else should get too
            do Id = (uint)rng.Next(1, int.MaxValue) ^ ((uint)rng.Next(0, 2) << 31); while (Id == 0 || items.ContainsKey(Id));
            mine = true;
            var net = SnowmanNetwork.Instance;
            owner = net ? net.LocalId : 0;
            Register();
            if (net && net.Status == NetStatus.InRoom) SendSpawn(net, 0);
        }

        void Register() { registered = true; items[Id] = this; NetItemHub.Ensure(); }

        void OnDestroy() { if (items.TryGetValue(Id, out var e) && e == this) items.Remove(Id); }

        static string CleanName(string n) { int i = n.IndexOf("(Clone)"); return (i >= 0 ? n.Substring(0, i) : n).Trim(); }

        // ------------------------------------------------------------------ local hands
        void Grabbed(Grabbable g)
        {
            stashSlot = -1;
            grab.grabRadiusBonus = 0f;
            mode = g.IsHeldLeft ? Mode.HeldLeft : Mode.HeldRight;
            var net = SnowmanNetwork.Instance;
            if (!mine)
            {   // taking it: from now on this headset runs it
                version++;
                mine = true;
                owner = net ? net.LocalId : 0;
            }
            if (rb) rb.interpolation = RigidbodyInterpolation.Interpolate;
            SendStateNow(true);
        }

        void Released(Grabbable g)
        {
            if (losing) return;
            if (stashable && TryStash(g.LastHand)) { SendStateNow(true); return; }
            mode = Mode.Free;
            if (rb) rb.interpolation = interp;
            SendStateNow(true);
        }

        bool TryStash(KeyPresser hand)
        {
            var anchor = NetItemHub.LocalBackAnchor();
            if (!hand || !anchor) return false;
            float size = PlayerSize.Current;
            // Behind you = behind your eyes, measured from your head. (It used to be measured from the back anchor,
            // which sits on the back of the big snowman body ball, about 0.6 m behind your real back: a hand
            // reaching over your shoulder was always "in front" of it, so nothing ever stashed.)
            var cam = Camera.main;
            Transform head = cam ? cam.transform : anchor;
            Vector3 fwd = Vector3.ProjectOnPlane(head == anchor ? anchor.forward : anchor.forward + head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.ProjectOnPlane(anchor.forward, Vector3.up);
            fwd.Normalize();
            Vector3 d = hand.transform.position - head.position;
            Vector3 flat = Vector3.ProjectOnPlane(d, Vector3.up);
            if (Vector3.Dot(d, fwd) > stashBehind * size) return false;                // not behind you
            if (flat.magnitude > stashReach * size) return false;                       // too far out to the side
            if (d.y > 0.6f * size || d.y < -1.3f * size) return false;                  // way above your head or down by your feet

            int want = hand.isLeftHand ? 0 : 1;
            int slot = SlotFree(want) ? want : SlotFree(1 - want) ? 1 - want : -1;
            if (slot < 0) return false; // both shoulders full: it just drops
            stashSlot = slot;
            mode = Mode.Back;
            if (rb)
            {
                rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
                rb.interpolation = RigidbodyInterpolation.None; // we place it every frame
            }
            foreach (var c in cols) if (c) c.isTrigger = true; // doesn't bump you, can't be climbed on
            grab.grabRadiusBonus = 0.15f; // easy to find over your shoulder without looking
            PlaceOnBack(anchor);
            grab.LastHand?.Buzz(0.35f, 0.05f);
            return true;
        }

        bool SlotFree(int slot)
        {
            foreach (var it in items.Values) if (it != this && it.IsStashed && it.stashSlot == slot) return false;
            return true;
        }

        /// Where the item sits on a back anchor: grip just below the middle of the back, handle up over the shoulder.
        void StashPose(Transform anchor, int slot, out Vector3 pos, out Quaternion rot)
        {
            float size = PlayerSize.Current;
            Transform g = grab.grip ? grab.grip : transform;
            Quaternion gripRel = Quaternion.Inverse(transform.rotation) * g.rotation;
            Vector3 gripOffset = Vector3.Scale(transform.InverseTransformPoint(g.position), transform.lossyScale);
            Quaternion gripRot = anchor.rotation * Quaternion.Euler(0f, 0f, slot == 0 ? stashTilt : -stashTilt);
            Vector3 gripPos = anchor.position - gripRot * Vector3.up * (stashGripDrop * size) - anchor.forward * (0.03f * size);
            rot = gripRot * Quaternion.Inverse(gripRel);
            pos = gripPos - rot * gripOffset;
        }

        void PlaceOnBack(Transform anchor)
        {
            StashPose(anchor, stashSlot, out var p, out var r);
            transform.SetPositionAndRotation(p, r);
        }

        // ------------------------------------------------------------------ every frame
        void LateUpdate()
        {
            if (mine)
            {
                if (mode == Mode.Back)
                {
                    var anchor = NetItemHub.LocalBackAnchor();
                    if (anchor) PlaceOnBack(anchor);
                    else DropFromBack(); // no snowman any more (scene change): let it fall
                }
                var net = SnowmanNetwork.Instance;
                if (net && net.Status == NetStatus.InRoom && Time.unscaledTime >= nextSend)
                {
                    bool moving = mode != Mode.Free || (rb && !rb.isKinematic && !rb.IsSleeping());
                    nextSend = Time.unscaledTime + (moving ? 1f / 15f : 1f);
                    SendState(net, 0, false);
                }
                return;
            }

            // someone else runs it: show it where they have it
            Transform frame = RemoteFrame();
            if (frame && hasRel)
                transform.SetPositionAndRotation(frame.position + frame.rotation * relPos, frame.rotation * relRot);
            else if (hasNet)
            {
                float k = 1f - Mathf.Exp(-15f * Time.deltaTime);
                transform.SetPositionAndRotation(Vector3.Lerp(transform.position, netPos, k), Quaternion.Slerp(transform.rotation, netRot, k));
            }
        }

        void DropFromBack()
        {
            stashSlot = -1; mode = Mode.Free;
            grab.grabRadiusBonus = 0f;
            foreach (var c in cols) if (c) c.isTrigger = false;
            if (rb) { rb.isKinematic = false; rb.interpolation = interp; }
            SendStateNow(true);
        }

        Transform RemoteFrame()
        {
            var net = SnowmanNetwork.Instance;
            if (!net || !net.Peers.TryGetValue(owner, out var p) || !p.Avatar) return null;
            return mode switch
            {
                Mode.HeldLeft => p.Avatar.leftHand,
                Mode.HeldRight => p.Avatar.rightHand,
                Mode.Back => p.Avatar.avatar ? p.Avatar.avatar.BackAnchor : null,
                _ => null,
            };
        }

        /// What this headset may do with it, from who runs it and where it is.
        void ApplyAuthority()
        {
            if (mine) { grab.Locked = false; return; }
            bool carried = mode != Mode.Free;
            losing = true;
            grab.Locked = carried; // someone's hand or back: hands off
            losing = false;
            grab.grabRadiusBonus = 0f;
            if (rb) { rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None; }
            foreach (var c in cols) if (c) c.isTrigger = carried; // a tool in someone's hand doesn't shove you
        }

        // ------------------------------------------------------------------ sending
        const byte OpSpawn = 0, OpState = 1, OpDespawn = 2;

        void SendStateNow(bool reliable)
        {
            var net = SnowmanNetwork.Instance;
            nextSend = Time.unscaledTime + 1f / 15f;
            if (net && net.Status == NetStatus.InRoom) SendState(net, 0, reliable);
        }

        void SendSpawn(SnowmanNetwork net, uint to)
        {
            var w = net.Begin(NetMsg.Item);
            w.U8(OpSpawn); w.U32(Id); w.Str(kind);
            WriteBody(w);
            if (to == 0) net.SendToAll(w, true); else net.SendTo(to, w, true);
        }

        void SendState(SnowmanNetwork net, uint to, bool reliable)
        {
            var w = net.Begin(NetMsg.Item);
            w.U8(OpState); w.U32(Id);
            WriteBody(w);
            if (to == 0) net.SendToAll(w, reliable); else net.SendTo(to, w, reliable);
        }

        void WriteBody(NetWriter w)
        {
            Transform frame = LocalFrame();
            w.U16(version); w.U8((byte)mode); w.U8((byte)(frame ? 1 : 0));
            w.Vec3(transform.position); w.Quat(transform.rotation);
            if (frame)
            {
                Quaternion inv = Quaternion.Inverse(frame.rotation);
                w.Vec3(inv * (transform.position - frame.position));
                w.Quat(inv * transform.rotation);
            }
        }

        /// The transform the item is carried relative to on this headset (the same one remote headsets have).
        Transform LocalFrame()
        {
            switch (mode)
            {
                case Mode.HeldLeft: case Mode.HeldRight:
                    var np = NetItemHub.LocalNetPlayer();
                    return np ? (mode == Mode.HeldLeft ? np.leftHand : np.rightHand) : null;
                case Mode.Back: return NetItemHub.LocalBackAnchor();
                default: return null;
            }
        }

        // ------------------------------------------------------------------ receiving (called by NetItemHub)
        struct Body { public ushort version; public Mode mode; public bool hasRel; public Vector3 pos, relPos; public Quaternion rot, relRot; }

        static Body ReadBody(NetReader r)
        {
            var b = new Body { version = r.U16(), mode = (Mode)r.U8() };
            b.hasRel = (r.U8() & 1) != 0;
            b.pos = r.Vec3(); b.rot = r.Quat();
            if (b.hasRel) { b.relPos = r.Vec3(); b.relRot = r.Quat(); }
            return b;
        }

        internal static void Receive(uint from, NetReader r)
        {
            byte op = r.U8(); uint id = r.U32();
            items.TryGetValue(id, out var it);
            switch (op)
            {
                case OpSpawn:
                {
                    string k = r.Str();
                    var b = ReadBody(r);
                    if (!it)
                    {
                        var prefab = FindPrefab(k);
                        if (!prefab) { Debug.LogWarning($"[NetItem] another player has a '{k}' but this headset has no prefab for it"); return; }
                        spawningRemote = true; spawningId = id;
                        GameObject go;
                        try { go = Instantiate(prefab, b.pos, b.rot); }
                        finally { spawningRemote = false; }
                        go.name = k;
                        it = go.GetComponent<NetItem>();
                        if (!it) { Destroy(go); return; }
                        it.kind = k; it.owner = from; it.version = b.version;
                        it.Accept(from, b, true);
                        return;
                    }
                    it.ReceiveState(from, b);
                    break;
                }
                case OpState:
                    if (it) it.ReceiveState(from, ReadBody(r));
                    break;
                case OpDespawn:
                    if (it) Destroy(it.gameObject);
                    break;
            }
        }

        void ReceiveState(uint from, Body b)
        {
            var net = SnowmanNetwork.Instance;
            uint me = net ? net.LocalId : 0;
            int diff = (short)(b.version - version);
            bool accept;
            if (diff > 0) accept = true;
            else if (diff < 0) accept = false;
            else if (mine) accept = from < me;            // grabbed at the same moment: lower player id wins
            else accept = owner == from || from < owner;
            if (!accept) return;
            Accept(from, b, !hasNet);
        }

        void Accept(uint from, Body b, bool snap)
        {
            if (mine)
            {   // someone else got it: let go of it here
                losing = true;
                if (grab.IsHeld) grab.Release();
                losing = false;
                mine = false; stashSlot = -1;
            }
            owner = from; version = b.version; mode = b.mode;
            netPos = b.pos; netRot = b.rot; hasNet = true;
            hasRel = b.hasRel; relPos = b.relPos; relRot = b.relRot;
            ApplyAuthority();
            if (snap) transform.SetPositionAndRotation(netPos, netRot);
        }

        static GameObject FindPrefab(string k)
        {
            foreach (var p in extraPrefabs) if (Matches(p, k)) return p;
            var box = ShopBox.Instance ? ShopBox.Instance : FindObjectOfType<ShopBox>();
            if (box && box.items != null)
                foreach (var item in box.items) if (item != null && Matches(item.prefab, k)) return item.prefab;
            return null;
        }

        static bool Matches(GameObject p, string k)
        {
            if (!p) return false;
            var ni = p.GetComponent<NetItem>();
            if (!ni) return false;
            return (string.IsNullOrEmpty(ni.kind) ? p.name : ni.kind) == k;
        }

        // ------------------------------------------------------------------ room events (from NetItemHub)
        internal static void PeerLinked(SnowmanNetwork net, uint peer)
        {
            foreach (var it in items.Values) if (it && it.mine) it.SendSpawn(net, peer);
        }

        internal static void PeerLeft(SnowmanNetwork net, uint peer)
        {
            // the lowest id still here takes over what they had; every headset works out the same one
            uint next = net.LocalId;
            foreach (var id in net.Peers.Keys) if (id < next) next = id;
            foreach (var it in new List<NetItem>(items.Values))
            {
                if (!it || it.mine || it.owner != peer) continue;
                it.version++;
                it.mode = Mode.Free; it.hasRel = false;
                it.netPos = it.transform.position; it.netRot = it.transform.rotation;
                if (next == net.LocalId)
                {
                    it.mine = true; it.owner = next;
                    foreach (var c in it.cols) if (c) c.isTrigger = false;
                    it.grab.Locked = false;
                    if (it.rb) { it.rb.isKinematic = false; it.rb.interpolation = it.interp; } // drops where they had it
                    it.SendStateNow(true);
                }
                else { it.owner = next; it.ApplyAuthority(); }
            }
        }

        internal static void LeftRoom()
        {
            // every tool belongs to the room it was made in: leaving or switching room (or game mode) removes
            // them all, yours too (held and stashed ones included), so they don't follow you into the next room
            foreach (var it in new List<NetItem>(items.Values))
                if (it) { if (it.grab && it.grab.IsHeld) it.grab.Release(); Destroy(it.gameObject); }
        }
    }
}
