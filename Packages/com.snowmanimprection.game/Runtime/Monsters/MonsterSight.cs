// Snowman Imprection - monster sight (line of sight by raycast)
// How monsters decide they've SEEN a player: rays go from the monster's eyes to the player's head, chest
// and hips. If any ray reaches the player with no wall, rock or ceiling in between, and the player is
// inside the monster's field of view, the monster sees them. Being close doesn't count, and neither does
// noise: a player behind a wall or behind the monster's back is not seen, however near they are.
// Used by BroodpincerAI to start a chase; use it for new monster AIs too. (The Slushcrawler zombie keeps
// its own range-based senses on purpose.)

using SnowmanImprection.Combat;
using UnityEngine;

namespace SnowmanImprection.Monsters
{
    public static class MonsterSight
    {
        /// Heights below the head that the rays aim at (head, chest, hips).
        static readonly float[] Aim = { 0f, 0.6f, 1.2f };

        /// True if a ray from the eye reaches the player unblocked and they are inside the view cone.
        /// maxDistance is only how far the rays go (the length of a corridor it can look down).
        /// viewAngle 360 = sees all round. blockers = layers that block sight (leave players and monsters out).
        public static bool InView(Vector3 eye, Vector3 forward, Vector3 up, PlayerStats player, float maxDistance, float viewAngle, LayerMask blockers)
        {
            if (!player || player.IsDead) return false;
            var head = SlushcrawlerAI.PointOf(player);
            foreach (var down in Aim)
            {
                var point = head + Vector3.down * down;
                var d = point - eye;
                float dist = d.magnitude;
                if (dist > maxDistance || dist < 0.001f) continue;
                if (viewAngle < 360f)
                {
                    var flat = Vector3.ProjectOnPlane(d, up);
                    if (flat.sqrMagnitude > 0.01f && Vector3.Angle(forward, flat) > viewAngle * 0.5f) continue;
                }
                if (!Physics.Raycast(eye, d / dist, dist - 0.1f, blockers, QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        /// Everything except the Player, Monster and BossOnly layers (those never block sight).
        public static LayerMask DefaultBlockers()
        {
            int mask = Physics.DefaultRaycastLayers;
            foreach (var n in new[] { "Player", "PlayerBody", "Monster", "BossOnly" })
            {
                int l = LayerMask.NameToLayer(n);
                if (l >= 0) mask &= ~(1 << l);
            }
            return mask;
        }
    }
}
