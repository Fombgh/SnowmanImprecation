// Snowman Imprection - lobby computer
// Put on each hand (a small trigger sphere). Touching a ComputerKey with it presses the key.
// Has its own kinematic Rigidbody so it never becomes part of the player's physics body.

using UnityEngine;

namespace SnowmanImprection.Lobby
{
    [RequireComponent(typeof(SphereCollider))]
    public class KeyPresser : MonoBehaviour
    {
        public bool isLeftHand;
        [Tooltip("Radius of the fingertip sphere that presses keys.")]
        public float radius = 0.05f;

        void Reset() => Setup();
        void Awake() => Setup();

        void Setup()
        {
            var c = GetComponent<SphereCollider>();
            c.isTrigger = true;
            c.radius = radius;
            var rb = GetComponent<Rigidbody>();
            if (!rb) rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        public void Buzz(float strength = 0.4f, float seconds = 0.03f)
        {
            var d = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(isLeftHand ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand);
            if (d.isValid) d.SendHapticImpulse(0, strength, seconds);
        }
    }
}
