// Snowman Imprection - multiplayer
// The one object that runs multiplayer. Put it in your first scene (it survives scene loads).
// It connects to the lobby, joins rooms by code, links to every headset in the room,
// splits the shared world between headsets by device + internet speed, and spawns
// remote player avatars.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace SnowmanImprection.Net
{
    public enum NetMsg : byte
    {
        PlayerPose = 1,
        Voice = 2,
        EntityState = 3,
        EntityEvent = 4,
        MicState = 5,
    }

    public enum NetStatus { Offline, Connecting, Online, JoiningRoom, InRoom }

    public class RoomPeer
    {
        public uint Id; public string Name; public HeadsetType Headset; public ushort Weight;
        public bool MicOn = true;
        public NetPlayer Avatar;
    }

    [DefaultExecutionOrder(-100)]
    public class SnowmanNetwork : MonoBehaviour
    {
        public static SnowmanNetwork Instance { get; private set; }

        [SerializeField] NetSettings settings;
        [Tooltip("Prefab with a NetPlayer (Remote) component: head, hands and body visuals.")]
        [SerializeField] NetPlayer remotePlayerPrefab;
        [SerializeField] string playerName = "Snowman";
        [SerializeField] bool connectOnStart = true;

        public NetSettings Settings => settings;
        public NetStatus Status { get; private set; } = NetStatus.Offline;
        public string RoomCode { get; private set; } = "";
        public bool RoomIsPrivate { get; private set; }
        public uint LocalId { get; private set; }
        public HeadsetType LocalHeadset { get; private set; }
        public ushort LocalWeight { get; private set; } = 100;
        public float UploadKbps { get; private set; } = 4000f;
        public string PlayerName => playerName;
        public int PlayerCount => Status == NetStatus.InRoom ? peers.Count + 1 : 0;
        public int MaxPlayers => settings != null ? settings.maxPlayers : 20;
        public IReadOnlyDictionary<uint, RoomPeer> Peers => peers;
        public AuthorityBalancer Balancer { get; } = new();
        public PeerMesh Mesh { get; } = new();
        /// Share of the shared world this headset is running right now (0..1).
        public float LocalShare => Balancer.ShareOf(LocalId);

        public event Action<NetStatus> OnStatusChanged;
        public event Action<string> OnJoinedRoom;
        public event Action OnLeftRoom;
        public event Action<RoomPeer> OnPeerJoined;
        public event Action<RoomPeer> OnPeerLeft;
        public event Action<string, string> OnError; // (code, message)
        public event Action<LobbyRoom[]> OnRoomList;

        readonly LobbyClient lobby = new();
        readonly Dictionary<uint, RoomPeer> peers = new();
        readonly Dictionary<byte, Action<uint, NetReader>> handlers = new();
        readonly NetWriter writer = new();
        (string code, bool priv, bool quick)? pendingJoin;
        float lastWeightCheck, reconnectAt = -1f;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            if (settings == null) settings = ScriptableObject.CreateInstance<NetSettings>();
            LocalHeadset = settings.overrideHeadset ? settings.headsetOverride : PeerCapability.Detect();
            LocalWeight = PeerCapability.Quantise(PeerCapability.BaseWeight(LocalHeadset));
            playerName = PlayerPrefs.GetString("snow.name", playerName);

            lobby.OnMessage += OnLobbyMessage;
            lobby.OnDisconnected += why => { Debug.LogWarning("[Net] " + why); GoOffline(); OnError?.Invoke("disconnected", why); reconnectAt = Time.unscaledTime + 5f; };
            Mesh.OnData += OnMeshData;
            Mesh.OnPeerTimedOut += id => RemovePeer(id);
            Mesh.OnPeerLinked += id => { if (peers.TryGetValue(id, out var p)) SendMicStateTo(id); };
            RegisterHandler(NetMsg.PlayerPose, (from, r) => { if (peers.TryGetValue(from, out var p) && p.Avatar) p.Avatar.ReceivePose(r); });
            Mesh.DirectTimeout = settings.directLinkTimeout;
            Mesh.PeerTimeout = settings.peerTimeout;
        }

        void Start() { if (connectOnStart) Connect(); }

        void OnDestroy() { if (Instance == this) { lobby.Close(); Mesh.Close(); } }
        void OnApplicationQuit() { lobby.Close(); Mesh.Close(); }

        // ================= public API (used by the in-game computer) =================

        public void Connect()
        {
            if (Status != NetStatus.Offline) return;
            SetStatus(NetStatus.Connecting);
            Mesh.Open();
            lobby.Connect(settings.serverHost, settings.serverTcpPort);
            lobby.Hello(playerName, LocalHeadset, LocalWeight, PeerMesh.GetLocalIPv4(), Mesh.LocalPort); // queued until connected
        }

        /// Join a room by code. If nobody is in it yet, it is created.
        public void JoinRoom(string code, bool isPrivate = true)
        {
            code = RoomCodes.Clean(code);
            if (!RoomCodes.IsValid(code)) { OnError?.Invoke("bad_code", "Codes are 3-10 letters or numbers"); return; }
            if (Status == NetStatus.InRoom && code == RoomCode) return;
            if (Status == NetStatus.Offline || Status == NetStatus.Connecting) { pendingJoin = (code, isPrivate, false); Connect(); return; }
            LeaveRoomLocal();
            SetStatus(NetStatus.JoiningRoom);
            lobby.Join(code, isPrivate, true);
        }

        /// Join any public room with space, or start a new one.
        public void QuickJoin()
        {
            if (Status == NetStatus.Offline || Status == NetStatus.Connecting) { pendingJoin = ("", false, true); Connect(); return; }
            LeaveRoomLocal();
            SetStatus(NetStatus.JoiningRoom);
            lobby.QuickJoin();
        }

        public void LeaveRoom()
        {
            if (Status != NetStatus.InRoom && Status != NetStatus.JoiningRoom) return;
            lobby.Leave();
            LeaveRoomLocal();
            SetStatus(NetStatus.Online);
        }

        public void RequestRoomList() => lobby.ListRooms();

        public void SetPlayerName(string n)
        {
            playerName = string.IsNullOrWhiteSpace(n) ? "Snowman" : n.Trim();
            if (playerName.Length > 24) playerName = playerName.Substring(0, 24);
            PlayerPrefs.SetString("snow.name", playerName);
            lobby.Name(playerName);
        }

        public string NameOf(uint id) => id == LocalId ? playerName : peers.TryGetValue(id, out var p) ? p.Name : "?";

        // ================= messaging =================

        public void RegisterHandler(NetMsg type, Action<uint, NetReader> handler) => handlers[(byte)type] = handler;
        public void UnregisterHandler(NetMsg type) => handlers.Remove((byte)type);

        /// Start a message: returns a writer with the type byte already written.
        public NetWriter Begin(NetMsg type) { writer.Reset(); writer.U8((byte)type); return writer; }

        public void SendToAll(NetWriter w, bool reliable)
        {
            if (Status != NetStatus.InRoom) return;
            foreach (var id in peers.Keys)
                if (reliable) Mesh.SendReliable(id, w.Buffer, w.Length); else Mesh.SendUnreliable(id, w.Buffer, w.Length);
        }

        public void SendTo(uint peer, NetWriter w, bool reliable)
        {
            if (reliable) Mesh.SendReliable(peer, w.Buffer, w.Length); else Mesh.SendUnreliable(peer, w.Buffer, w.Length);
        }

        /// True if this headset should simulate the given shared object right now.
        public bool IsMine(uint entityId) => Status != NetStatus.InRoom || Balancer.OwnerOf(entityId) == LocalId;
        public uint OwnerOf(uint entityId) => Status != NetStatus.InRoom ? LocalId : (uint)Balancer.OwnerOf(entityId);

        // ================= internals =================

        void Update()
        {
            lobby.Poll();
            Mesh.Poll();
            if (Status == NetStatus.Offline && reconnectAt > 0 && Time.unscaledTime > reconnectAt) { reconnectAt = -1f; Connect(); }

            if (Status >= NetStatus.Online && Time.unscaledTime - lastWeightCheck > 5f)
            {
                lastWeightCheck = Time.unscaledTime;
                var w = PeerCapability.Quantise(PeerCapability.Weight(LocalHeadset, UploadKbps, Mesh.AveragePingMs()));
                if (Mathf.Abs(w - LocalWeight) > LocalWeight * 0.1f)
                {
                    LocalWeight = w;
                    lobby.Weight(w);
                    RebuildBalancer();
                }
            }
        }

        void OnLobbyMessage(LobbyMsg m)
        {
            switch (m.t)
            {
                case "welcome":
                    LocalId = (uint)m.id;
                    Mesh.SetServer(settings.serverHost, m.udpPort, m.token, LocalId);
                    SetStatus(NetStatus.Online);
                    lobby.UploadTest();
                    if (pendingJoin is { } pj)
                    {
                        pendingJoin = null;
                        if (pj.quick) QuickJoin(); else JoinRoom(pj.code, pj.priv);
                    }
                    break;
                case "joined":
                    RoomCode = m.code; RoomIsPrivate = m.isPrivate;
                    if (m.peers != null) foreach (var p in m.peers) AddPeer(p);
                    RebuildBalancer();
                    SetStatus(NetStatus.InRoom);
                    OnJoinedRoom?.Invoke(RoomCode);
                    break;
                case "peer_join": if (m.peer != null) { AddPeer(m.peer); RebuildBalancer(); } break;
                case "peer_leave": RemovePeer((uint)m.id); break;
                case "endpoint":
                    if (m.peer != null && peers.ContainsKey((uint)m.peer.id))
                        Mesh.AddOrUpdatePeer((uint)m.peer.id, m.peer.ip, m.peer.port, m.peer.lip, m.peer.lport);
                    break;
                case "weight":
                    if (peers.TryGetValue((uint)m.id, out var wp)) { wp.Weight = (ushort)m.w; RebuildBalancer(); }
                    break;
                case "name":
                    if (peers.TryGetValue((uint)m.id, out var np)) { np.Name = m.name; if (np.Avatar) np.Avatar.SetDisplayName(m.name); }
                    break;
                case "uptest_result":
                    if (m.kbps > 0) { UploadKbps = m.kbps; lastWeightCheck = -99f; }
                    break;
                case "rooms": OnRoomList?.Invoke(m.rooms ?? Array.Empty<LobbyRoom>()); break;
                case "error":
                    Debug.LogWarning($"[Net] {m.err}: {m.msg}");
                    if (Status == NetStatus.JoiningRoom) SetStatus(NetStatus.Online);
                    OnError?.Invoke(m.err, m.msg);
                    break;
            }
        }

        void AddPeer(LobbyPeer p)
        {
            uint id = (uint)p.id;
            if (id == LocalId || peers.ContainsKey(id)) return;
            var rp = new RoomPeer { Id = id, Name = p.name, Headset = (HeadsetType)p.headset, Weight = (ushort)Mathf.Max(1, p.weight) };
            peers[id] = rp;
            Mesh.AddOrUpdatePeer(id, p.ip, p.port, p.lip, p.lport);
            if (remotePlayerPrefab != null)
            {
                rp.Avatar = Instantiate(remotePlayerPrefab);
                rp.Avatar.InitRemote(id, rp.Name);
                DontDestroyOnLoad(rp.Avatar.gameObject);
            }
            OnPeerJoined?.Invoke(rp);
        }

        void RemovePeer(uint id)
        {
            if (!peers.TryGetValue(id, out var rp)) return;
            peers.Remove(id);
            Mesh.RemovePeer(id);
            if (rp.Avatar) Destroy(rp.Avatar.gameObject);
            RebuildBalancer();
            OnPeerLeft?.Invoke(rp);
        }

        void RebuildBalancer()
        {
            var list = new List<PeerInfo> { new PeerInfo { PeerId = LocalId, Headset = LocalHeadset, Weight = LocalWeight } };
            foreach (var p in peers.Values) list.Add(new PeerInfo { PeerId = p.Id, Headset = p.Headset, Weight = p.Weight });
            Balancer.SetPeers(list);
        }

        void LeaveRoomLocal()
        {
            foreach (var id in new List<uint>(peers.Keys)) RemovePeer(id);
            bool was = Status == NetStatus.InRoom;
            RoomCode = "";
            RebuildBalancer();
            if (was) OnLeftRoom?.Invoke();
        }

        void GoOffline()
        {
            LeaveRoomLocal();
            Mesh.Close();
            SetStatus(NetStatus.Offline);
        }

        void SetStatus(NetStatus s) { if (Status == s) return; Status = s; OnStatusChanged?.Invoke(s); }

        void OnMeshData(uint from, NetReader r)
        {
            if (!peers.ContainsKey(from) || r.Remaining < 1) return;
            byte type = r.U8();
            if (type == (byte)NetMsg.MicState)
            {
                peers[from].MicOn = r.Bool();
                return;
            }
            if (handlers.TryGetValue(type, out var h))
            {
                try { h(from, r); } catch (Exception e) { Debug.LogWarning($"[Net] bad message {type} from {from}: {e.Message}"); }
            }
        }

        internal void SendMicStateTo(uint id)
        {
            var w = Begin(NetMsg.MicState); w.Bool(VoiceChat.Instance == null || VoiceChat.Instance.MicOn);
            SendTo(id, w, true);
        }

        internal void BroadcastMicState()
        {
            var w = Begin(NetMsg.MicState); w.Bool(VoiceChat.Instance == null || VoiceChat.Instance.MicOn);
            SendToAll(w, true);
        }
    }
}
