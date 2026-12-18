// Snowman Imprection - slowed by a sticky web
// Anything that should slow the local player (the Broodpincer's webs) calls WebSlow.Apply every frame the
// player touches it. While slowed, your launches are capped: Gorilla movement gets its speed from the
// throw when you let go of the ground, so capping the body's speed is what makes you crawl through a web.
// Adds itself to the local player the first time it is needed; nothing to set up.

using UnityEngine;

namespace SnowmanImprection.Combat
{
    [DisallowMultipleComponent]
    public class WebSlow : MonoBehaviour
    {
        [Tooltip("Controller buzz when you first get stuck.")]
        [Range(0f, 1f)] public float stuckBuzz = 0.35f;

        public static bool IsSlowed => instance && Time.time < instance.until;

        static WebSlow instance;
        Rigidbody body;
        float until, maxSpeed = 1.2f, maxUp = 1.5f;
        bool wasSlowed;

        /// Slow the local player for 'seconds' (refreshes if already slowed). maxSpeed = top speed in m/s while stuck.
        public static void Apply(float seconds, float maxSpeed, float maxUpSpeed = 1.5f)
        {
            if (!instance)
            {
                var rig = GorillaLocomotion.Player.Instance ? GorillaLocomotion.Player.Instance.gameObject : null;
                if (!rig) { var loco = FindObjectOfType<Locomotion.ArmLocomotion>(); if (loco) rig = loco.gameObject; }
                if (!rig) return;
                instance = rig.GetComponent<WebSlow>() ?? rig.AddComponent<WebSlow>();
            }
            instance.until = Mathf.Max(instance.until, Time.time + seconds);
            instance.maxSpeed = maxSpeed;
            instance.maxUp = maxUpSpeed;
        }

        void Awake() { instance = this; body = GetComponent<Rigidbody>(); }
        void OnDestroy() { if (instance == this) instance = null; }

        void FixedUpdate()
        {
            bool slowed = Time.time < until;
            if (slowed && !wasSlowed) Buzz();
            wasSlowed = slowed;
            if (!slowed || !body || body.isKinematic) return;
            float s = Player.PlayerSize.Current > 0f ? Player.PlayerSize.Current : 1f;
#if UNITY_6000_0_OR_NEWER
            var v = body.linearVelocity;
#else
            var v = body.velocity;
#endif
            var flat = new Vector3(v.x, 0f, v.z);
            float cap = maxSpeed * s;
            if (flat.magnitude > cap) flat = flat.normalized * cap;
            float up = Mathf.Min(v.y, maxUp * s);
#if UNITY_6000_0_OR_NEWER
            body.linearVelocity = new Vector3(flat.x, up, flat.z);
#else
            body.velocity = new Vector3(flat.x, up, flat.z);
#endif
        }

        void Buzz()
        {
            if (stuckBuzz <= 0f) return;
            foreach (var node in new[] { UnityEngine.XR.XRNode.LeftHand, UnityEngine.XR.XRNode.RightHand })
            {
                var d = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(node);
                if (d.isValid) d.SendHapticImpulse(0, stuckBuzz, 0.12f);
            }
        }
    }
}
