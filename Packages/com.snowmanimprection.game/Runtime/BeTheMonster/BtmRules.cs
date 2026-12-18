// Snowman Imprection - Be the Monster: the rules (run by the round's host only)
// Pure C# on top of BtmRoundState, so the whole round life cycle can be tested outside Unity:
//   lobby -> countdown (enough players pressed PLAY) -> head start (monster held in its den) -> hunt
//   -> round over (all survivors caught, the timer ran out, or the monster left) -> back to the lobby.
// Every gameplay request from a headset (punch, grab, release, finisher, door button, door punch) comes
// here as a "claim" and is checked against the state first: the right role, the right phase, not already
// knocked down or held, cooldowns, and a position check done by the caller (BtmRound) from synced poses.
// BtmRound sends the resulting state and effects to everyone.

using System;
using System.Collections.Generic;

namespace SnowmanImprection.BeTheMonster
{
    [Serializable]
    public class BtmSettings
    {
        [UnityEngine.Tooltip("Players who must press PLAY before the countdown starts.")]
        public int minPlayers = 2;
        [UnityEngine.Tooltip("Editor only: with nobody else in the room you can start a round alone (you are the monster) to test.")]
        public bool allowSoloInEditor = true;
        public float countdownSeconds = 10f;
        [UnityEngine.Tooltip("Seconds the monster is held in its den while the survivors run and hide.")]
        public float headStartSeconds = 15f;
        [UnityEngine.Tooltip("Length of the hunt. Survivors win if anyone is still standing when it ends.")]
        public float roundSeconds = 240f;
        [UnityEngine.Tooltip("Seconds the result is shown before everyone goes back to the lobby.")]
        public float roundOverSeconds = 8f;
        [UnityEngine.Tooltip("Punches it takes to eliminate a survivor.")]
        public int maxHits = 3;
        [UnityEngine.Tooltip("Seconds a punched survivor is down (can't move, can't be punched again).")]
        public float knockdownSeconds = 2.5f;
        [UnityEngine.Tooltip("The monster has to let go of a grabbed survivor after this many seconds.")]
        public float maxHoldSeconds = 10f;
        [UnityEngine.Tooltip("Door health: each monster punch takes 1-3 depending on how hard it is.")]
        public byte doorHealth = 12;
        public float doorToggleCooldown = 1.2f;
        [UnityEngine.Tooltip("Seconds between two counted punches on the same door.")]
        public float doorHitCooldown = 0.3f;
    }

    public class BtmRules
    {
        public readonly BtmRoundState S;
        public readonly BtmSettings Cfg;
        /// Monsters in the roster / maps in the scene (for checking preferences and votes).
        public int MonsterCount = 1, MapCount = 1;
        public byte DefaultMonster;
        /// True in the Unity editor (allowSoloInEditor).
        public bool IsEditor;
        /// Public player id for a network id (keeps "rounds since monster" if someone reconnects). May be null.
        public Func<uint, string> PidOf;

        readonly Random rng;
        readonly Dictionary<string, byte> sinceByPid = new();
        float[] nextDoorToggle = Array.Empty<float>(), nextDoorHit = Array.Empty<float>();

        public BtmRules(BtmRoundState state, BtmSettings cfg, int seed)
        {
            S = state; Cfg = cfg ?? new BtmSettings(); rng = new Random(seed);
        }

        public int MinPlayersNow(int present) =>
            IsEditor && Cfg.allowSoloInEditor && present <= 1 ? 1 : Math.Max(1, Cfg.minPlayers);

