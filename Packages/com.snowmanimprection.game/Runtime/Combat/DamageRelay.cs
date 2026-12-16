// Snowman Imprection - forwards hits from a child collider (DamageDealer.hitColliders) to its DamageDealer.
// Added automatically at runtime; you don't need to add it yourself.

using UnityEngine;

namespace SnowmanImprection.Combat
{
    /// Forwards contacts from a child collider (listed in DamageDealer.hitColliders) to its DamageDealer.
    [AddComponentMenu("")]
    public class DamageRelay : MonoBehaviour
    {
        public DamageDealer owner;
        void OnTriggerEnter(Collider o) { if (owner) owner.Touch(o, true); }
        void OnTriggerStay(Collider o) { if (owner) owner.Touch(o, false); }
        void OnCollisionEnter(Collision c) { if (owner) owner.Touch(c.collider, true); }
        void OnCollisionStay(Collision c) { if (owner) owner.Touch(c.collider, false); }
    }
}
