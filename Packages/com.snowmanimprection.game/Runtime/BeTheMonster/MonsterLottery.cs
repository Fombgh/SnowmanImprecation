// Snowman Imprection - Be the Monster: who becomes the monster
// Weighted random pick, run only by the round's host (BtmRound), so every headset gets the same answer.
// Every player has a "rounds since I was the monster" counter (kept per player for the whole session and
// sent to everyone in the round state, so it survives the host leaving):
//   * just were the monster (0 rounds)  -> left out of the draw whenever anyone else can be picked
//   * 1 round ago   -> weight 2.25
//   * 2 rounds ago  -> weight 3.5      (+1.25 per round you weren't picked)
//   * 6+ rounds ago -> weight 8.5 (cap)
//   * never been the monster -> weight 8.5 (the same as the longest wait)
// So the longer you wait, the likelier you are, nobody is picked twice in a row while someone else is
// there, and it's still random. Pure C# (no Unity calls) so it can be tested outside Unity.

using System;
using System.Collections.Generic;

namespace SnowmanImprection.BeTheMonster
{
    public static class MonsterLottery
    {
        /// "Never been the monster" (the counter's value until the first time you are picked).
        public const byte Never = 255;
        public const float BaseWeight = 1f;
        public const float PerRoundWeight = 1.25f;
        public const float MaxWeight = 8.5f;
        /// Used only when the last monster is the only one who can play.
        public const float JustWasWeight = 0.25f;

        /// The chance weight for a player who was last the monster `roundsSince` rounds ago.
        public static float WeightFor(byte roundsSince)
        {
            if (roundsSince == Never) return MaxWeight;
            if (roundsSince == 0) return JustWasWeight;
            return Math.Min(MaxWeight, BaseWeight + PerRoundWeight * roundsSince);
        }

        /// Picks the monster. candidates = (player id, rounds since they were the monster). lastMonster = last
        /// round's monster (0 = none): left out when anyone else can play. rnd = a number in [0, 1).
        /// Returns the index into candidates, or -1 if there are none.
        public static int Pick(IReadOnlyList<(uint id, byte roundsSince)> candidates, uint lastMonster, double rnd)
        {
            if (candidates == null || candidates.Count == 0) return -1;
            if (candidates.Count == 1) return 0;
            bool excludeLast = false;
            foreach (var c in candidates) if (c.id != lastMonster) { excludeLast = lastMonster != 0; break; }

            double total = 0;
            for (int i = 0; i < candidates.Count; i++) total += Eligible(candidates[i], lastMonster, excludeLast);
            if (total <= 0) return 0;
            double x = Math.Max(0, Math.Min(0.999999999, rnd)) * total;
            for (int i = 0; i < candidates.Count; i++)
            {
                double w = Eligible(candidates[i], lastMonster, excludeLast);
                if (w <= 0) continue;
                if (x < w) return i;
                x -= w;
            }
            for (int i = candidates.Count - 1; i >= 0; i--) if (Eligible(candidates[i], lastMonster, excludeLast) > 0) return i;
            return 0;
        }

        static double Eligible((uint id, byte roundsSince) c, uint lastMonster, bool excludeLast) =>
            excludeLast && c.id == lastMonster ? 0 : WeightFor(c.roundsSince);

        /// After a round starts: the monster's counter goes to 0, everyone else who played goes up by one.
        /// "Never" stays "never" until you are picked, so new players keep the top weight.
        public static byte Advance(byte roundsSince, bool wasPicked)
        {
            if (wasPicked) return 0;
            if (roundsSince == Never) return Never;
            return roundsSince >= 254 ? (byte)254 : (byte)(roundsSince + 1);
        }

        /// The chance (0..1) each candidate has, for the lobby screen and tests.
        public static double[] Chances(IReadOnlyList<(uint id, byte roundsSince)> candidates, uint lastMonster)
        {
            var result = new double[candidates?.Count ?? 0];
            if (result.Length == 0) return result;
            if (result.Length == 1) { result[0] = 1; return result; }
            bool excludeLast = false;
            foreach (var c in candidates) if (c.id != lastMonster) { excludeLast = lastMonster != 0; break; }
            double total = 0;
            for (int i = 0; i < result.Length; i++) total += result[i] = Eligible(candidates[i], lastMonster, excludeLast);
            for (int i = 0; i < result.Length; i++) result[i] = total > 0 ? result[i] / total : 0;
            return result;
        }
    }
}
