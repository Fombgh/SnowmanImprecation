// Snowman Imprection - Be the Monster: the round (networking + authority)
// One per Be the Monster scene. One headset in the room is the round's HOST: it alone runs the rules
// (BtmRules): it starts rounds, picks the map and the monster (weighted, see MonsterLottery), and checks
// every punch, grab, finisher and door press before it counts. Everyone else sends "claims" to the host
// and shows what the host decides. The host sends the whole round state on every change (reliable) and 4
// times a second (so late joiners and lost packets catch up), plus one-off effect messages (a punch landed,
// a survivor was eliminated, a door was hit) that every headset plays at once.
//
// Who is host: whoever the state says, as long as they're in the room. When the host leaves, the player
// with the lowest id takes over from the last state it got (everyone works out the same answer by
// itself). Someone joining waits a moment for the state before doing anything, so a joiner never resets
// a round in progress. Not in a room (offline / solo) = you are the host of your own round.
//
// Messages use NetMsg.BeTheMonster on the headset-to-headset links (the lobby server just relays bytes).

using System;
using System.Collections.Generic;
using SnowmanImprection.Net;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    [DefaultExecutionOrder(-30)]
    public class BtmRound : MonoBehaviour
    {
        public static BtmRound Instance { get; private set; }

        public BtmSettings settings = new BtmSettings();
        [Tooltip("Where players stand in the lobby (between rounds, after being eliminated, late joiners).")]
        public Transform[] lobbySpawns = new Transform[0];
        [Tooltip("Font for the menus and HUD (the lobby computer's font).")]
        public Font font;
        [Tooltip("Seconds a joiner waits for the host's state before deciding there is no round yet.")]
        public float joinWaitSeconds = 2.5f;

        // ------------------------------------------------------------------ public state
        /// The round as this headset knows it (the host's copy on the host).
        public BtmRoundState State { get; private set; } = new BtmRoundState();
        public bool IsHost => hosting;
        public uint HostId => hosting ? BtmPlayers.LocalId : State.HostId;
        public BtmPlayerEntry Me => State.Find(BtmPlayers.LocalId);
        public MonsterDefinition RoundMonster => MonsterRoster.Instance ? MonsterRoster.Instance.Get(State.MonsterType) : null;
        public BtmMap RoundMap => State.Map != BtmRoundState.NoMap ? BtmMap.Get(State.Map) : null;
        public float PhaseSecondsLeft => Mathf.Max(0f, State.PhaseEndsAt - Time.time);
        /// True once we know the round (we're the host, or we got the host's state).
        public bool Synced => hosting || haveState;
        /// Goes up every time you join or leave a room (round ids start again in a new room).
        public int Epoch { get; private set; }

        // ------------------------------------------------------------------ events (on every headset)
        /// The state changed (old copy, new state).
        public event Action<BtmRoundState, BtmRoundState> OnStateChanged;
        /// A punch landed: victim, where, knockback velocity, hits now, eliminated?, by whom.
        public event Action<uint, Vector3, Vector3, int, bool, uint> OnPunched;
        /// A survivor was eliminated by a finisher (or the last punch): victim, style, where, direction, by.
        public event Action<uint, ElimStyle, Vector3, Vector3, uint> OnEliminated;
        public event Action<uint, uint, int> OnGrabbed;      // victim, monster, hand
        public event Action<uint, Vector3> OnReleased;        // victim, throw velocity
        public event Action<int, Vector3, Vector3, int> OnDoorImpact; // door, point, direction, 1 dented / 2 destroyed
        public event Action<int, DoorState> OnDoorMoved;

        // ------------------------------------------------------------------ message kinds
        const byte K_State = 1;
        const byte K_Prefs = 10, K_Punch = 11, K_Grab = 12, K_Release = 13, K_Execute = 14, K_DoorToggle = 15, K_DoorHit = 16;
        const byte K_FxPunch = 20, K_FxElim = 21, K_FxGrab = 22, K_FxRelease = 23, K_FxDoorImpact = 24, K_FxDoorMoved = 25;

        BtmRules rules;
        bool hosting, haveState;
        float joinedAt = -99f, nextTick, nextHeartbeat;
        uint lastSeenLocalId = uint.MaxValue;
        readonly NetWriter claimW = new(), stateW = new(), fxW = new();
        readonly NetReader localReader = new();
        readonly List<uint> released = new();
        SnowmanNetwork hookedNet;
        BtmRoundState published;
        readonly List<BlastDoor> doors = new();

        public IReadOnlyList<BlastDoor> Doors => doors;

        // ================================================================== life cycle
        void Awake()
        {
            Instance = this;
            if (font) BtmUi.Font = font;
            var roster = MonsterRoster.Instance ? MonsterRoster.Instance : FindObjectOfType<MonsterRoster>();
            monsterCount = roster ? Mathf.Max(1, roster.Count) : 1;
            defaultMonster = (byte)(roster ? Mathf.Clamp(roster.defaultMonster, 0, Mathf.Max(0, roster.Count - 1)) : 0);
            mapCount = Mathf.Max(1, FindObjectsOfType<BtmMap>().Length);
            rules = NewRules(State);
            hosting = true; // until we're in a room
            State.HostId = BtmPlayers.LocalId;
        }

        void Start()
        {
            doors.Clear();
            doors.AddRange(FindObjectsOfType<BlastDoor>());
            doors.Sort((a, b) => a.doorIndex.CompareTo(b.doorIndex));
            for (int i = 0; i < doors.Count; i++) doors[i].doorIndex = i;
            rules.SetDoorCount(doors.Count);
            published = State.Clone();
            Hook();
            Debug.Log($"[BeTheMonster] Round ready: {MonsterRoster.Instance?.Count ?? 0} monsters, {BtmMap.All.Count} maps, {doors.Count} blast doors.");
        }

        int monsterCount = 1, mapCount = 1; byte defaultMonster;

        BtmRules NewRules(BtmRoundState s)
        {
            return new BtmRules(s, settings, Environment.TickCount)
            {
                MonsterCount = monsterCount,
                DefaultMonster = defaultMonster,
                MapCount = mapCount,
                IsEditor = Application.isEditor,
                PidOf = id =>
                {
                    var net = SnowmanNetwork.Instance;
                    if (!net) return null;
                    if (id == net.LocalId) return net.LocalPid;
                    return net.Peers.TryGetValue(id, out var p) ? p.Pid : null;
                },
            };
        }

        void Hook()
        {
            var net = SnowmanNetwork.Instance;
            if (!net || net == hookedNet) return;
            hookedNet = net;
            net.RegisterHandler(NetMsg.BeTheMonster, OnMessage);
            net.OnJoinedRoom += JoinedRoom;
            net.OnLeftRoom += LeftRoom;
            net.OnPeerJoined += PeerJoined;
            net.Mesh.OnPeerLinked += PeerLinked;
            if (net.Status == NetStatus.InRoom) JoinedRoom(net.RoomCode);
            foreach (var p in net.Peers.Values) PeerJoined(p);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (hookedNet)
            {
                hookedNet.UnregisterHandler(NetMsg.BeTheMonster);
                hookedNet.OnJoinedRoom -= JoinedRoom;
                hookedNet.OnLeftRoom -= LeftRoom;
                hookedNet.OnPeerJoined -= PeerJoined;
                hookedNet.Mesh.OnPeerLinked -= PeerLinked;
                // remote snowmen live on between scenes: take the Be the Monster parts off them
                foreach (var p in hookedNet.Peers.Values)
                    if (p.Avatar) foreach (var r in p.Avatar.GetComponents<BtmRemotePlayer>()) Destroy(r);
            }
        }

        void JoinedRoom(string code)
        {
            // a fresh room: wait for its host's state (if there's a round going on, don't reset it)
            hosting = false; haveState = false;
            joinedAt = Time.unscaledTime;
            Epoch++;
            var fresh = new BtmRoundState();
            ReplaceState(fresh);
        }

        void LeftRoom()
        {
            // alone again: host your own round
            Epoch++;
            var fresh = new BtmRoundState();
            ReplaceState(fresh);
            BecomeHost();
        }

        void PeerJoined(RoomPeer p)
        {
            if (p.Avatar && !p.Avatar.GetComponent<BtmRemotePlayer>())
                p.Avatar.gameObject.AddComponent<BtmRemotePlayer>().Init(p.Id);
        }

        void PeerLinked(uint id)
        {
            if (hosting) SendState(id, true); // the newcomer gets the round straight away
        }

        void ReplaceState(BtmRoundState s)
        {
            var old = State;
            State = s;
            rules = NewRules(State);
            rules.SetDoorCount(doors.Count);
            published = State.Clone();
            OnStateChanged?.Invoke(old, State);
        }

        void BecomeHost()
        {
            hosting = true; haveState = true;
            rules = NewRules(State);
            rules.TakeOver(BtmPlayers.LocalId, Time.time);
            rules.SetDoorCount(doors.Count);
            Debug.Log("[BeTheMonster] This headset is now the round's host.");
            Publish();
        }

        // ================================================================== update
        void Update()
        {
            Hook();
            var net = SnowmanNetwork.Instance;
            bool inRoom = net && net.Status == NetStatus.InRoom;
            var present = BtmPlayers.Present();

            if (BtmPlayers.LocalId != lastSeenLocalId) { lastSeenLocalId = BtmPlayers.LocalId; if (hosting) State.HostId = lastSeenLocalId; }

            if (!hosting)
            {
                bool hostHere = haveState && present.Contains(State.HostId) && State.HostId != BtmPlayers.LocalId;
                if (!inRoom) LeftRoom();
                else if (!hostHere && (haveState || Time.unscaledTime - joinedAt > joinWaitSeconds))
                {
                    // no host (it left, or nobody is running a round): the lowest id in the room takes over
                    uint lowest = uint.MaxValue;
                    foreach (var id in present) if (id < lowest) lowest = id;
                    if (lowest == BtmPlayers.LocalId) BecomeHost();
                }
            }

            if (!hosting) return;
            if (Time.time >= nextTick)
            {
                nextTick = Time.time + 0.05f;
                released.Clear();
                if (rules.Tick(Time.time, present, released))
                {
                    foreach (var id in released) SendFxRelease(id, Vector3.zero);
                    Publish();
                }
            }
            if (inRoom && Time.unscaledTime >= nextHeartbeat)
            {
                nextHeartbeat = Time.unscaledTime + 0.25f;
                SendState(0, false);
            }
        }

        /// The host changed the state: tell everyone (reliable) and update this headset.
        void Publish()
        {
            State.HostId = BtmPlayers.LocalId;
            SendState(0, true);
            var old = published;
            published = State.Clone();
            OnStateChanged?.Invoke(old, State);
        }

        void SendState(uint to, bool reliable)
        {
            var net = SnowmanNetwork.Instance;
            if (!net || net.Status != NetStatus.InRoom) return;
            stateW.Reset(); stateW.U8((byte)NetMsg.BeTheMonster); stateW.U8(K_State);
            State.Write(stateW, Time.time);
            if (to == 0) net.SendToAll(stateW, reliable); else net.SendTo(to, stateW, reliable);
        }

        // ================================================================== claims (from this headset)

        /// Your PLAY / monster / map choices (sent on change and every couple of seconds by BtmLocalPlayer).
        public void SendPrefs(bool ready, int monster, byte mapVote)
        {
            var w = BeginClaim(K_Prefs); w.Bool(ready); w.U8((byte)Mathf.Clamp(monster, 0, 255)); w.U8(mapVote);
            SendClaim(w);
        }

        public void ClaimPunch(uint victim, bool leftHand, Vector3 point, Vector3 velocity)
        {
            var w = BeginClaim(K_Punch); w.U32(victim); w.U8(leftHand ? (byte)0 : (byte)1); w.Vec3(point); w.Vec3(velocity);
            SendClaim(w);
        }

        public void ClaimGrab(uint victim, bool leftHand)
        {
            var w = BeginClaim(K_Grab); w.U32(victim); w.U8(leftHand ? (byte)0 : (byte)1);
            SendClaim(w);
        }

        public void ClaimRelease(Vector3 throwVelocity)
        {
            var w = BeginClaim(K_Release); w.Vec3(throwVelocity);
            SendClaim(w);
        }

        public void ClaimExecute(ElimStyle style, Vector3 direction)
        {
            var w = BeginClaim(K_Execute); w.U8((byte)style); w.Vec3(direction);
            SendClaim(w);
        }

        public void PressDoor(int door)
        {
            var w = BeginClaim(K_DoorToggle); w.U8((byte)door);
            SendClaim(w);
        }

        public void ClaimDoorHit(int door, int strength, Vector3 point, Vector3 direction)
        {
            var w = BeginClaim(K_DoorHit); w.U8((byte)door); w.U8((byte)Mathf.Clamp(strength, 1, 3)); w.Vec3(point); w.Vec3(direction);
            SendClaim(w);
        }

        NetWriter BeginClaim(byte kind)
        {
            claimW.Reset(); claimW.U8((byte)NetMsg.BeTheMonster); claimW.U8(kind);
            return claimW;
        }

        void SendClaim(NetWriter w)
        {
            var net = SnowmanNetwork.Instance;
            if (hosting || !net || net.Status != NetStatus.InRoom)
            {
                if (!hosting) return; // still waiting for the host's state
                localReader.Set(w.Buffer, 1, w.Length - 1);
                Handle(BtmPlayers.LocalId, localReader);
                return;
            }
            if (!haveState || State.HostId == 0) return;
            net.SendTo(State.HostId, w, true);
        }

        // ================================================================== incoming
        void OnMessage(uint from, NetReader r) => Handle(from, r);

        void Handle(uint from, NetReader r)
        {
            byte kind = r.U8();
            if (kind == K_State) { ReceiveState(from, r); return; }
            if (kind < 20) { if (hosting) HandleClaim(from, kind, r); return; }
            // effects: only from the host (or ourselves when hosting)
            if (from != HostId && !(hosting && from == BtmPlayers.LocalId)) return;
            PlayFx(kind, r);
        }

        void ReceiveState(uint from, NetReader r)
        {
            var s = new BtmRoundState();
            s.Read(r, Time.time);
            if (s.HostId != from) return; // only a host speaks for the round
            if (hosting)
            {
                // two hosts (both thought the other had left): the lower id keeps it
                if (from > BtmPlayers.LocalId) { SendState(from, true); return; }
                hosting = false;
                Debug.Log("[BeTheMonster] Another headset is the round's host; following it.");
            }
            else if (haveState && s.HostId == State.HostId && s.Seq < State.Seq && State.Seq - s.Seq < 100000) return; // old news
            haveState = true;
            var old = State;
            State = s;
            published = s; // clients never change it, so no copy is needed
            OnStateChanged?.Invoke(old, State);
        }

        void HandleClaim(uint from, byte kind, NetReader r)
        {
            float now = Time.time;
            float size = Player.PlayerSize.Current;
            switch (kind)
            {
                case K_Prefs:
                {
                    bool ready = r.Bool(); byte pref = r.U8(); byte vote = r.U8();
                    if (rules.Prefs(from, ready, pref, vote)) Publish();
                    break;
                }
                case K_Punch:
                {
                    uint victim = r.U32(); r.U8(); var point = r.Vec3(); var vel = Vector3.ClampMagnitude(r.Vec3(), 30f * size);
                    var v = rules.Punch(from, victim, now, NearBody(from, victim, 1.3f * size));
                    if (v == null) break;
                    var def = RoundMonster;
                    float kb = (def != null ? def.knockback : 4.5f) * size;
                    Vector3 dir = Vector3.ProjectOnPlane(vel, Vector3.up);
                    if (dir.sqrMagnitude < 0.01f && BtmPlayers.TryGetPose(victim, out var vh, out _, out _) && BtmPlayers.TryGetPose(from, out var mh, out _, out _))
                        dir = Vector3.ProjectOnPlane(vh - mh, Vector3.up);
                    Vector3 push = dir.normalized * kb + Vector3.up * kb * 0.35f;
                    fxW.Reset(); fxW.U8((byte)NetMsg.BeTheMonster); fxW.U8(K_FxPunch);
                    fxW.U32(victim); fxW.Vec3(point); fxW.Vec3(push); fxW.U8(v.Hits); fxW.Bool(v.Eliminated); fxW.U32(from);
                    BroadcastFx();
                    Publish();
                    break;
                }
                case K_Grab:
                {
                    uint victim = r.U32(); byte hand = r.U8();
                    var v = rules.Grab(from, victim, hand, now, NearBody(from, victim, 1.3f * size));
                    if (v == null) break;
                    fxW.Reset(); fxW.U8((byte)NetMsg.BeTheMonster); fxW.U8(K_FxGrab); fxW.U32(victim); fxW.U32(from); fxW.U8(hand);
                    BroadcastFx();
                    Publish();
                    break;
                }
                case K_Release:
                {
                    var vel = Vector3.ClampMagnitude(r.Vec3(), 14f * size);
                    var v = rules.Release(from);
                    if (v == null) break;
                    SendFxRelease(v.Id, vel);
                    Publish();
                    break;
                }
                case K_Execute:
                {
                    var style = (ElimStyle)Mathf.Clamp(r.U8(), 1, 3);
                    var dir = Vector3.ClampMagnitude(r.Vec3(), 1f);
                    var held = rules.HeldBy(from);
                    Vector3 at = held != null && BtmPlayers.TryGetPose(held.Id, out var h, out _, out _) ? h : Vector3.zero;
                    var v = rules.Execute(from, style);
                    if (v == null) break;
                    fxW.Reset(); fxW.U8((byte)NetMsg.BeTheMonster); fxW.U8(K_FxElim);
                    fxW.U32(v.Id); fxW.U8((byte)style); fxW.Vec3(at); fxW.Vec3(dir); fxW.U32(from);
                    BroadcastFx();
                    Publish();
                    break;
                }
                case K_DoorToggle:
                {
                    int door = r.U8();
                    if (!rules.DoorToggle(from, door, now)) break;
                    fxW.Reset(); fxW.U8((byte)NetMsg.BeTheMonster); fxW.U8(K_FxDoorMoved); fxW.U8((byte)door); fxW.U8((byte)State.Doors[door]);
                    BroadcastFx();
                    Publish();
                    break;
                }
                case K_DoorHit:
                {
                    int door = r.U8(); int strength = r.U8(); var point = r.Vec3(); var dir = Vector3.ClampMagnitude(r.Vec3(), 1f);
                    bool near = door < doors.Count && doors[door] && NearDoor(from, doors[door], 2.5f * size);
                    int result = rules.DoorHit(from, door, strength, now, near);
                    if (result == 0) break;
                    fxW.Reset(); fxW.U8((byte)NetMsg.BeTheMonster); fxW.U8(K_FxDoorImpact);
                    fxW.U8((byte)door); fxW.Vec3(point); fxW.Vec3(dir); fxW.U8((byte)result);
                    BroadcastFx();
                    Publish();
                    break;
                }
            }
        }

        void SendFxRelease(uint victim, Vector3 vel)
        {
            fxW.Reset(); fxW.U8((byte)NetMsg.BeTheMonster); fxW.U8(K_FxRelease); fxW.U32(victim); fxW.Vec3(vel);
            BroadcastFx();
        }

        /// Sends the effect in fxW to everyone and plays it here.
        void BroadcastFx()
        {
            var net = SnowmanNetwork.Instance;
            if (net && net.Status == NetStatus.InRoom) net.SendToAll(fxW, true);
            var r = new NetReader().Set(fxW.Buffer, 2, fxW.Length - 2);
            PlayFx(fxW.Buffer[1], r);
        }

        /// The host's check that a hit really happened where it says: the monster's hand (as the host sees it,
        /// ~0.1 s behind) is near the survivor's body. `slack` allows for network delay.
        bool NearBody(uint monster, uint victim, float slack)
        {
            if (!BtmPlayers.TryGetPose(monster, out _, out var l, out var rr)) return false;
            if (!BtmPlayers.TryGetPose(victim, out var vh, out _, out _)) return false;
            BtmPlayers.BodyCapsule(vh, out var a, out var b, out float rad);
            float d = Mathf.Min(BtmPlayers.DistanceToSegment(l, a, b), BtmPlayers.DistanceToSegment(rr, a, b));
            return d <= rad + slack;
        }

        bool NearDoor(uint monster, BlastDoor door, float slack)
        {
            if (!BtmPlayers.TryGetPose(monster, out _, out var l, out var rr)) return false;
            var b = door.SlabBounds;
            return Mathf.Min(b.SqrDistance(l), b.SqrDistance(rr)) <= slack * slack;
        }

        void PlayFx(byte kind, NetReader r)
        {
            switch (kind)
            {
                case K_FxPunch:
                {
                    uint victim = r.U32(); var point = r.Vec3(); var push = r.Vec3(); int hits = r.U8(); bool elim = r.Bool(); uint by = r.U32();
                    OnPunched?.Invoke(victim, point, push, hits, elim, by);
                    if (elim) OnEliminated?.Invoke(victim, ElimStyle.Punch, point, push.normalized, by);
                    break;
                }
                case K_FxElim:
                {
                    uint victim = r.U32(); var style = (ElimStyle)r.U8(); var at = r.Vec3(); var dir = r.Vec3(); uint by = r.U32();
                    OnEliminated?.Invoke(victim, style, at, dir, by);
                    break;
                }
                case K_FxGrab:
                {
                    uint victim = r.U32(); uint monster = r.U32(); int hand = r.U8();
                    OnGrabbed?.Invoke(victim, monster, hand);
                    break;
                }
                case K_FxRelease:
                {
                    uint victim = r.U32(); var vel = r.Vec3();
                    OnReleased?.Invoke(victim, vel);
                    break;
                }
                case K_FxDoorImpact:
                {
                    int door = r.U8(); var point = r.Vec3(); var dir = r.Vec3(); int result = r.U8();
                    OnDoorImpact?.Invoke(door, point, dir, result);
                    break;
                }
                case K_FxDoorMoved:
                {
                    int door = r.U8(); var st = (DoorState)Mathf.Min(r.U8(), 2);
                    OnDoorMoved?.Invoke(door, st);
                    break;
                }
            }
        }

        // ================================================================== helpers for other scripts

        public BtmPlayerEntry Entry(uint id) => State.Find(id);

        /// The lobby spot for a player (spread over the lobby spawns by their place in the list).
        public Transform LobbySpawnFor(uint id)
        {
            if (lobbySpawns == null || lobbySpawns.Length == 0) return transform;
            int i = 0;
            foreach (var p in State.Players) { if (p.Id == id) break; i++; }
            var t = lobbySpawns[i % lobbySpawns.Length];
            return t ? t : transform;
        }

        public DoorState DoorStateOf(int door) => door >= 0 && door < State.Doors.Length ? State.Doors[door] : DoorState.Open;
        public float DoorHealth01(int door) => door >= 0 && door < State.DoorHp.Length ? State.DoorHp[door] / (float)Mathf.Max(1, (int)settings.doorHealth) : 1f;
    }
}
