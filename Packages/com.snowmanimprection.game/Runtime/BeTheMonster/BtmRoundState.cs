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
        Waiting = 0,   // in the lobby: fewer than 2 players here
        VoteMap = 1,   // 2+ players: 10 s to vote for the map at the vote table
        HeadStart = 2, // everyone is on the map; the monster is held (or, as a shapeshifter, can't attack yet)
        Hunt = 3,      // the monster is loose
        RoundOver = 4, // the result is shown, then everyone goes back to the lobby
        VoteMode = 5,  // 10 s to vote for the game mode
        Starting = 6,  // map and mode chosen: the round starts when this ends (30 s after the vote opened)
    }

    public enum BtmRole : byte { None = 0, Survivor = 1, Monster = 2 }
    public enum BtmWinner : byte { None = 0, Monster = 1, Survivors = 2 }
    public enum BtmEndReason : byte { None = 0, AllCaught = 1, TimeUp = 2, MonsterLeft = 3, SurvivorsLeft = 4 }

    /// Regular = the monster starts in its den. Shapeshifter = it starts among the survivors looking like one
    /// of them and switches between monster and snowman. Infection = everyone it kills becomes a monster too.
    public enum BtmMode : byte { Regular = 0, Shapeshifter = 1, Infection = 2 }

    /// How a survivor was hurt by a finisher (picks the effect). Limb takes an arm and doesn't kill.
    public enum ElimStyle : byte { Punch = 0, Limb = 1, Head = 2, Body = 3 }

    /// The monster ability on the button under the flashlight button.
    public enum BtmAbility : byte { None = 0, FrostPatch = 1, WebShot = 2 }

    public enum DoorState : byte { Open = 0, Closed = 1, Destroyed = 2 }

    public class BtmPlayerEntry
    {
        public uint Id;
        /// Index into the MonsterRoster of the monster this player wants to be.
        public byte MonsterPref;
        /// Votes at the vote table (255 = none).
        public byte MapVote = 255, ModeVote = 255;
        /// Rounds since this player was the monster (MonsterLottery.Never = never).
        public byte RoundsSince = MonsterLottery.Never;
        public BtmRole Role;
        /// The monster this player is playing (roster index), when Role is Monster.
        public byte MonsterType;
        /// Hearts lost this round (BtmRules.MaxHits eliminates).
        public byte Hits;
        public bool Eliminated;
        /// Arms torn off: bit 0 left, bit 1 right. Both gone = can't move.
        public byte LostArms;
        /// Shapeshifter: the monster currently looks like a snowman (can't attack).
        public bool Disguised;
        /// Which spawn point of the map (survivors are spread over them).
        public byte Spawn;
        /// Goes up when the host wants this player put back at a spawn (infected survivors).
        public byte SpawnGen;
        /// Knocked down until this local time (0 = standing), and how (0 punch, 1 web: a ragdoll fall).
        public float KnockedUntil;
        public byte KnockKind;
        /// Monster holding this survivor (0 = nobody) and with which hand (0 left, 1 right).
        public uint HeldBy;
        public byte HeldHand;
        /// Local time the monster has to let go by.
        public float HeldUntil;

        public bool InRound => Role != BtmRole.None;
        public bool AliveSurvivor => Role == BtmRole.Survivor && !Eliminated;
        public bool Armless => (LostArms & 3) == 3;
        public bool LostArm(bool left) => (LostArms & (left ? 1 : 2)) != 0;

        public BtmPlayerEntry Clone() => (BtmPlayerEntry)MemberwiseClone();
    }

    public class BtmRoundState
    {
        public const byte Version = 2;
        public const byte NoMap = 255;

        public uint HostId;
        public uint Seq;
        public ushort RoundId;
        public BtmPhase Phase = BtmPhase.Waiting;
        public float PhaseEndsAt;
        public byte Map = NoMap;
        public BtmMode Mode;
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

        /// The round's first monster (in Infection there can be more: see MonsterCount).
        public BtmPlayerEntry Monster => InRound ? Find(MonsterId) is { Role: BtmRole.Monster } m ? m : FindRole(BtmRole.Monster) : null;
        public int MonstersInRound { get { int n = 0; foreach (var p in Players) if (p.Role == BtmRole.Monster) n++; return n; } }

        BtmPlayerEntry FindRole(BtmRole r)
        {
            foreach (var p in Players) if (p.Role == r) return p;
            return null;
        }

        public bool InRound => Phase == BtmPhase.HeadStart || Phase == BtmPhase.Hunt || Phase == BtmPhase.RoundOver;
        /// The lobby's vote and start countdown (30 s in all).
        public bool Voting => Phase == BtmPhase.VoteMap || Phase == BtmPhase.VoteMode || Phase == BtmPhase.Starting;
        /// Players with a part in this round (the monster(s) and survivors, eliminated or not).
        public int PlayersInRound { get { int n = 0; foreach (var p in Players) if (p.Role != BtmRole.None) n++; return n; } }
        public int SurvivorsTotal { get { int n = 0; foreach (var p in Players) if (p.Role == BtmRole.Survivor) n++; return n; } }
        public int SurvivorsAlive { get { int n = 0; foreach (var p in Players) if (p.AliveSurvivor) n++; return n; } }

        public int VotesFor(byte map) { int n = 0; foreach (var p in Players) if (p.MapVote == map) n++; return n; }
        public int ModeVotesFor(BtmMode mode) { int n = 0; foreach (var p in Players) if (p.ModeVote == (byte)mode) n++; return n; }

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
        // u8 version, u32 host, u32 seq, u16 round, u8 phase, f32 secondsLeft, u8 map, u8 mode, u32 monster,
        // u8 monsterType, u32 lastMonster, u8 winner, u8 reason, u8 playerCount, players..., u8 doorCount, (u8 state, u8 hp)...
        // player: u32 id, u8 flags (eliminated, roleLo, roleHi, heldHand, disguised, knockKind), u8 lostArms, u8 pref,
        //         u8 mapVote, u8 modeVote, u8 since, u8 monsterType, u8 hits, u8 spawn, u8 spawnGen,
        //         u16 knockedLeft (centiseconds), u32 heldBy
        public void Write(NetWriter w, float now)
        {
            w.U8(Version);
            w.U32(HostId); w.U32(Seq); w.U16(RoundId);
            w.U8((byte)Phase); w.F32(Math.Max(0f, PhaseEndsAt - now));
            w.U8(Map); w.U8((byte)Mode); w.U32(MonsterId); w.U8(MonsterType); w.U32(LastMonsterId);
            w.U8((byte)Winner); w.U8((byte)Reason);
            var players = Players;
            int n = Math.Min(players.Count, 64);
            w.U8((byte)n);
            for (int i = 0; i < n; i++)
            {
                var p = players[i];
                int flags = (p.Eliminated ? 1 : 0) | (((int)p.Role & 3) << 1) | ((p.HeldHand & 1) << 3) | (p.Disguised ? 16 : 0) | ((p.KnockKind & 1) << 5);
                w.U32(p.Id); w.U8((byte)flags); w.U8(p.LostArms); w.U8(p.MonsterPref); w.U8(p.MapVote); w.U8(p.ModeVote);
                w.U8(p.RoundsSince); w.U8(p.MonsterType); w.U8(p.Hits); w.U8(p.Spawn); w.U8(p.SpawnGen);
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
            Phase = (BtmPhase)Math.Min((int)r.U8(), (int)BtmPhase.Starting);
            PhaseEndsAt = now + Math.Min(r.F32(), 3600f);
            Map = r.U8(); Mode = (BtmMode)Math.Min((int)r.U8(), 2); MonsterId = r.U32(); MonsterType = r.U8(); LastMonsterId = r.U32();
            Winner = (BtmWinner)Math.Min((int)r.U8(), 2); Reason = (BtmEndReason)Math.Min((int)r.U8(), 4);
            int n = r.U8();
            var players = Players;
            players.Clear();
            for (int i = 0; i < n; i++)
            {
                var p = new BtmPlayerEntry { Id = r.U32() };
                int flags = r.U8();
                p.Eliminated = (flags & 1) != 0;
                p.Role = (BtmRole)Math.Min((flags >> 1) & 3, 2); p.HeldHand = (byte)((flags >> 3) & 1);
                p.Disguised = (flags & 16) != 0; p.KnockKind = (byte)((flags >> 5) & 1);
                p.LostArms = (byte)(r.U8() & 3); p.MonsterPref = r.U8(); p.MapVote = r.U8(); p.ModeVote = r.U8();
                p.RoundsSince = r.U8(); p.MonsterType = r.U8(); p.Hits = r.U8(); p.Spawn = r.U8(); p.SpawnGen = r.U8();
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
