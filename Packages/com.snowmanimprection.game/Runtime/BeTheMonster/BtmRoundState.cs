// Snowman Imprection - Be the Monster: the round state
// Everything every headset needs to agree on: the phase and its timer, the map, who the monster is and which
// monster they play, each player's role, hits, knock-downs and grabs, the "rounds since monster" counters and
// the blast doors. The host (BtmRound) owns it, changes it through BtmRules and sends it to everyone: on
// every change (reliable) and 4 times a second (unreliable, so late joiners and lost packets catch up).
// Times are local clock values; on the wire they are "seconds left", so clocks never need to match.

using System;
using System.Collections.Generic;
using SnowmanImprection.Net;

namespace SnowmanImprection.BeTheMonster
{
    public enum BtmPhase : byte
    {
        Waiting = 0,   // in the lobby, waiting for enough players to press PLAY
        Countdown = 1, // enough players are ready: the round starts when the countdown ends
        HeadStart = 2, // everyone is on the map; the monster is held in its den while survivors run and hide
        Hunt = 3,      // the monster is loose
        RoundOver = 4, // the result is shown, then everyone goes back to the lobby
    }

    public enum BtmRole : byte { None = 0, Survivor = 1, Monster = 2 }
    public enum BtmWinner : byte { None = 0, Monster = 1, Survivors = 2 }
    public enum BtmEndReason : byte { None = 0, AllCaught = 1, TimeUp = 2, MonsterLeft = 3, SurvivorsLeft = 4 }

    /// How a survivor was eliminated (picks the effect).
    public enum ElimStyle : byte { Punch = 0, Limb = 1, Head = 2, Body = 3 }

    public enum DoorState : byte { Open = 0, Closed = 1, Destroyed = 2 }

    public class BtmPlayerEntry
    {
        public uint Id;
        public bool Ready;
        /// Index into the MonsterRoster of the monster this player wants to be.
        public byte MonsterPref;
        /// Index of the map this player voted for (255 = no vote).
        public byte MapVote = 255;
        /// Rounds since this player was the monster (MonsterLottery.Never = never).
        public byte RoundsSince = MonsterLottery.Never;
        public BtmRole Role;
        /// Punches taken this round (BtmRules.MaxHits eliminates).
        public byte Hits;
        public bool Eliminated;
        /// Which spawn point of the map (survivors are spread over them).
        public byte Spawn;
        /// Knocked down until this local time (0 = standing).
        public float KnockedUntil;
        /// Monster holding this survivor (0 = nobody) and with which hand (0 left, 1 right).
        public uint HeldBy;
        public byte HeldHand;
        /// Local time the monster has to let go by.
        public float HeldUntil;

        public bool InRound => Role != BtmRole.None;
        public bool AliveSurvivor => Role == BtmRole.Survivor && !Eliminated;

        public BtmPlayerEntry Clone() => (BtmPlayerEntry)MemberwiseClone();
    }

    public class BtmRoundState
    {
        public const byte Version = 1;
        public const byte NoMap = 255;

        public uint HostId;
        public uint Seq;
        public ushort RoundId;
        public BtmPhase Phase = BtmPhase.Waiting;
        public float PhaseEndsAt;
        public byte Map = NoMap;
        public uint MonsterId;
        public byte MonsterType;
        public uint LastMonsterId;
        public BtmWinner Winner;
        public BtmEndReason Reason;
        public List<BtmPlayerEntry> Players { get; private set; } = new();
        public DoorState[] Doors = Array.Empty<DoorState>();
        public byte[] DoorHp = Array.Empty<byte>();

        public BtmPlayerEntry Find(uint id)
        {
            foreach (var p in Players) if (p.Id == id) return p;
            return null;
        }

        public BtmPlayerEntry Monster => MonsterId != 0 || Phase >= BtmPhase.HeadStart ? FindRole(BtmRole.Monster) : null;

        BtmPlayerEntry FindRole(BtmRole r)
        {
            foreach (var p in Players) if (p.Role == r) return p;
            return null;
        }

        public bool InRound => Phase == BtmPhase.HeadStart || Phase == BtmPhase.Hunt || Phase == BtmPhase.RoundOver;

        public int ReadyCount { get { int n = 0; foreach (var p in Players) if (p.Ready) n++; return n; } }
        public int SurvivorsTotal { get { int n = 0; foreach (var p in Players) if (p.Role == BtmRole.Survivor) n++; return n; } }
        public int SurvivorsAlive { get { int n = 0; foreach (var p in Players) if (p.AliveSurvivor) n++; return n; } }

