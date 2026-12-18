// Snowman Imprection - Be the Monster: the rules (run by the round's host only)
// Pure C# on top of BtmRoundState, so the whole round life cycle can be tested outside Unity:
//   lobby (fewer than 2 players) -> 2+ players: 10 s map vote -> 10 s game mode vote -> 10 s to start
//   -> head start -> hunt -> round over (all survivors caught, the timer ran out, or every monster left)
//   -> back to the lobby (and straight into the next vote while there are still 2+ players).
// Game modes: Regular (monster starts in its den), Shapeshifter (starts among the survivors disguised as a
// snowman, switches with the flashlight button, can't attack while disguised), Infection (whoever it kills
// becomes a monster too).
// Every gameplay request from a headset (punch, grab, release, finisher, ability, web hit, shapeshift, door
// button, door punch) comes here as a "claim" and is checked against the state first: the right role, the
// right phase, not already knocked down or held, cooldowns, and a position check done by the caller
// (BtmRound) from synced poses. BtmRound sends the resulting state and effects to everyone.

using System;
using System.Collections.Generic;

namespace SnowmanImprection.BeTheMonster
{
    [Serializable]
    public class BtmSettings
    {
        [UnityEngine.Tooltip("Players needed in the lobby before the vote (and the 30 s start countdown) begins.")]
        public int minPlayers = 2;
        [UnityEngine.Tooltip("Editor only: with nobody else in the room you can start a round alone (you are the monster) to test.")]
        public bool allowSoloInEditor = true;
        [UnityEngine.Tooltip("Map vote, then game mode vote, then the last seconds before the round (30 s in all).")]
        public float mapVoteSeconds = 10f, modeVoteSeconds = 10f, startingSeconds = 10f;
        [UnityEngine.Tooltip("Seconds the monster is held in its den while the survivors run and hide.")]
        public float headStartSeconds = 15f;
        [UnityEngine.Tooltip("Length of the hunt with a big group (Big Round Players or more). Survivors win if anyone is still standing when it ends.")]
        public float roundSeconds = 240f;
        [UnityEngine.Tooltip("Length of the hunt with fewer than Big Round Players players.")]
        public float smallRoundSeconds = 120f;
        public int bigRoundPlayers = 5;
        [UnityEngine.Tooltip("A survivor with both arms torn off grows them back after this many seconds.")]
        public float armRegrowSeconds = 20f;

        /// How long the hunt lasts for this many players in the round: under 5, 2 minutes; 5 or more, 4 minutes.
        public float HuntSeconds(int players) => players >= bigRoundPlayers ? roundSeconds : smallRoundSeconds;
        [UnityEngine.Tooltip("Seconds the result is shown before everyone goes back to the lobby.")]
        public float roundOverSeconds = 8f;
        [UnityEngine.Tooltip("Hearts a survivor has: each punch or web hit takes one.")]
        public int maxHits = 3;
        [UnityEngine.Tooltip("Seconds a punched survivor is down (can't move, can't be punched again).")]
        public float knockdownSeconds = 2.5f;
        [UnityEngine.Tooltip("Seconds a survivor hit by a web lies ragdolled.")]
        public float webKnockSeconds = 3f;
        [UnityEngine.Tooltip("The monster has to let go of a grabbed survivor after this many seconds.")]
        public float maxHoldSeconds = 10f;
        [UnityEngine.Tooltip("Ability cooldowns (seconds): Hoarclaw's frost patch, Broodpincer's web shot.")]
        public float frostCooldown = 18f, webCooldown = 7f;
        [UnityEngine.Tooltip("Seconds a web shot can still hit someone after it's fired.")]
        public float webFlightSeconds = 1.5f;
        [UnityEngine.Tooltip("Shapeshifter: seconds between two switches.")]
        public float shiftCooldown = 2f;
        [UnityEngine.Tooltip("Infection: seconds a new monster is down before it hunts.")]
        public float infectSeconds = 3f;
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
        /// The ability a monster (roster index) has. Null = none.
        public Func<byte, BtmAbility> AbilityOf;

