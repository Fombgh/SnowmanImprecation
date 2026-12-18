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
        [Tooltip("A lit material the gore copies (blood, flesh, snow pieces), so its shader is in builds.")]
        public Material goreMaterial;
        [Tooltip("Seconds a joiner waits for the host's state before deciding there is no round yet.")]
        public float joinWaitSeconds = 2.5f;

        // ------------------------------------------------------------------ public state
        /// The round as this headset knows it (the host's copy on the host).
        public BtmRoundState State { get; private set; } = new BtmRoundState();
        public bool IsHost => hosting;
        public uint HostId => hosting ? BtmPlayers.LocalId : State.HostId;
        public BtmPlayerEntry Me => State.Find(BtmPlayers.LocalId);
        /// The monster the first monster of the round plays (each monster player plays the one THEY picked).
        public MonsterDefinition RoundMonster => MonsterRoster.Instance ? MonsterRoster.Instance.Get(State.MonsterType) : null;
        /// The monster this player plays this round (null if they're not a monster).
        public MonsterDefinition MonsterOf(uint id)
        {
            var e = State.Find(id);
            return e != null && e.Role == BtmRole.Monster && State.InRound && MonsterRoster.Instance ? MonsterRoster.Instance.Get(e.MonsterType) : null;
        }
        /// Seconds until your ability is ready (host's view; clients estimate from when they last used it).
        public float AbilityCooldownLeft => hosting ? rules.AbilityCooldown(BtmPlayers.LocalId, Time.time) : Mathf.Max(0f, localAbilityReady - Time.time);
        float localAbilityReady;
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
        /// A limb finisher tore an arm off a survivor who lives on: victim, left arm?, where, direction, by.
        public event Action<uint, bool, Vector3, Vector3, uint> OnLimbLost;
        /// A monster used its ability: monster, ability, where (hand / feet), direction.
        public event Action<uint, BtmAbility, Vector3, Vector3> OnAbility;
        /// A web hit a survivor: victim, where, push, hits now, eliminated?, by.
        public event Action<uint, Vector3, Vector3, int, bool, uint> OnWebHit;
        /// A shapeshifter changed form: monster, disguised now?
        public event Action<uint, bool> OnShift;
        /// A monster holding a survivor started (active) or stopped pulling them apart with its other hand:
        /// victim, monster, style (limb / head / body), left arm?, active. The stretch before the snap.
        public event Action<uint, uint, ElimStyle, bool, bool> OnPull;
        /// A monster's rope / wall crawl changed: monster, flags (1 = on a web rope, 2 = crawling a wall), rope anchor.
        public event Action<uint, byte, Vector3> OnMonsterMove;
        /// Rope / crawl flags of each monster as last heard (for remote rigs and rope lines).
        public readonly Dictionary<uint, (byte flags, Vector3 anchor)> MonsterMoves = new();

        // ------------------------------------------------------------------ message kinds
        const byte K_State = 1, K_Move = 9;
        const byte K_Prefs = 10, K_Punch = 11, K_Grab = 12, K_Release = 13, K_Execute = 14, K_DoorToggle = 15, K_DoorHit = 16,
                   K_Ability = 17, K_Shift = 18, K_Pull = 19;
        const byte K_FxPunch = 20, K_FxElim = 21, K_FxGrab = 22, K_FxRelease = 23, K_FxDoorImpact = 24, K_FxDoorMoved = 25,
                   K_FxLimb = 26, K_FxAbility = 27, K_FxWebHit = 28, K_FxShift = 29, K_FxPull = 30, K_FxMove = 31;

        /// A web in flight (simulated on the host only, which decides what it hits).
        struct Web { public uint by; public Vector3 pos, vel; public float until; }
        readonly List<Web> webs = new();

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
            VoiceChat.PitchFor = VoicePitch;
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
                AbilityOf = type =>
                {
                    var def = MonsterRoster.Instance ? MonsterRoster.Instance.Get(type) : null;
                    return def != null ? def.ability : BtmAbility.None;
                },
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

        /// Monsters talk deep; to a monster, everyone else sounds small and squeaky. (A shapeshifter in snowman
        /// form keeps a normal voice so they don't give themselves away.)
        public float monsterVoicePitch = 0.68f, preyVoicePitch = 1.45f;
        float VoicePitch(uint peer)
        {
            var s = State;
            if (!s.InRound) return 1f;
            var e = s.Find(peer);
            if (e == null) return 1f;
            if (e.Role == BtmRole.Monster && !e.Disguised) return monsterVoicePitch;
            var me = s.Find(BtmPlayers.LocalId);
            if (me != null && me.Role == BtmRole.Monster && !me.Eliminated) return preyVoicePitch;
            return 1f;
        }

        void OnDestroy()
        {
            if (VoiceChat.PitchFor == (System.Func<uint, float>)VoicePitch) VoiceChat.PitchFor = null;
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
            StepWebs(Time.deltaTime);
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

        /// Your monster choice and your map / mode votes (sent on change and every couple of seconds by BtmLocalPlayer).
        public void SendPrefs(int monster, byte mapVote, byte modeVote)
        {
            var w = BeginClaim(K_Prefs); w.U8((byte)Mathf.Clamp(monster, 0, 255)); w.U8(mapVote); w.U8(modeVote);
            SendClaim(w);
        }

        /// Use your monster's ability. `at` / `dir`: the right hand and where it points (the web), or your feet.
        public void ClaimAbility(Vector3 at, Vector3 dir)
        {
            var def = MonsterOf(BtmPlayers.LocalId);
            if (def == null || AbilityCooldownLeft > 0f) return;
            localAbilityReady = Time.time + (def.ability == BtmAbility.WebShot ? settings.webCooldown : settings.frostCooldown);
            var w = BeginClaim(K_Ability); w.Vec3(at); w.Vec3(dir);
            SendClaim(w);
        }

        /// Shapeshifter: switch between monster and snowman.
        public void ClaimShift()
        {
            var w = BeginClaim(K_Shift);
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

        public void ClaimExecute(ElimStyle style, Vector3 direction, bool leftArm)
        {
            var w = BeginClaim(K_Execute); w.U8((byte)style); w.Vec3(direction); w.Bool(leftArm);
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

        /// Started / stopped pulling the survivor you hold apart with your other hand (the stretch before a finisher).
        public void ClaimPull(ElimStyle style, bool leftArm, bool active)
        {
            var w = BeginClaim(K_Pull); w.U8((byte)style); w.Bool(leftArm); w.Bool(active);
            SendClaim(w);
        }

        /// Your web rope / wall crawl changed (sent only on change): flags 1 = rope, 2 = crawl; anchor = rope end.
        public void ClaimMove(byte flags, Vector3 anchor)
        {
            var w = BeginClaim(K_Move); w.U8(flags); w.Vec3(anchor);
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
                    byte pref = r.U8(); byte vote = r.U8(); byte mode = r.U8();
                    if (rules.Prefs(from, pref, vote, mode)) Publish();
                    break;
                }
                case K_Punch:
                {
                    uint victim = r.U32(); r.U8(); var point = r.Vec3(); var vel = Vector3.ClampMagnitude(r.Vec3(), 30f * size);
                    var v = rules.Punch(from, victim, now, NearBody(from, victim, 1.3f * size));
                    if (v == null) break;
                    var def = MonsterOf(from);
                    float kb = (def != null ? def.knockback : 4.5f) * size;
                    Vector3 dir = Vector3.ProjectOnPlane(vel, Vector3.up);
                    if (dir.sqrMagnitude < 0.01f && BtmPlayers.TryGetPose(victim, out var vh, out _, out _) && BtmPlayers.TryGetPose(from, out var mh, out _, out _))
                        dir = Vector3.ProjectOnPlane(vh - mh, Vector3.up);
                    Vector3 push = dir.normalized * kb + Vector3.up * kb * 0.35f;
                    fxW.Reset(); fxW.U8((byte)NetMsg.BeTheMonster); fxW.U8(K_FxPunch);
                    fxW.U32(victim); fxW.Vec3(point); fxW.Vec3(push); fxW.U8(v.Hits); fxW.Bool(v.Eliminated || v.Role == BtmRole.Monster); fxW.U32(from);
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
                    bool leftArm = r.Bool();
                    var held = rules.HeldBy(from);
                    Vector3 at = held != null && BtmPlayers.TryGetPose(held.Id, out var h, out _, out _) ? h : Vector3.zero;
                    byte armsBefore = held != null ? held.LostArms : (byte)0;
                    var v = rules.Execute(from, style, now, leftArm);
                    if (v == null) break;
                    fxW.Reset(); fxW.U8((byte)NetMsg.BeTheMonster);
                    if (style == ElimStyle.Limb && !v.Eliminated && v.Role == BtmRole.Survivor)
                    {
                        bool left = (v.LostArms & ~armsBefore & 1) != 0;
                        fxW.U8(K_FxLimb); fxW.U32(v.Id); fxW.Bool(left); fxW.Vec3(at); fxW.Vec3(dir); fxW.U32(from);
                    }
                    else { fxW.U8(K_FxElim); fxW.U32(v.Id); fxW.U8((byte)style); fxW.Vec3(at); fxW.Vec3(dir); fxW.U32(from); }
                    BroadcastFx();
                    Publish();
                    break;
                }
                case K_Ability:
                {
                    var at = r.Vec3(); var dir = r.Vec3();
                    if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
                    dir.Normalize();
                    // the hand / feet must be near where the host sees the monster
                    if (!BtmPlayers.TryGetPose(from, out var mh, out _, out _) || Vector3.Distance(mh, at) > 3f * size) break;
                    var ab = rules.UseAbility(from, now);
                    if (ab == BtmAbility.None) break;
                    if (ab == BtmAbility.WebShot)
                        webs.Add(new Web { by = from, pos = at, vel = dir * webSpeed * size, until = now + settings.webFlightSeconds });
                    fxW.Reset(); fxW.U8((byte)NetMsg.BeTheMonster); fxW.U8(K_FxAbility);
                    fxW.U32(from); fxW.U8((byte)ab); fxW.Vec3(at); fxW.Vec3(dir);
                    BroadcastFx();
                    Publish();
                    break;
                }
                case K_Pull:
                {
                    var style = (ElimStyle)Mathf.Clamp(r.U8(), 1, 3); bool leftArm = r.Bool(); bool active = r.Bool();
                    var held = rules.HeldBy(from);
                    if (held == null) break;
                    fxW.Reset(); fxW.U8((byte)NetMsg.BeTheMonster); fxW.U8(K_FxPull);
                    fxW.U32(held.Id); fxW.U32(from); fxW.U8((byte)style); fxW.Bool(leftArm); fxW.Bool(active);
                    BroadcastFx();
                    break;
                }
                case K_Move:
                {
                    byte flags = r.U8(); var anchor = r.Vec3();
                    var m = State.Find(from);
                    if (m == null || m.Role != BtmRole.Monster || !State.InRound) flags = 0;
                    fxW.Reset(); fxW.U8((byte)NetMsg.BeTheMonster); fxW.U8(K_FxMove); fxW.U32(from); fxW.U8(flags); fxW.Vec3(anchor);
                    BroadcastFx();
                    break;
                }
                case K_Shift:
                {
                    if (!rules.Shift(from, now)) break;
                    var m = State.Find(from);
                    fxW.Reset(); fxW.U8((byte)NetMsg.BeTheMonster); fxW.U8(K_FxShift); fxW.U32(from); fxW.Bool(m != null && m.Disguised);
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

        [Tooltip("Speed of Broodpincer's web (m/s, real size).")]
        public float webSpeed = 16f;
        [Tooltip("Pull of gravity on a web (m/s², real size).")]
        public float webGravity = 4f;

        /// Host: moves the webs in flight and checks them against the survivors (and the world, which stops them).
        void StepWebs(float dt)
        {
            if (webs.Count == 0) return;
            float size = Player.PlayerSize.Current;
            float now = Time.time;
            int mask = ~((1 << 2) | (1 << Mathf.Max(0, LayerMask.NameToLayer("Player"))) | PlayerBodyMask());
            for (int i = webs.Count - 1; i >= 0; i--)
            {
                var w = webs[i];
                Vector3 next = w.pos + w.vel * dt;
                w.vel += Vector3.down * webGravity * size * dt;
                bool done = now > w.until;
                // survivors first (a web flies past walls only if it doesn't hit them first)
                foreach (var p in State.Players)
                {
                    if (!p.AliveSurvivor || !BtmPlayers.TryGetPose(p.Id, out var vh, out _, out _)) continue;
                    BtmPlayers.BodyCapsule(vh, out var a, out var b, out float rad);
                    if (SegmentToSegment(w.pos, next, a, b) > rad + 0.12f * size) continue;
                    var v = rules.WebHit(w.by, p.Id, now, true);
                    if (v == null) continue;
                    Vector3 push = Vector3.ProjectOnPlane(w.vel, Vector3.up).normalized * 3.5f * size + Vector3.up * 2f * size;
                    fxW.Reset(); fxW.U8((byte)NetMsg.BeTheMonster); fxW.U8(K_FxWebHit);
                    fxW.U32(p.Id); fxW.Vec3(BtmPlayers.ClosestOnSegment(w.pos, a, b)); fxW.Vec3(push); fxW.U8(v.Hits); fxW.Bool(v.Eliminated || v.Role == BtmRole.Monster); fxW.U32(w.by);
                    BroadcastFx();
                    Publish();
                    done = true;
                    break;
                }
                if (!done && Physics.Linecast(w.pos, next, mask, QueryTriggerInteraction.Ignore)) done = true;
                w.pos = next;
                if (done) webs.RemoveAt(i); else webs[i] = w;
            }
        }

        static int PlayerBodyMask()
        {
            int l = LayerMask.NameToLayer("PlayerBody");
            return l >= 0 ? 1 << l : 0;
        }

        /// Shortest distance between segments p1-q1 and p2-q2.
        static float SegmentToSegment(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s, t;
            if (a <= 1e-6f && e <= 1e-6f) return r.magnitude;
            if (a <= 1e-6f) { s = 0f; t = Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-6f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                else
                {
                    float b = Vector3.Dot(d1, d2), den = a * e - b * b;
                    s = den != 0f ? Mathf.Clamp01((b * f - c * e) / den) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
                }
            }
            return Vector3.Distance(p1 + d1 * s, p2 + d2 * t);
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
                case K_FxLimb:
                {
                    uint victim = r.U32(); bool left = r.Bool(); var at = r.Vec3(); var dir = r.Vec3(); uint by = r.U32();
                    OnLimbLost?.Invoke(victim, left, at, dir, by);
                    break;
                }
                case K_FxAbility:
                {
                    uint by = r.U32(); var ab = (BtmAbility)r.U8(); var at = r.Vec3(); var dir = r.Vec3();
                    OnAbility?.Invoke(by, ab, at, dir);
                    break;
                }
                case K_FxWebHit:
                {
                    uint victim = r.U32(); var point = r.Vec3(); var push = r.Vec3(); int hits = r.U8(); bool elim = r.Bool(); uint by = r.U32();
                    OnWebHit?.Invoke(victim, point, push, hits, elim, by);
                    if (elim) OnEliminated?.Invoke(victim, ElimStyle.Punch, point, push.normalized, by);
                    break;
                }
                case K_FxShift:
                {
                    uint by = r.U32(); bool disguised = r.Bool();
                    OnShift?.Invoke(by, disguised);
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
                case K_FxPull:
                {
                    uint victim = r.U32(); uint monster = r.U32(); var style = (ElimStyle)r.U8(); bool left = r.Bool(); bool active = r.Bool();
                    BtmCarnage.Pull(victim, monster, style, left, active);
                    OnPull?.Invoke(victim, monster, style, left, active);
                    break;
                }
                case K_FxMove:
                {
                    uint monster = r.U32(); byte flags = r.U8(); var anchor = r.Vec3();
                    if (flags == 0) MonsterMoves.Remove(monster); else MonsterMoves[monster] = (flags, anchor);
                    OnMonsterMove?.Invoke(monster, flags, anchor);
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