        // ================================================================== tick
        /// Advances timers and checks wins. present = every player id in the room right now (yourself too).
        /// Returns true if the state changed. Releases forced by the hold timer are added to `released`.
        public bool Tick(float now, IReadOnlyList<uint> present, List<uint> released = null)
        {
            bool changed = SyncPlayers(present);
            int min = MinPlayersNow(present.Count);
            switch (S.Phase)
            {
                case BtmPhase.Waiting:
                    if (S.ReadyCount >= min) { SetPhase(BtmPhase.Countdown, now + Cfg.countdownSeconds); changed = true; }
                    break;
                case BtmPhase.Countdown:
                    if (S.ReadyCount < min) { SetPhase(BtmPhase.Waiting, 0f); changed = true; }
                    else if (now >= S.PhaseEndsAt) { StartRound(now, min); changed = true; }
                    break;
                case BtmPhase.HeadStart:
                    if (CheckEnd(now, false)) { changed = true; break; }
                    if (now >= S.PhaseEndsAt) { SetPhase(BtmPhase.Hunt, now + Cfg.roundSeconds); changed = true; }
                    break;
                case BtmPhase.Hunt:
                    foreach (var p in S.Players)
                        if (p.HeldBy != 0 && now >= p.HeldUntil) { p.HeldBy = 0; released?.Add(p.Id); changed = true; }
                    if (CheckEnd(now, true)) changed = true;
                    break;
                case BtmPhase.RoundOver:
                    if (now >= S.PhaseEndsAt) { BackToLobby(now, min); changed = true; }
                    break;
            }
            if (changed) S.Seq++;
            return changed;
        }

        bool SyncPlayers(IReadOnlyList<uint> present)
        {
            bool changed = false;
            for (int i = S.Players.Count - 1; i >= 0; i--)
            {
                var p = S.Players[i];
                bool here = false;
                foreach (var id in present) if (id == p.Id) { here = true; break; }
                if (here) continue;
                Remember(p);
                S.Players.RemoveAt(i);
                foreach (var q in S.Players) if (q.HeldBy == p.Id) q.HeldBy = 0; // its monster left: let go
                changed = true;
            }
            foreach (var id in present)
            {
                if (S.Find(id) != null) continue;
                var e = new BtmPlayerEntry { Id = id, MonsterPref = DefaultMonster };
                var pid = PidOf?.Invoke(id);
                if (!string.IsNullOrEmpty(pid) && sinceByPid.TryGetValue(pid, out var since)) e.RoundsSince = since;
                S.Players.Add(e);
                changed = true;
            }
            if (changed) S.Players.Sort((a, b) => a.Id.CompareTo(b.Id));
            return changed;
        }

        void Remember(BtmPlayerEntry p)
        {
            var pid = PidOf?.Invoke(p.Id);
            if (!string.IsNullOrEmpty(pid)) sinceByPid[pid] = p.RoundsSince;
        }

        void SetPhase(BtmPhase phase, float endsAt) { S.Phase = phase; S.PhaseEndsAt = endsAt; }

        bool CheckEnd(float now, bool hunting)
        {
            var monster = S.Find(S.MonsterId);
            if (monster == null || monster.Role != BtmRole.Monster) { EndRound(now, BtmWinner.Survivors, BtmEndReason.MonsterLeft); return true; }
            int total = S.SurvivorsTotal;
            bool solo = total == 0 && S.Players.Count <= 1;
            if (!solo && S.SurvivorsAlive == 0)
            {
                // every survivor was caught (or the last ones left the room): the monster wins
                EndRound(now, BtmWinner.Monster, AnyEliminated() ? BtmEndReason.AllCaught : BtmEndReason.SurvivorsLeft);
                return true;
            }
            if (hunting && now >= S.PhaseEndsAt) { EndRound(now, BtmWinner.Survivors, BtmEndReason.TimeUp); return true; }
            return false;
        }

        bool AnyEliminated() { foreach (var p in S.Players) if (p.Role == BtmRole.Survivor && p.Eliminated) return true; return false; }

        void EndRound(float now, BtmWinner winner, BtmEndReason reason)
        {
            S.Winner = winner; S.Reason = reason;
            foreach (var p in S.Players) { p.HeldBy = 0; p.KnockedUntil = 0f; }
            SetPhase(BtmPhase.RoundOver, now + Cfg.roundOverSeconds);
        }

