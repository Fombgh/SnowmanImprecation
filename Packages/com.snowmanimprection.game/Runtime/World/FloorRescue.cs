// Snowman Imprection - gets you out when you're stuck in the floor
// Gorilla movement moves your head and hands with sphere casts; a fast launch into a slope, or a hand
// wedged where two map pieces overlap (snow ground meeting a rock or a tree), could push you under the
// ground, where the surface above you is one-sided and holds you down: stuck in the floor.
// This checks a few times a second:
//   * Under a floor: a ray straight up from your head hits the BACK of a floor (a surface facing up) within
//     a few metres. If that lasts a moment, you are lifted onto that floor.
//   * Fallen out of the map: below the lowest part of the map. You go back to the spawn point.
// Put it on the Player next to ArmLocomotion (Build Game Scene does it for the Survival scene).

using SnowmanImprection.Combat;
using SnowmanImprection.Locomotion;
using UnityEngine;

namespace SnowmanImprection.World
{
    [RequireComponent(typeof(ArmLocomotion))]
    public class FloorRescue : MonoBehaviour
    {
        [Tooltip("Seconds between checks.")]
        [Min(0.05f)] public float checkEvery = 0.2f;
        [Tooltip("How long you must be under a floor before you are lifted out (seconds).")]
        [Min(0f)] public float stuckSeconds = 0.5f;
        [Tooltip("Looks this far above your head for the floor you sank under (metres, before player size).")]
        [Min(0.5f)] public float lookUp = 2.5f;
        [Tooltip("Respawn when you fall this far below the lowest part of the map (metres).")]
        [Min(1f)] public float fallMargin = 25f;

        public int Rescues { get; private set; }

        ArmLocomotion loco;
        PlayerDeath death;
        float nextCheck, underSince = -1f, worldBottom = float.NegativeInfinity;
        Vector3 rescueTo;

        void Awake()
        {
            loco = GetComponent<ArmLocomotion>();
            death = GetComponent<PlayerDeath>();
        }

        void Start()
        {
            // the lowest point of the map's solid colliders
            float min = float.PositiveInfinity;
            foreach (var c in FindObjectsOfType<MeshCollider>())
                if (!c.isTrigger && c.gameObject.layer != gameObject.layer) min = Mathf.Min(min, c.bounds.min.y);
            if (!float.IsInfinity(min)) worldBottom = min - fallMargin;
        }

        void Update()
        {
            if (!loco || !loco.head || Time.time < nextCheck) return;
            nextCheck = Time.time + checkEvery;
            if (death && death.IsDying) { underSince = -1f; return; }

            var head = loco.head.position;
            if (head.y < worldBottom)
            {
                var spawn = death && death.spawnPoint ? death.spawnPoint : null;
                if (spawn) { Debug.Log("[FloorRescue] Fell out of the map: back to the spawn."); Move(spawn.position, spawn.rotation); }
                return;
            }

            if (UnderAFloor(head, out var floor))
            {
                if (underSince < 0f) underSince = Time.time;
                rescueTo = floor;
                if (Time.time - underSince >= stuckSeconds)
                {
                    underSince = -1f;
                    Rescues++;
                    Debug.Log($"[FloorRescue] Stuck under the floor at {head}: lifted onto it.");
                    Move(rescueTo + Vector3.up * 0.15f, transform.rotation);
                }
            }
            else underSince = -1f;
        }

        bool UnderAFloor(Vector3 head, out Vector3 floorPoint)
        {
            floorPoint = default;
            float size = Player.PlayerSize.Current > 0f ? Player.PlayerSize.Current : 1f;
            bool old = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            bool hit = Physics.Raycast(head, Vector3.up, out var h, lookUp * size, loco.climbableLayers, QueryTriggerInteraction.Ignore);
            Physics.queriesHitBackfaces = old;
            // a surface whose normal points the same way as the ray (up) was hit from behind: we're under a floor
            if (!hit || Vector3.Dot(h.normal, Vector3.up) < 0.5f) return false;
            // and there must be room to stand on top of it
            if (Physics.Raycast(h.point + Vector3.up * 0.05f, Vector3.up, 1.5f * size, loco.climbableLayers, QueryTriggerInteraction.Ignore)) return false;
            floorPoint = h.point;
            return true;
        }

        void Move(Vector3 rootPos, Quaternion rot)
        {
            loco.Teleport(rootPos, rot);
        }
    }
}