        public const int ModeCount = 3;

        readonly Random rng;
        readonly Dictionary<string, byte> sinceByPid = new();
        readonly Dictionary<uint, float> nextAbility = new(), nextShift = new(), webFiredAt = new(), armlessSince = new();
        readonly HashSet<uint> webHit = new();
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
            bool enough = S.Players.Count >= min;
            switch (S.Phase)
            {
                case BtmPhase.Waiting:
                    if (enough) { OpenVote(now); changed = true; }
                    break;
                case BtmPhase.VoteMap:
                case BtmPhase.VoteMode:
                case BtmPhase.Starting:
                    if (!enough) { SetPhase(BtmPhase.Waiting, 0f); changed = true; break; }
                    if (now < S.PhaseEndsAt) break;
                    changed = true;
                    if (S.Phase == BtmPhase.VoteMap) { S.Map = PickMap(); SetPhase(BtmPhase.VoteMode, now + Cfg.modeVoteSeconds); }
                    else if (S.Phase == BtmPhase.VoteMode) { S.Mode = PickMode(); SetPhase(BtmPhase.Starting, now + Cfg.startingSeconds); }
                    else StartRound(now, min);
                    break;
                case BtmPhase.HeadStart:
                    if (CheckEnd(now, false)) { changed = true; break; }
                    if (now >= S.PhaseEndsAt) { SetPhase(BtmPhase.Hunt, now + Cfg.HuntSeconds(S.PlayersInRound)); changed = true; }
                    break;
                case BtmPhase.Hunt:
                    foreach (var p in S.Players)
                        if (p.HeldBy != 0 && now >= p.HeldUntil) { p.HeldBy = 0; released?.Add(p.Id); changed = true; }
                    if (RegrowArms(now)) changed = true;
                    if (CheckEnd(now, true)) changed = true;
                    break;
                case BtmPhase.RoundOver:
                    if (now >= S.PhaseEndsAt) { BackToLobby(now, min); changed = true; }
                    break;
            }
            if (changed) S.Seq++;
            return changed;
        }

        /// Both arms gone for armRegrowSeconds: they grow back.
        bool RegrowArms(float now)
        {
            bool changed = false;
            foreach (var p in S.Players)
            {
                if (!p.AliveSurvivor || !p.Armless) { armlessSince.Remove(p.Id); continue; }
                if (!armlessSince.TryGetValue(p.Id, out var since)) { armlessSince[p.Id] = now; continue; }
                if (now - since < Cfg.armRegrowSeconds) continue;
                p.LostArms = 0;
                armlessSince.Remove(p.Id);
                changed = true;
            }
            return changed;
        }

        void OpenVote(float now)
        {
            foreach (var p in S.Players) { p.MapVote = 255; p.ModeVote = 255; }
            S.Map = BtmRoundState.NoMap;
            SetPhase(BtmPhase.VoteMap, now + Cfg.mapVoteSeconds);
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
            if (S.MonstersInRound == 0) { EndRound(now, BtmWinner.Survivors, BtmEndReason.MonsterLeft); return true; }
            int inRound = 0;
            foreach (var p in S.Players) if (p.InRound) inRound++;
            bool solo = inRound <= 1;
            if (!solo && S.SurvivorsAlive == 0)
            {
                // every survivor was caught (or the last ones left the room): the monster wins
                EndRound(now, BtmWinner.Monster, AnyCaught() ? BtmEndReason.AllCaught : BtmEndReason.SurvivorsLeft);
                return true;
            }
            if (hunting && now >= S.PhaseEndsAt) { EndRound(now, BtmWinner.Survivors, BtmEndReason.TimeUp); return true; }
            return false;
        }

        bool AnyCaught()
        {
            foreach (var p in S.Players) if ((p.Role == BtmRole.Survivor && p.Eliminated) || (p.Role == BtmRole.Monster && p.Id != S.MonsterId)) return true;
            return false;
        }

