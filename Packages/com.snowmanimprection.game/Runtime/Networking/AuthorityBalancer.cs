// Snowman Imprection - multiplayer
// Decides which headset "runs" each shared thing (a monster, a door, a room's AI).
// Uses weighted rendezvous hashing:
//  * Every peer computes the same answer on its own, no extra messages needed,
//    as long as everyone has the same peer list and quantised weights.
//  * A peer with weight 33 ends up owning about 33/(sum of weights) of the objects.
//  * When someone joins or leaves, only the objects that must move do move.
// Each player always owns their own body and hands; this only splits the shared world.

using System.Collections.Generic;

namespace SnowmanImprection.Net
{
    public struct PeerInfo
    {
        public ulong PeerId;
        public HeadsetType Headset;
        public ushort Weight;   // PeerCapability.Quantise(...)
    }

    public class AuthorityBalancer
    {
        readonly List<PeerInfo> peers = new();
        public IReadOnlyList<PeerInfo> Peers => peers;
        public event System.Action OnRebalance;

        public void SetPeers(IEnumerable<PeerInfo> list)
        {
            peers.Clear();
            peers.AddRange(list);
            peers.Sort((a, b) => a.PeerId.CompareTo(b.PeerId)); // same order on every device
            OnRebalance?.Invoke();
        }

        public void UpdateWeight(ulong peerId, ushort weight)
        {
            for (int i = 0; i < peers.Count; i++)
            {
                if (peers[i].PeerId != peerId) continue;
                if (peers[i].Weight == weight) return;
                var p = peers[i]; p.Weight = weight; peers[i] = p;
                OnRebalance?.Invoke();
                return;
            }
        }

        /// Returns the peer that should simulate this object.
        public ulong OwnerOf(uint objectId)
        {
            ulong best = 0;
            double bestScore = double.NegativeInfinity;
            foreach (var p in peers)
            {
                // Hash -> (0,1). Score = -w / ln(h). Highest score wins.
                ulong h = Mix(((ulong)objectId << 32) ^ p.PeerId);
                double u = ((h >> 11) + 0.5) / (1UL << 53);
                double score = -p.Weight / System.Math.Log(u);
                if (score > bestScore) { bestScore = score; best = p.PeerId; }
            }
            return best;
        }

        /// Share of the world this peer should carry right now (0..1), for debug UI.
        public float ShareOf(ulong peerId)
        {
            float total = 0, mine = 0;
            foreach (var p in peers) { total += p.Weight; if (p.PeerId == peerId) mine = p.Weight; }
            return total > 0 ? mine / total : 0;
        }

        /// The "room keeper": highest weight, ties broken by lowest id. Handles joins,
        /// the shared clock and anything that needs one decider. Moves automatically if it leaves.
        public ulong RoomKeeper()
        {
            ulong best = 0; int bestW = -1;
            foreach (var p in peers)
                if (p.Weight > bestW) { bestW = p.Weight; best = p.PeerId; }
            return best;
        }

        // SplitMix64: fast, identical on every platform (integer only).
        static ulong Mix(ulong x)
        {
            x += 0x9E3779B97F4A7C15UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            return x ^ (x >> 31);
        }
    }
}