        public int VotesFor(byte map) { int n = 0; foreach (var p in Players) if (p.MapVote == map) n++; return n; }

        public void EnsureDoors(int count)
        {
            if (Doors.Length == count) return;
            Doors = new DoorState[count];
            DoorHp = new byte[count];
        }

        public BtmRoundState Clone()
        {
            var c = (BtmRoundState)MemberwiseClone();
            c.Players = new List<BtmPlayerEntry>(Players.Count);
            foreach (var p in Players) c.Players.Add(p.Clone());
            c.Doors = (DoorState[])Doors.Clone();
            c.DoorHp = (byte[])DoorHp.Clone();
            return c;
        }

        // ------------------------------------------------------------------ wire format
        // u8 version, u32 host, u32 seq, u16 round, u8 phase, f32 secondsLeft, u8 map, u32 monster, u8 monsterType,
        // u32 lastMonster, u8 winner, u8 reason, u8 playerCount, players..., u8 doorCount, (u8 state, u8 hp)...
        // player: u32 id, u8 flags (ready, eliminated, roleLo, roleHi, heldHand), u8 pref, u8 vote, u8 since,
        //         u8 hits, u8 spawn, u16 knockedLeft (centiseconds), u32 heldBy
        public void Write(NetWriter w, float now)
        {
            w.U8(Version);
            w.U32(HostId); w.U32(Seq); w.U16(RoundId);
            w.U8((byte)Phase); w.F32(Math.Max(0f, PhaseEndsAt - now));
            w.U8(Map); w.U32(MonsterId); w.U8(MonsterType); w.U32(LastMonsterId);
            w.U8((byte)Winner); w.U8((byte)Reason);
            var players = Players;
            int n = Math.Min(players.Count, 64);
            w.U8((byte)n);
            for (int i = 0; i < n; i++)
            {
                var p = players[i];
                int flags = (p.Ready ? 1 : 0) | (p.Eliminated ? 2 : 0) | (((int)p.Role & 3) << 2) | ((p.HeldHand & 1) << 4);
                w.U32(p.Id); w.U8((byte)flags); w.U8(p.MonsterPref); w.U8(p.MapVote); w.U8(p.RoundsSince);
                w.U8(p.Hits); w.U8(p.Spawn);
                w.U16((ushort)Math.Min(65000, Math.Max(0, (int)((p.KnockedUntil - now) * 100f))));
                w.U32(p.HeldBy);
            }
            int d = Math.Min(Doors.Length, 64);
            w.U8((byte)d);
            for (int i = 0; i < d; i++) { w.U8((byte)Doors[i]); w.U8(DoorHp[i]); }
        }

        /// Reads a state written by Write. Throws on a bad or foreign message (the caller drops it).
        public void Read(NetReader r, float now)
        {
            if (r.U8() != Version) throw new InvalidOperationException("Be the Monster state from another version");
            HostId = r.U32(); Seq = r.U32(); RoundId = r.U16();
            Phase = (BtmPhase)Math.Min((int)r.U8(), (int)BtmPhase.RoundOver);
            PhaseEndsAt = now + Math.Min(r.F32(), 3600f);
            Map = r.U8(); MonsterId = r.U32(); MonsterType = r.U8(); LastMonsterId = r.U32();
            Winner = (BtmWinner)Math.Min((int)r.U8(), 2); Reason = (BtmEndReason)Math.Min((int)r.U8(), 4);
            int n = r.U8();
            var players = Players;
            players.Clear();
            for (int i = 0; i < n; i++)
            {
                var p = new BtmPlayerEntry { Id = r.U32() };
                int flags = r.U8();
                p.Ready = (flags & 1) != 0; p.Eliminated = (flags & 2) != 0;
                p.Role = (BtmRole)Math.Min((flags >> 2) & 3, 2); p.HeldHand = (byte)((flags >> 4) & 1);
                p.MonsterPref = r.U8(); p.MapVote = r.U8(); p.RoundsSince = r.U8();
                p.Hits = r.U8(); p.Spawn = r.U8();
                int knock = r.U16();
                p.KnockedUntil = knock > 0 ? now + knock / 100f : 0f;
                p.HeldBy = r.U32();
                players.Add(p);
            }
            int d = r.U8();
            EnsureDoors(d);
            for (int i = 0; i < d; i++) { Doors[i] = (DoorState)Math.Min((int)r.U8(), 2); DoorHp[i] = r.U8(); }
        }
    }
}
