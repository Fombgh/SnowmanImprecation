// Snowman Imprection - boss summon pad (stub)
// Sits on top of a giant crystal in the crystal cave (the BossSummon_<Colour> markers).
// When a player climbs onto the top it fires onSummon with the crystal's colour.
// The boss summon itself isn't built yet: hook a boss spawner up to onSummon when it is.

using SnowmanImprection.Locomotion;
using UnityEngine;
using UnityEngine.Events;

namespace SnowmanImprection.World
{
    [RequireComponent(typeof(SphereCollider))]
    public class BossSummonPad : MonoBehaviour
    {
        [System.Serializable] public class SummonEvent : UnityEvent<string> { }

        [Tooltip("Blue, Red, Green or Purple.")]
        public string crystal = "Blue";
        [Tooltip("How close to the marker (metres) counts as standing on top of the crystal.")]
        public float radius = 4f;
        [Tooltip("Seconds before the same crystal can summon again.")]
        public float cooldown = 30f;
        public SummonEvent onSummon = new SummonEvent();

        float readyAt;

        void Reset() => Setup();
        void Awake() => Setup();

        void Setup()
        {
            var c = GetComponent<SphereCollider>();
            c.isTrigger = true;
            c.radius = radius;
        }

        void OnTriggerEnter(Collider other)
        {
            if (Time.time < readyAt || !other.GetComponentInParent<ArmLocomotion>()) return;
            readyAt = Time.time + cooldown;
            Debug.Log($"[Snowman] A player is standing on the {crystal} crystal. Boss summon goes here (not built yet).");
            onSummon.Invoke(crystal);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.3f, 1f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