        void EndRound(float now, BtmWinner winner, BtmEndReason reason)
        {
            S.Winner = winner; S.Reason = reason;
            foreach (var p in S.Players) { p.HeldBy = 0; p.KnockedUntil = 0f; p.Disguised = false; }
            SetPhase(BtmPhase.RoundOver, now + Cfg.roundOverSeconds);
        }

        void StartRound(float now, int min)
        {
            var candidates = new List<(uint id, byte roundsSince)>();
            foreach (var p in S.Players) candidates.Add((p.Id, p.RoundsSince));
            if (candidates.Count < min) { SetPhase(BtmPhase.Waiting, 0f); return; }

            if (S.Map == BtmRoundState.NoMap) S.Map = PickMap();
            int pick = MonsterLottery.Pick(candidates, S.LastMonsterId, rng.NextDouble());
            uint monsterId = candidates[pick].id;
            S.MonsterId = monsterId;
            S.LastMonsterId = monsterId;
            S.RoundId++;
            S.Winner = BtmWinner.None; S.Reason = BtmEndReason.None;
            nextAbility.Clear(); nextShift.Clear(); webFiredAt.Clear(); webHit.Clear(); armlessSince.Clear();

            // survivors are spread over the spawn points in a random order (a shapeshifter takes one too)
            var order = new List<byte>();
            for (int i = 0; i < candidates.Count; i++) order.Add((byte)i);
            for (int i = order.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            int next = 0;
            foreach (var p in S.Players)
            {
                ResetPlayer(p);
                bool isMonster = p.Id == monsterId;
                p.Role = isMonster ? BtmRole.Monster : BtmRole.Survivor;
                p.RoundsSince = MonsterLottery.Advance(p.RoundsSince, isMonster);
                if (!isMonster || S.Mode == BtmMode.Shapeshifter) p.Spawn = order[next++ % order.Count];
                if (isMonster)
                {
                    p.MonsterType = p.MonsterPref < MonsterCount ? p.MonsterPref : DefaultMonster;
                    S.MonsterType = p.MonsterType;
                    p.Disguised = S.Mode == BtmMode.Shapeshifter;
                }
                Remember(p);
            }
            ResetDoors();
            SetPhase(BtmPhase.HeadStart, now + Cfg.headStartSeconds);
        }

        static void ResetPlayer(BtmPlayerEntry p)
        {
            p.Role = BtmRole.None; p.Hits = 0; p.Eliminated = false; p.HeldBy = 0; p.KnockedUntil = 0f; p.KnockKind = 0;
            p.LostArms = 0; p.Disguised = false; p.Spawn = 0;
        }

        byte PickMap()
        {
            int maps = Math.Max(1, MapCount);
            var votes = new int[maps];
            foreach (var p in S.Players) if (p.MapVote < maps) votes[p.MapVote]++;
            return PickMost(votes);
        }

        BtmMode PickMode()
        {
            var votes = new int[ModeCount];
            foreach (var p in S.Players) if (p.ModeVote < ModeCount) votes[p.ModeVote]++;
            bool any = false;
            foreach (var v in votes) any |= v > 0;
            return any ? (BtmMode)PickMost(votes) : BtmMode.Regular; // nobody voted: a normal round
        }

        byte PickMost(int[] votes)
        {
            int best = 0;
            foreach (var v in votes) best = Math.Max(best, v);
            var tied = new List<byte>();
            for (int i = 0; i < votes.Length; i++) if (votes[i] == best) tied.Add((byte)i);
            return tied[rng.Next(tied.Count)]; // ties (and no votes at all) are decided at random
        }

        void BackToLobby(float now, int min)
        {
            foreach (var p in S.Players) ResetPlayer(p);
            S.MonsterId = 0;
            S.Map = BtmRoundState.NoMap;
            ResetDoors();
            if (S.Players.Count >= min) OpenVote(now);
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

        /// A player's monster choice and votes. A map vote only counts during the map vote, a mode vote during the
        /// mode vote (255 = no vote).
        public bool Prefs(uint from, byte monsterPref, byte mapVote, byte modeVote)
        {
            var p = S.Find(from);
            if (p == null) return false;
            if (monsterPref >= MonsterCount) monsterPref = DefaultMonster;
            if (mapVote >= MapCount) mapVote = BtmRoundState.NoMap;
            if (modeVote >= ModeCount) modeVote = 255;
            bool changed = p.MonsterPref != monsterPref;
            p.MonsterPref = monsterPref;
            if (S.Phase == BtmPhase.VoteMap && p.MapVote != mapVote) { p.MapVote = mapVote; changed = true; }
            if (S.Phase == BtmPhase.VoteMode && p.ModeVote != modeVote) { p.ModeVote = modeVote; changed = true; }
            if (changed) S.Seq++;
            return changed;
        }

        bool CanAttack(uint id, float now)
        {
            var m = S.Find(id);
            return m != null && m.Role == BtmRole.Monster && S.Phase == BtmPhase.Hunt && !m.Disguised && now >= m.KnockedUntil;
        }

        /// The monster punched a survivor. poseOk = the positions the host sees agree with it.
        /// Returns the victim's entry (check Eliminated / Role) or null if the punch doesn't count.
        public BtmPlayerEntry Punch(uint from, uint victimId, float now, bool poseOk)
        {
            if (!poseOk || !CanAttack(from, now)) return null;
            var v = S.Find(victimId);
            if (v == null || !v.AliveSurvivor || v.HeldBy != 0 || now < v.KnockedUntil) return null;
            Hurt(v, now, Cfg.knockdownSeconds, 0, from);
            S.Seq++;
            return v;
        }

        /// One heart off; knocked down for `knock` seconds, or eliminated on the last heart.
        void Hurt(BtmPlayerEntry v, float now, float knock, byte kind, uint by)
        {
            v.Hits++;
            if (v.Hits >= Cfg.maxHits) Eliminate(v, now, by);
            else { v.KnockedUntil = now + knock; v.KnockKind = kind; }
        }

        /// The monster grabbed a survivor with one hand (0 left, 1 right).
        public BtmPlayerEntry Grab(uint from, uint victimId, byte hand, float now, bool poseOk)
        {
            if (!poseOk || !CanAttack(from, now) || HeldBy(from) != null) return null;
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

        /// A finisher on the held survivor. Limb tears off an arm (the one on `arm`'s side, else the other): the
        /// survivor lives on without it; with both arms gone they can't move. Head and Body eliminate.
        /// Returns the survivor (check Eliminated / LostArms) or null.
        public BtmPlayerEntry Execute(uint from, ElimStyle style, float now, bool leftArm = true)
        {
            if (style == ElimStyle.Punch || !CanAttack(from, now)) return null;
            var v = HeldBy(from);
            if (v == null || !v.AliveSurvivor) return null;
            if (style == ElimStyle.Limb && !v.Armless)
            {
                byte bit = (byte)(leftArm ? 1 : 2);
                if ((v.LostArms & bit) != 0) bit = (byte)(3 - bit);
                v.LostArms |= bit;
                v.HeldBy = 0;
                v.KnockedUntil = now + Cfg.knockdownSeconds * 0.6f; v.KnockKind = 0;
            }
            else Eliminate(v, now, from);
            S.Seq++;
            return v;
        }

        void Eliminate(BtmPlayerEntry v, float now, uint by)
        {
            v.HeldBy = 0;
            if (S.Mode == BtmMode.Infection && S.Phase == BtmPhase.Hunt)
            {   // the victim gets up as a monster (its own choice of monster), back at a monster spawn
                var killer = S.Find(by);
                v.Role = BtmRole.Monster;
                v.MonsterType = v.MonsterPref < MonsterCount ? v.MonsterPref : killer != null ? killer.MonsterType : DefaultMonster;
                v.Hits = 0; v.LostArms = 0; v.Eliminated = false; v.Disguised = false;
                v.KnockedUntil = now + Cfg.infectSeconds; v.KnockKind = 0;
                v.SpawnGen++;
                return;
            }
            v.Eliminated = true; v.KnockedUntil = 0f;
            if (v.Hits < Cfg.maxHits) v.Hits = (byte)Cfg.maxHits;
        }

        // ------------------------------------------------------------------ abilities
        /// The monster used its ability. Returns which one (None = not allowed now: wrong monster, cooldown,
        /// disguised, not the hunt).
        public BtmAbility UseAbility(uint from, float now)
        {
            if (!CanAttack(from, now)) return BtmAbility.None;
            var m = S.Find(from);
            var ability = AbilityOf?.Invoke(m.MonsterType) ?? BtmAbility.None;
            if (ability == BtmAbility.None) return BtmAbility.None;
            if (nextAbility.TryGetValue(from, out var t) && now < t) return BtmAbility.None;
            nextAbility[from] = now + (ability == BtmAbility.WebShot ? Cfg.webCooldown : Cfg.frostCooldown);
            if (ability == BtmAbility.WebShot) { webFiredAt[from] = now; webHit.Clear(); }
            return ability;
        }

        /// Seconds until this monster's ability is ready again (0 = ready).
        public float AbilityCooldown(uint from, float now) => nextAbility.TryGetValue(from, out var t) ? Math.Max(0f, t - now) : 0f;

        /// A web from `from`'s last shot hit a survivor: one heart and a ragdoll fall. Once per survivor per shot.
        public BtmPlayerEntry WebHit(uint from, uint victimId, float now, bool poseOk)
        {
            if (!poseOk || !CanAttack(from, now)) return null;
            if (!webFiredAt.TryGetValue(from, out var at) || now - at > Cfg.webFlightSeconds) return null;
            var v = S.Find(victimId);
            if (v == null || !v.AliveSurvivor || v.HeldBy != 0 || now < v.KnockedUntil) return null;
            if (!webHit.Add(victimId)) return null;
            Hurt(v, now, Cfg.webKnockSeconds, 1, from);
            S.Seq++;
            return v;
        }

        /// Shapeshifter: switch between monster and snowman. Returns true if it switched.
        public bool Shift(uint from, float now)
        {
            if (S.Mode != BtmMode.Shapeshifter) return false;
            if (S.Phase != BtmPhase.Hunt && S.Phase != BtmPhase.HeadStart) return false;
            var m = S.Find(from);
            if (m == null || m.Role != BtmRole.Monster) return false;
            if (nextShift.TryGetValue(from, out var t) && now < t) return false;
            nextShift[from] = now + Cfg.shiftCooldown;
            m.Disguised = !m.Disguised;
            if (m.Disguised) foreach (var p in S.Players) if (p.HeldBy == from) p.HeldBy = 0;
            S.Seq++;
            return true;
        }

        // ------------------------------------------------------------------ doors
        /// A door button was pressed. Survivors (and a disguised shapeshifter) can use them during a round;
        /// anyone in the lobby phases (to try them out). A monster can't: it has to break the doors.
        public bool DoorToggle(uint from, int door, float now)
        {
            if (door < 0 || door >= S.Doors.Length || S.Doors[door] == DoorState.Destroyed) return false;
            EnsureCooldowns();
            if (now < nextDoorToggle[door]) return false;
            var p = S.Find(from);
            if (p == null) return false;
            if (S.InRound && !((p.AliveSurvivor && p.HeldBy == 0 && !p.Armless) || (p.Role == BtmRole.Monster && p.Disguised))) return false;
            S.Doors[door] = S.Doors[door] == DoorState.Open ? DoorState.Closed : DoorState.Open;
            nextDoorToggle[door] = now + Cfg.doorToggleCooldown;
            S.Seq++;
            return true;
        }

        /// The monster punched a closed door. strength 1..3. Returns 0 = didn't count, 1 = dented, 2 = destroyed.
        public int DoorHit(uint from, int door, int strength, float now, bool poseOk)
        {
            if (!poseOk || !CanAttack(from, now)) return 0;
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
