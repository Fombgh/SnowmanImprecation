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
        PlayerLook = 6, // snowman colour (r, g, b bytes)
        PlayerStats = 7,  // a player's own health / dead / deaths (Combat/PlayerStats)
        PlayerDamage = 8, // "you got hit": sent to the victim's headset, which owns their health
        BeTheMonster = 9, // Be the Monster round: state from the round's host, claims to it, effects (BeTheMonster/BtmRound)
        Item = 10,        // shared tools (pickaxe, torch): spawn / where it is / who has it / remove (NetItem)
    }

    public enum NetStatus { Offline, Connecting, Online, JoiningRoom, InRoom }

    /// Game modes. Every mode has its own scene and its own rooms: the same room code in another
    /// mode is another room, so you only meet players who are playing the same mode as you.
    public enum GameMode : byte
    {
        Survival = 0,     // the main game: snowmen exploring, fighting and running from the monsters
        BeTheMonster = 1, // the "Be the Monster" scene (pedestal in the lobby)
    }

    public class RoomPeer
    {
        public uint Id; public string Name; public HeadsetType Headset; public ushort Weight;
        public bool MicOn = true;
        public Color32 Color = SnowmanNetwork.DefaultColor;
        public NetPlayer Avatar;
        /// Public player id from the server: the same for this player every session (blocks and reports use it).
        public string Pid = "";
        /// You blocked this player: you don't see or hear them (monsters they run still work).
        public bool Blocked;
    }

    [DefaultExecutionOrder(-100)]
    public class SnowmanNetwork : MonoBehaviour
    {
        public static SnowmanNetwork Instance { get; private set; }

        [SerializeField] NetSettings settings;
        [Tooltip("Prefab with a NetPlayer (Remote) component: head, hands and body visuals.")]
        [SerializeField] NetPlayer remotePlayerPrefab;
        [SerializeField] string playerName = "Snowman";
        Color32 playerColor = DefaultColor;
        [SerializeField] bool connectOnStart = true;

        public NetSettings Settings => settings;
        public NetStatus Status { get; private set; } = NetStatus.Offline;
        public string RoomCode { get; private set; } = "";
        /// The game mode you're playing. Rooms are per mode (see GameMode). Set by the scene's GameModeScene.
        public GameMode Mode { get; private set; } = GameMode.Survival;
        /// The mode of the room you're in (Mode once joined).
        public GameMode RoomMode { get; private set; } = GameMode.Survival;
        public bool RoomIsPrivate { get; private set; }
        public uint LocalId { get; private set; }
        public HeadsetType LocalHeadset { get; private set; }
        public ushort LocalWeight { get; private set; } = 100;
        public float UploadKbps { get; private set; } = 4000f;
        public string PlayerName => playerName;
        /// Your snowman colour (snow, darker mittens, opposite-colour hat). Saved between sessions and sent to everyone in the room.
        public Color32 PlayerColor => playerColor;
        public static readonly Color32 DefaultColor = new Color32(255, 255, 255, 255); // white = the classic snowman
        /// People connected to the lobby server right now (0 = unknown, the server sends it with the room list).
        public int OnlineCount { get; private set; }
        /// Your public player id (from the server). Empty until connected.
        public string LocalPid { get; private set; } = "";
        /// Why we can't play online, for the computer screen. Empty when everything is fine.
        /// "UPDATE THE GAME", "BANNED", "CAN'T REACH THE SERVER", "RECONNECTING..."
        public string ConnectionProblem { get; private set; } = "";
        /// True after the server said this build is too old or this player is banned: no more reconnecting.
        public bool CannotConnect { get; private set; }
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
        /// A player's colour changed (your own id is LocalId).
        public event Action<uint, Color32> OnPlayerColor;
        /// You switched game mode (you're moved to the same code's room in that mode).
        public event Action<GameMode> OnModeChanged;

        readonly LobbyClient lobby = new();
        readonly Dictionary<uint, RoomPeer> peers = new();
        readonly Dictionary<byte, Action<uint, NetReader>> handlers = new();
        readonly NetWriter writer = new();
        (string code, bool priv, bool quick)? pendingJoin;
        float lastWeightCheck, retryJoinAt = -1f, reconnectAt = -1f, reconnectDelay = 2f, pausedAt = -1f;
        bool warnedOffline, everConnected, warnedOldServer;
        (string code, bool priv)? wantRoom; // the room we're in (or joining), to get back into after a dropped connection
        string installId;
        readonly HashSet<string> blockedPids = new();

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            if (settings == null) settings = ScriptableObject.CreateInstance<NetSettings>();
            LocalHeadset = settings.overrideHeadset ? settings.headsetOverride : PeerCapability.Detect();
            LocalWeight = PeerCapability.Quantise(PeerCapability.BaseWeight(LocalHeadset));
            playerName = PlayerPrefs.GetString("snow.name", playerName);
            if (ColorUtility.TryParseHtmlString("#" + PlayerPrefs.GetString("snow.color", ""), out var saved)) playerColor = saved;
            installId = PlayerPrefs.GetString("snow.uid", "");
            if (installId.Length != 32) { installId = Guid.NewGuid().ToString("N"); PlayerPrefs.SetString("snow.uid", installId); }
            foreach (var b in PlayerPrefs.GetString("snow.blocked", "").Split(',')) if (b.Length > 0) blockedPids.Add(b);

            lobby.OnMessage += OnLobbyMessage;
            lobby.OnDisconnected += OnLobbyLost;
            Mesh.OnData += OnMeshData;
            // A silent link reconnects by itself; only the lobby server's peer_leave removes a player.
            Mesh.OnPeerTimedOut += id => Debug.LogWarning($"[Net] lost contact with player {id}, reconnecting");
            Mesh.OnPeerLinked += id => { if (peers.TryGetValue(id, out var p)) { SendMicStateTo(id); SendLookTo(id); } };
            RegisterHandler(NetMsg.PlayerPose, (from, r) => { if (peers.TryGetValue(from, out var p) && p.Avatar) p.Avatar.ReceivePose(r); });
            Mesh.DirectTimeout = settings.directLinkTimeout;
            Mesh.PeerTimeout = settings.peerTimeout;
        }

        void Start() { if (connectOnStart) Connect(); }

        void OnDestroy() { if (Instance == this) { lobby.Close(); Mesh.Close(); } }
        void OnApplicationQuit() { lobby.Close(); Mesh.Close(); }

        // Quest: taking the headset off pauses the app. After a long pause the connection is
        // usually dead without anyone noticing, so start fresh and get back into the same room.
        void OnApplicationPause(bool paused)
        {
            if (paused) { pausedAt = Time.realtimeSinceStartup; return; }
            if (pausedAt > 0 && Time.realtimeSinceStartup - pausedAt > 10f && Status != NetStatus.Offline)
            {
                lobby.Close();
                OnLobbyLost("Woke up from sleep");
                reconnectAt = Time.unscaledTime + 0.5f;
            }
            pausedAt = -1f;
        }

        void OnLobbyLost(string why)
        {
            bool wasOnline = Status >= NetStatus.Online;
            GoOffline();
            if (CannotConnect) return;
            // quiet when there is no server (e.g. pressing Play with no server running): one warning until it works again
            if (!warnedOffline) { Debug.LogWarning("[Net] " + why + ". Retrying in the background."); warnedOffline = true; }
            if (wasOnline) reconnectDelay = 2f;
            reconnectAt = Time.unscaledTime + reconnectDelay;
            reconnectDelay = Mathf.Min(reconnectDelay * 2f, 60f);
            ConnectionProblem = everConnected ? "RECONNECTING..." : "CAN'T REACH THE SERVER";
            if (wasOnline) OnError?.Invoke("disconnected", why);
        }

        // ================= public API (used by the in-game computer) =================

        public void Connect()
        {
            if (Status != NetStatus.Offline || CannotConnect) return;
            if (string.IsNullOrWhiteSpace(settings.ActiveHost)) { ConnectionProblem = "NO SERVER SET"; return; }
            SetStatus(NetStatus.Connecting);
            try { Mesh.Open(); }
            catch (Exception e) { OnLobbyLost("Network unavailable: " + e.Message); return; }
            lobby.Connect(settings.ActiveHost, settings.serverTcpPort);
            lobby.Hello(playerName, LocalHeadset, LocalWeight, PeerMesh.GetLocalIPv4(), Mesh.LocalPort, installId, settings.buildNumber); // queued until connected
        }

        /// Join a room by code. If nobody is in it yet, it is created.
        public void JoinRoom(string code, bool isPrivate = true)
        {
            code = RoomCodes.Clean(code);
            if (!RoomCodes.IsValid(code)) { OnError?.Invoke("bad_code", "Codes are 3-10 letters or numbers"); return; }
            if (Status == NetStatus.InRoom && code == RoomCode && RoomMode == Mode) return;
            if (Status == NetStatus.Offline || Status == NetStatus.Connecting) { pendingJoin = (code, isPrivate, false); Connect(); return; }
            LeaveRoomLocal();
            wantRoom = (code, isPrivate);
            SetStatus(NetStatus.JoiningRoom);
            lobby.Join(code, isPrivate, true, (int)Mode);
        }

        /// Switch game mode, keeping your room code: you leave your room and join the room with the
        /// same code (and the same public/private setting) in the new mode. Not in a room? Then the
        /// next join or quick join just uses the new mode.
        public void SetMode(GameMode mode)
        {
            if (Mode == mode) return;
            Mode = mode;
            Debug.Log("[Net] Game mode: " + mode);
            OnModeChanged?.Invoke(mode);
            if (wantRoom is { } wr && Status >= NetStatus.Online) JoinRoom(wr.code, wr.priv);
            // offline or reconnecting: the reconnect rejoins wantRoom, now in the new mode
        }

        /// Join any public room with space, or start a new one.
        public void QuickJoin()
        {
            if (Status == NetStatus.Offline || Status == NetStatus.Connecting) { pendingJoin = ("", false, true); Connect(); return; }
            LeaveRoomLocal();
            wantRoom = null;
            SetStatus(NetStatus.JoiningRoom);
            lobby.QuickJoin((int)Mode);
        }

        public void LeaveRoom()
        {
            wantRoom = null; pendingJoin = null;
            if (Status != NetStatus.InRoom && Status != NetStatus.JoiningRoom) return;
            lobby.Leave();
            LeaveRoomLocal();
            SetStatus(NetStatus.Online);
        }

        public void RequestRoomList() => lobby.ListRooms((int)Mode);

        public void SetPlayerName(string n)
        {
            playerName = string.IsNullOrWhiteSpace(n) ? "Snowman" : n.Trim();
            if (playerName.Length > 24) playerName = playerName.Substring(0, 24);
            PlayerPrefs.SetString("snow.name", playerName);
            lobby.Name(playerName);
        }

        public void SetPlayerColor(Color32 c)
        {
            c.a = 255;
            playerColor = c;
            PlayerPrefs.SetString("snow.color", ColorUtility.ToHtmlStringRGB(c));
            if (Status == NetStatus.InRoom) { var w = WriteLook(); SendToAll(w, true); }
            OnPlayerColor?.Invoke(LocalId, c);
        }

        public Color32 ColorOf(uint id) => id == LocalId ? playerColor : peers.TryGetValue(id, out var p) ? p.Color : DefaultColor;

        // ================= safety: block and report =================

        /// Block or unblock a player. Blocked players are hidden and silent for you, in every room and
        /// every session (saved). They still count for the shared world so monsters keep working.
        public void SetBlocked(uint id, bool blocked)
        {
            if (!peers.TryGetValue(id, out var p)) return;
            p.Blocked = blocked;
            if (!string.IsNullOrEmpty(p.Pid))
            {
                if (blocked) blockedPids.Add(p.Pid); else blockedPids.Remove(p.Pid);
                PlayerPrefs.SetString("snow.blocked", string.Join(",", blockedPids));
            }
            ApplyBlock(p);
        }

        public bool IsBlocked(uint id) => peers.TryGetValue(id, out var p) && p.Blocked;

        /// Unblock everyone (also players not in your room).
        public void ClearBlockList()
        {
            blockedPids.Clear(); PlayerPrefs.DeleteKey("snow.blocked");
            foreach (var p in peers.Values) { p.Blocked = false; ApplyBlock(p); }
        }

        public int BlockedCount => blockedPids.Count;

        /// Send a report about a player to the server's moderation log. reason: short text like "VOICE", "NAME", "CHEATING".
        public void ReportPlayer(uint id, string reason)
        {
            if (Status < NetStatus.Online || !peers.ContainsKey(id)) return;
            lobby.Report(id, reason);
        }

        void ApplyBlock(RoomPeer p)
        {
            if (p.Avatar) foreach (var r in p.Avatar.GetComponentsInChildren<Renderer>(true)) r.enabled = !p.Blocked;
            if (p.Avatar && p.Avatar.avatar) p.Avatar.avatar.SetBodyCollision(!p.Blocked);
            if (VoiceChat.Instance) VoiceChat.Instance.SetPlayerMuted(p.Id, p.Blocked);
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
            if (retryJoinAt > 0 && Time.unscaledTime > retryJoinAt)
            {   // the server said "slow down" (e.g. switching mode right after joining): try that join again
                retryJoinAt = -1f;
                if (Status == NetStatus.Online && wantRoom is { } wr) JoinRoom(wr.code, wr.priv);
            }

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
                    LocalPid = m.pid ?? "";
                    if (!string.IsNullOrEmpty(m.name)) playerName = m.name; // the server may swap a rude name
                    try { Mesh.SetServer(settings.ActiveHost, m.udpPort, m.token, LocalId); }
                    catch (Exception e) { Debug.LogWarning("[Net] UDP setup failed: " + e.Message); }
                    SetStatus(NetStatus.Online);
                    everConnected = true; warnedOffline = false; reconnectDelay = 2f; ConnectionProblem = "";
                    lobby.UploadTest();
                    if (pendingJoin is { } pj)
                    {
                        pendingJoin = null;
                        if (pj.quick) QuickJoin(); else JoinRoom(pj.code, pj.priv);
                    }
                    else if (wantRoom is { } wr)
                    {
                        Debug.Log("[Net] Reconnected, rejoining " + wr.code);
                        JoinRoom(wr.code, wr.priv);
                    }
                    break;
                case "joined":
                    RoomCode = m.code; RoomIsPrivate = m.isPrivate; wantRoom = (m.code, m.isPrivate);
                    RoomMode = m.mode < 0 ? GameMode.Survival : (GameMode)m.mode;
                    if (m.mode < 0)
                    {   // lobby server from before game modes: it ignores the mode, so every mode shares the room
                        RoomMode = Mode;
                        if (Mode != GameMode.Survival && !warnedOldServer)
                        {
                            warnedOldServer = true;
                            Debug.LogWarning("[Net] The lobby server is older than game modes, so Survival and Be the Monster players with the same code " +
                                             "end up in the same room. Update the server (Server/lobby-server.js, or reinstall snowman-lobby on the Pi).");
                        }
                    }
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
                    if ((uint)m.id == LocalId) { playerName = m.name; PlayerPrefs.SetString("snow.name", playerName); }
                    else if (peers.TryGetValue((uint)m.id, out var np)) { np.Name = m.name; if (np.Avatar) np.Avatar.SetDisplayName(m.name); }
                    break;
                case "uptest_result":
                    if (m.kbps > 0) { UploadKbps = m.kbps; lastWeightCheck = -99f; }
                    break;
                case "rooms":
                    if (m.online > 0) OnlineCount = m.online;
                    OnRoomList?.Invoke(m.rooms ?? Array.Empty<LobbyRoom>());
                    break;
                case "error":
                    Debug.LogWarning($"[Net] {m.err}: {m.msg}");
                    if (m.err == "old_version" || m.err == "banned")
                    {
                        CannotConnect = true; // stop retrying; the player needs to update (or is banned)
                        ConnectionProblem = m.err == "old_version" ? "UPDATE THE GAME" : "BANNED";
                    }
                    else if (m.err == "restart") reconnectDelay = 2f;
                    if (Status == NetStatus.JoiningRoom)
                    {
                        SetStatus(NetStatus.Online);
                        if (m.err != "rate") wantRoom = null; // e.g. our old room filled up while we were away
                        else if (wantRoom != null) retryJoinAt = Time.unscaledTime + 1.2f;
                    }
                    OnError?.Invoke(m.err, m.msg);
                    break;
            }
        }

        void AddPeer(LobbyPeer p)
        {
            uint id = (uint)p.id;
            if (id == LocalId || peers.ContainsKey(id)) return;
            var rp = new RoomPeer { Id = id, Name = p.name, Headset = (HeadsetType)p.headset, Weight = (ushort)Mathf.Max(1, p.weight), Pid = p.pid ?? "" };
            rp.Blocked = rp.Pid.Length > 0 && blockedPids.Contains(rp.Pid);
            peers[id] = rp;
            Mesh.AddOrUpdatePeer(id, p.ip, p.port, p.lip, p.lport);
            if (remotePlayerPrefab != null)
            {
                rp.Avatar = Instantiate(remotePlayerPrefab);
                rp.Avatar.InitRemote(id, rp.Name);
                DontDestroyOnLoad(rp.Avatar.gameObject);
            }
            if (rp.Blocked) ApplyBlock(rp);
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
            if (type == (byte)NetMsg.PlayerLook)
            {
                if (r.Remaining < 3) return;
                var p = peers[from];
                p.Color = new Color32(r.U8(), r.U8(), r.U8(), 255);
                if (p.Avatar) p.Avatar.SetColor(p.Color);
                OnPlayerColor?.Invoke(from, p.Color);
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

        NetWriter WriteLook()
        {
            var w = Begin(NetMsg.PlayerLook); w.U8(playerColor.r); w.U8(playerColor.g); w.U8(playerColor.b);
            return w;
        }

        internal void SendLookTo(uint id) => SendTo(id, WriteLook(), true);

        internal void BroadcastMicState()
        {
            var w = Begin(NetMsg.MicState); w.Bool(VoiceChat.Instance == null || VoiceChat.Instance.MicOn);
            SendToAll(w, true);
        }
    }
}