        void StartRound(float now, int min)
        {
            var candidates = new List<(uint id, byte roundsSince)>();
            foreach (var p in S.Players) if (p.Ready) candidates.Add((p.Id, p.RoundsSince));
            if (candidates.Count < min) { SetPhase(BtmPhase.Waiting, 0f); return; }

            S.Map = PickMap();
            int pick = MonsterLottery.Pick(candidates, S.LastMonsterId, rng.NextDouble());
            uint monsterId = candidates[pick].id;
            S.MonsterId = monsterId;
            S.LastMonsterId = monsterId;
            S.RoundId++;
            S.Winner = BtmWinner.None; S.Reason = BtmEndReason.None;

            // survivors are spread over the spawn points in a random order
            var order = new List<byte>();
            for (int i = 0; i < candidates.Count; i++) order.Add((byte)i);
            for (int i = order.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            int next = 0;
            foreach (var p in S.Players)
            {
                p.Hits = 0; p.Eliminated = false; p.HeldBy = 0; p.KnockedUntil = 0f; p.Spawn = 0;
                if (!p.Ready) { p.Role = BtmRole.None; continue; }
                bool isMonster = p.Id == monsterId;
                p.Role = isMonster ? BtmRole.Monster : BtmRole.Survivor;
                p.RoundsSince = MonsterLottery.Advance(p.RoundsSince, isMonster);
                if (!isMonster) p.Spawn = order[next++ % order.Count];
                if (isMonster) S.MonsterType = p.MonsterPref < MonsterCount ? p.MonsterPref : DefaultMonster;
                Remember(p);
            }
            ResetDoors();
            SetPhase(BtmPhase.HeadStart, now + Cfg.headStartSeconds);
        }

        byte PickMap()
        {
            int maps = Math.Max(1, MapCount);
            var votes = new int[maps];
            foreach (var p in S.Players) if (p.Ready && p.MapVote < maps) votes[p.MapVote]++;
            int best = 0;
            foreach (var v in votes) best = Math.Max(best, v);
            var tied = new List<byte>();
            for (int i = 0; i < maps; i++) if (votes[i] == best) tied.Add((byte)i);
            return tied[rng.Next(tied.Count)]; // no votes at all = every map is tied = a random map
        }

        void BackToLobby(float now, int min)
        {
            foreach (var p in S.Players)
            {
                p.Role = BtmRole.None; p.Hits = 0; p.Eliminated = false; p.HeldBy = 0; p.KnockedUntil = 0f;
            }
            S.MonsterId = 0;
            S.Map = BtmRoundState.NoMap;
            ResetDoors();
            if (S.ReadyCount >= min) SetPhase(BtmPhase.Countdown, now + Cfg.countdownSeconds);
            else SetPhase(BtmPhase.Waiting, 0f);
        }

        public void SetDoorCount(int count)
        {
            if (S.Doors.Length == count && nextDoorToggle.Length == count) return;
            S.EnsureDoors(count);
            nextDoorToggle = new float[count];
            nextDoorHit = new float[count];
            ResetDoors();
        }

        void EnsureCooldowns()
        {
            if (nextDoorToggle.Length != S.Doors.Length) nextDoorToggle = new float[S.Doors.Length];
            if (nextDoorHit.Length != S.Doors.Length) nextDoorHit = new float[S.Doors.Length];
        }

        void ResetDoors()
        {
            for (int i = 0; i < S.Doors.Length; i++) { S.Doors[i] = DoorState.Open; S.DoorHp[i] = Cfg.doorHealth; }
        }

        // ================================================================== claims from headsets

        /// A player changed their PLAY / monster / map choice.
        public bool Prefs(uint from, bool ready, byte monsterPref, byte mapVote)
        {
            var p = S.Find(from);
            if (p == null) return false;
            if (monsterPref >= MonsterCount) monsterPref = DefaultMonster;
            if (mapVote >= MapCount) mapVote = BtmRoundState.NoMap;
            if (p.Ready == ready && p.MonsterPref == monsterPref && p.MapVote == mapVote) return false;
            p.Ready = ready; p.MonsterPref = monsterPref; p.MapVote = mapVote;
            S.Seq++;
            return true;
        }

        public bool IsActiveMonster(uint id)
        {
            var m = S.Find(id);
            return m != null && m.Role == BtmRole.Monster && S.Phase == BtmPhase.Hunt;
        }

        /// The monster punched a survivor. poseOk = the positions the host sees agree with it.
        /// Returns the victim's entry (check Eliminated) or null if the punch doesn't count.
        public BtmPlayerEntry Punch(uint from, uint victimId, float now, bool poseOk)
        {
            if (!poseOk || !IsActiveMonster(from)) return null;
            var v = S.Find(victimId);
            if (v == null || !v.AliveSurvivor || v.HeldBy != 0 || now < v.KnockedUntil) return null;
            v.Hits++;
            if (v.Hits >= Cfg.maxHits) Eliminate(v);
            else v.KnockedUntil = now + Cfg.knockdownSeconds;
            S.Seq++;
            return v;
        }

        /// The monster grabbed a survivor with one hand (0 left, 1 right).
        public BtmPlayerEntry Grab(uint from, uint victimId, byte hand, float now, bool poseOk)
        {
            if (!poseOk || !IsActiveMonster(from) || HeldBy(from) != null) return null;
            var v = S.Find(victimId);
            if (v == null || !v.AliveSurvivor || v.HeldBy != 0) return null;
            v.HeldBy = from; v.HeldHand = (byte)(hand & 1); v.HeldUntil = now + Cfg.maxHoldSeconds;
            v.KnockedUntil = 0f;
            S.Seq++;
            return v;
        }

        /// The survivor this monster is holding, or null.
        public BtmPlayerEntry HeldBy(uint monster)
        {
            if (monster == 0) return null;
            foreach (var p in S.Players) if (p.HeldBy == monster) return p;
            return null;
        }

        /// The monster let go. Returns the survivor it was holding (or null).
        public BtmPlayerEntry Release(uint from)
        {
            var v = HeldBy(from);
            if (v == null) return null;
            v.HeldBy = 0;
            S.Seq++;
            return v;
        }

        /// A finisher on the held survivor (limb, head or full body). Returns the eliminated survivor or null.
        public BtmPlayerEntry Execute(uint from, ElimStyle style)
        {
            if (style == ElimStyle.Punch || !IsActiveMonster(from)) return null;
            var v = HeldBy(from);
            if (v == null || !v.AliveSurvivor) return null;
            Eliminate(v);
            S.Seq++;
            return v;
        }

        void Eliminate(BtmPlayerEntry v)
        {
            v.Eliminated = true; v.HeldBy = 0; v.KnockedUntil = 0f;
            if (v.Hits < Cfg.maxHits) v.Hits = (byte)Cfg.maxHits;
        }

        /// A door button was pressed. Survivors can use them during a round; anyone in the lobby phases
        /// (to try them out). The monster can't: it has to break the doors. Returns true if the door moved.
        public bool DoorToggle(uint from, int door, float now)
        {
            if (door < 0 || door >= S.Doors.Length || S.Doors[door] == DoorState.Destroyed) return false;
            EnsureCooldowns();
            if (now < nextDoorToggle[door]) return false;
            var p = S.Find(from);
            if (p == null) return false;
            if (S.InRound && !(p.AliveSurvivor && p.HeldBy == 0)) return false;
            S.Doors[door] = S.Doors[door] == DoorState.Open ? DoorState.Closed : DoorState.Open;
            nextDoorToggle[door] = now + Cfg.doorToggleCooldown;
            S.Seq++;
            return true;
        }

        /// The monster punched a closed door. strength 1..3. Returns 0 = didn't count, 1 = dented, 2 = destroyed.
        public int DoorHit(uint from, int door, int strength, float now, bool poseOk)
        {
            if (!poseOk || !IsActiveMonster(from)) return 0;
            if (door < 0 || door >= S.Doors.Length || S.Doors[door] != DoorState.Closed) return 0;
            EnsureCooldowns();
            if (now < nextDoorHit[door]) return 0;
            nextDoorHit[door] = now + Cfg.doorHitCooldown;
            strength = Math.Max(1, Math.Min(3, strength));
            int hp = Math.Max(0, S.DoorHp[door] - strength);
            S.DoorHp[door] = (byte)hp;
            if (hp == 0) S.Doors[door] = DoorState.Destroyed;
            S.Seq++;
            return hp == 0 ? 2 : 1;
        }

        /// This headset just became the host: carry on from the last state it got (ids and cooldowns are local).
        public void TakeOver(uint localId, float now)
        {
            S.HostId = localId;
            S.Seq += 1000; // newer than anything the old host sent
            nextDoorToggle = new float[S.Doors.Length];
            nextDoorHit = new float[S.Doors.Length];
            foreach (var p in S.Players) if (p.HeldBy != 0) p.HeldUntil = now + Cfg.maxHoldSeconds * 0.5f;
        }
    }
}
