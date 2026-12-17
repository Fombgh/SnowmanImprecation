// Snowman Imprection - multiplayer
// Put on any shared thing that needs one headset to "run" it: monsters, doors, lifts, traps.
// The headset picked by AuthorityBalancer runs the AI and sends state; everyone else just
// shows it. When players join/leave or internet speeds change, ownership moves automatically
// and the new owner carries on from the last known state.
//
// Monster AI scripts: add them to "Owner Only Behaviours" so they only run on the owner.
// Extra state (health, anger, animation): implement INetEntityState on a script on the same object.
// Hits from players: call SendEventToOwner and handle it in INetEntityEvents.OnNetEvent.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace SnowmanImprection.Net
{
    public interface INetEntityState
    {
        void WriteState(NetWriter w);
        void ReadState(NetReader r);
    }

    public interface INetEntityEvents
    {
        void OnNetEvent(uint fromPeer, byte eventId, NetReader r);
    }

    public class NetEntity : MonoBehaviour
    {
        [Tooltip("Must be the same on every headset and unique. 0 = derive from the object's scene path.")]
        [SerializeField] uint entityId;
        [Tooltip("Scripts that only run on the owner (monster AI, NavMeshAgent, attack logic).")]
        [SerializeField] Behaviour[] ownerOnlyBehaviours;
        [Tooltip("Rigidbody made kinematic on non-owners.")]
        [SerializeField] Rigidbody body;
        [SerializeField] float interpolationDelay = 0.15f;

        public uint Id => entityId;
        public bool IsOwner { get; private set; } = true;
        public uint Owner => SnowmanNetwork.Instance ? SnowmanNetwork.Instance.OwnerOf(entityId) : 0;
        public event Action<bool> OnOwnershipChanged;

        static readonly Dictionary<uint, NetEntity> all = new();
        static bool handlersRegistered;

        INetEntityState[] stateHandlers;
        INetEntityEvents[] eventHandlers;
        float nextSend, lastRecvTime;
        Vector3 fromPos, toPos; Quaternion fromRot, toRot; float lerpStart, lerpLen = 0.1f;
        bool hasRemote;

        void Awake()
        {
            if (entityId == 0) entityId = StableHash(gameObject.scene.name + "/" + PathOf(transform));
            // Several scripts can share one entity (AI + health): each writes/reads its own part of the
            // state in component order, which is the same on every headset.
            stateHandlers = GetComponents<INetEntityState>();
            eventHandlers = GetComponents<INetEntityEvents>();
            if (all.TryGetValue(entityId, out var other) && other != this)
                Debug.LogError($"[NetEntity] duplicate id {entityId} on {name} and {other.name}", this);
            all[entityId] = this;
        }

        void OnEnable()
        {
            var net = SnowmanNetwork.Instance;
            if (net == null) return;
            if (!handlersRegistered) RegisterHandlers(net);
            net.Balancer.OnRebalance += RefreshOwnership;
            net.OnLeftRoom += RefreshOwnership;
            RefreshOwnership();
        }

        void OnDisable()
        {
            var net = SnowmanNetwork.Instance;
            if (net == null) return;
            net.Balancer.OnRebalance -= RefreshOwnership;
            net.OnLeftRoom -= RefreshOwnership;
        }

        void OnDestroy() { if (all.TryGetValue(entityId, out var e) && e == this) all.Remove(entityId); }

        static void RegisterHandlers(SnowmanNetwork net)
        {
            handlersRegistered = true;
            net.RegisterHandler(NetMsg.EntityState, (from, r) =>
            {
                uint id = r.U32();
                if (all.TryGetValue(id, out var e)) e.ReceiveState(from, r);
            });
            net.RegisterHandler(NetMsg.EntityEvent, (from, r) =>
            {
                uint id = r.U32(); byte ev = r.U8();
                if (all.TryGetValue(id, out var e)) e.Dispatch(from, ev, r);
            });
        }

        void RefreshOwnership()
        {
            var net = SnowmanNetwork.Instance;
            bool mine = net == null || net.IsMine(entityId);
            if (mine == IsOwner) { ApplyOwnerBehaviours(); return; }
            IsOwner = mine;
            if (mine && hasRemote) transform.SetPositionAndRotation(toPos, toRot); // take over from last known state
            ApplyOwnerBehaviours();
            OnOwnershipChanged?.Invoke(mine);
        }

        void ApplyOwnerBehaviours()
        {
            if (ownerOnlyBehaviours != null) foreach (var b in ownerOnlyBehaviours) if (b) b.enabled = IsOwner;
            if (body) body.isKinematic = !IsOwner;
        }

        void Update()
        {
            var net = SnowmanNetwork.Instance;
            if (net == null || net.Status != NetStatus.InRoom) return;

            if (IsOwner)
            {
                if (Time.unscaledTime < nextSend) return;
                nextSend = Time.unscaledTime + 1f / Mathf.Max(1f, net.Settings.monsterSendRate);
                var w = net.Begin(NetMsg.EntityState);
                w.U32(entityId);
                w.Vec3(transform.position); w.Quat(transform.rotation);
                foreach (var h in stateHandlers) h.WriteState(w);
                net.SendToAll(w, false);
            }
            else if (hasRemote)
            {
                float k = Mathf.Clamp01((Time.unscaledTime - lerpStart) / lerpLen);
                transform.SetPositionAndRotation(Vector3.Lerp(fromPos, toPos, k), Quaternion.Slerp(fromRot, toRot, k));
            }
        }

        void ReceiveState(uint from, NetReader r)
        {
            var net = SnowmanNetwork.Instance;
            // Ignore stale senders during a handoff; only the current owner is listened to.
            if (IsOwner || net.OwnerOf(entityId) != from) return;
            var pos = r.Vec3(); var rot = r.Quat();
            fromPos = hasRemote ? transform.position : pos;
            fromRot = hasRemote ? transform.rotation : rot;
            toPos = pos; toRot = rot; hasRemote = true;
            float now = Time.unscaledTime;
            lerpLen = Mathf.Clamp(now - lastRecvTime, 0.02f, interpolationDelay * 2f);
            lerpStart = now; lastRecvTime = now;
            foreach (var h in stateHandlers) h.ReadState(r);
        }

        // ---------- events ----------
        /// Send an event to whoever runs this object (e.g. "I hit you for 10 damage").
        /// If we are the owner it runs locally straight away.
        public void SendEventToOwner(byte eventId, Action<NetWriter> write = null)
        {
            var net = SnowmanNetwork.Instance;
            if (net == null || IsOwner) { RunLocal(eventId, write); return; }
            var w = net.Begin(NetMsg.EntityEvent); w.U32(entityId); w.U8(eventId); write?.Invoke(w);
            net.SendTo(net.OwnerOf(entityId), w, true);
        }

        /// Send an event to every headset including this one (e.g. "monster roared").
        public void SendEventToAll(byte eventId, Action<NetWriter> write = null)
        {
            var net = SnowmanNetwork.Instance;
            if (net != null && net.Status == NetStatus.InRoom)
            {
                var w = net.Begin(NetMsg.EntityEvent); w.U32(entityId); w.U8(eventId); write?.Invoke(w);
                net.SendToAll(w, true);
            }
            RunLocal(eventId, write);
        }

        void RunLocal(byte eventId, Action<NetWriter> write)
        {
            if (eventHandlers == null || eventHandlers.Length == 0) return;
            var w = new NetWriter(); write?.Invoke(w);
            Dispatch(SnowmanNetwork.Instance ? SnowmanNetwork.Instance.LocalId : 0, eventId, new NetReader().Set(w.Buffer, 0, w.Length));
        }

        /// Every event handler on the object gets the event (each with its own reader); they pick
        /// the event ids they own, so keep ids unique per object.
        void Dispatch(uint from, byte eventId, NetReader r)
        {
            if (eventHandlers == null) return;
            if (eventHandlers.Length == 1) { eventHandlers[0].OnNetEvent(from, eventId, r); return; }
            int start = r.Position, count = r.Remaining;
            foreach (var h in eventHandlers) h.OnNetEvent(from, eventId, new NetReader().Set(r.Buffer, start, count));
        }

        /// For objects spawned while playing (a new zombie): every headset spawns its own copy, so give
        /// them all the same id. Call on an INACTIVE instance before activating it.
        public void PresetId(uint id) { entityId = id; }

        // ---------- helpers ----------
        static string PathOf(Transform t) => t.parent == null ? t.name + "#" + t.GetSiblingIndex() : PathOf(t.parent) + "/" + t.name + "#" + t.GetSiblingIndex();

        static uint StableHash(string s)
        {
            uint h = 2166136261; // FNV-1a, same on every platform
            foreach (char c in s) { h ^= c; h *= 16777619; }
            return h == 0 ? 1 : h;
        }
    }
}
