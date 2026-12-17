// Snowman Imprection - arm locomotion
// Move by pushing off the world with your hands: put a hand on the ground, a wall or a
// monster's back and pull, and your body goes the other way. Let go mid-swing to launch.
//
// Setup (see the package README for the full rig):
//   Player (Rigidbody, this script)
//     XR Origin / Camera Offset
//       Main Camera  -> head
//       Left Controller  -> leftController
//       Right Controller -> rightController
//   Left/Right hand models -> leftHandVisual / rightHandVisual (NOT children of the controllers)
//
// Put the Player object on its own layer (e.g. "Player") and leave that layer out of
// climbableLayers, so the hands don't grab your own body.

using UnityEngine;

namespace SnowmanImprection.Locomotion
{
    [RequireComponent(typeof(Rigidbody))]
    [DefaultExecutionOrder(-50)]
    public class ArmLocomotion : MonoBehaviour
    {
        [Header("Rig")]
        public Transform head;
        public Transform leftController;
        public Transform rightController;
        [Tooltip("Optional hand models. They stay on the surface instead of going through it.")]
        public Transform leftHandVisual;
        public Transform rightHandVisual;

        [Header("Body")]
        [Tooltip("Radius of the head/body sphere that collides with the world.")]
        public float headRadius = 0.25f;

        [Header("Hands")]
        public LayerMask climbableLayers = ~0;
        [Tooltip("Radius of each hand's contact sphere.")]
        public float handRadius = 0.06f;
        [Tooltip("If a hand ends up further than this from the controller (stuck behind a wall) it lets go.")]
        public float maxArmLength = 1.5f;

        [Header("Launching")]
        [Tooltip("Release speed is multiplied by this. Higher = bigger jumps.")]
        public float jumpMultiplier = 1.15f;
        [Tooltip("Releases slower than this just drop instead of launching.")]
        public float minJumpSpeed = 1.2f;
        [Tooltip("Top launch speed in m/s.")]
        public float maxJumpSpeed = 8.5f;
        [Tooltip("How many physics steps of hand movement are averaged for the launch.")]
        [Range(2, 12)] public int velocityHistory = 6;

        [Header("Haptics (optional)")]
        public bool hapticsOnTouch = true;
        [Range(0f, 1f)] public float hapticStrength = 0.3f;

        public bool LeftTouching => gorilla ? gorilla.IsHandTouching(true) : left.touching;
        public bool RightTouching => gorilla ? gorilla.IsHandTouching(false) : right.touching;
        public bool AnyTouching => LeftTouching || RightTouching;

        /// When a GorillaLocomotion.Player (Another Axiom's Gorilla Tag movement) is on this object, it does
        /// the moving and this script only keeps the rig, hand rotations, haptics and events.
        public GorillaLocomotion.Player Gorilla => gorilla;
        GorillaLocomotion.Player gorilla;
        bool gorillaLeftWas, gorillaRightWas;
        /// <summary>Called with true for the left hand, false for the right, when a hand first touches.</summary>
        public event System.Action<bool, RaycastHit> HandTouched;

        class Hand
        {
            public Vector3 pos;        // where the hand really is (world)
            public Vector3 normal;     // last surface normal
            public bool touching;
            public RaycastHit lastHit;
        }

        readonly Hand left = new Hand();
        readonly Hand right = new Hand();
        Rigidbody body;
        SphereCollider headCollider;
        Vector3[] history;
        int historyIndex;
        bool wasTouching;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            gorilla = GetComponent<GorillaLocomotion.Player>();
            if (gorilla)
            {
                body.freezeRotation = true;
                body.useGravity = true;
                history = new Vector3[Mathf.Max(2, velocityHistory)];
                return; // Gorilla Locomotion uses its own head/body colliders
            }
            body.freezeRotation = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            headCollider = GetComponent<SphereCollider>();
            if (headCollider == null) headCollider = gameObject.AddComponent<SphereCollider>();
            headCollider.radius = headRadius;

            history = new Vector3[Mathf.Max(2, velocityHistory)];
        }

        void Start()
        {
            started = true;
            if (leftController) left.pos = leftController.position;
            if (rightController) right.pos = rightController.position;
        }

        void OnEnable()
        {
            if (!gorilla) return;
            // Coming back from being frozen (death/respawn): your real hands and head moved while it was off,
            // so start from where they are now with no leftover speed instead of catching up in one jump.
            if (started) ResetMomentum();
            gorilla.enabled = true;
        }
        bool started;
        void OnDisable() { if (gorilla) gorilla.enabled = false; }

        void Update()
        {
            if (!gorilla) return;
            bool l = gorilla.IsHandTouching(true), r = gorilla.IsHandTouching(false);
            if (l && !gorillaLeftWas) GorillaTouched(true);
            if (r && !gorillaRightWas) GorillaTouched(false);
            gorillaLeftWas = l; gorillaRightWas = r;
        }

        void GorillaTouched(bool isLeft)
        {
            var hand = isLeft ? leftHandVisual : rightHandVisual;
            var hit = default(RaycastHit);
            if (hand && head) Physics.Raycast(head.position, hand.position - head.position, out hit, (hand.position - head.position).magnitude + 0.2f, climbableLayers, QueryTriggerInteraction.Ignore);
            HandTouched?.Invoke(isLeft, hit);
            if (!hapticsOnTouch) return;
            var device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(isLeft ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand);
            if (device.isValid) device.SendHapticImpulse(0, hapticStrength, 0.05f);
        }

        void FixedUpdate()
        {
            if (gorilla) return;
            if (!head || !leftController || !rightController) return;
            float dt = Time.fixedDeltaTime;

            // Keep the body sphere under the headset, wherever the player walks in their room.
            headCollider.center = transform.InverseTransformPoint(head.position);
            headCollider.radius = headRadius;

            Vector3 leftTarget = leftController.position;
            Vector3 rightTarget = rightController.position;

            bool leftWas = left.touching, rightWas = right.touching;
            StepHand(left, leftTarget);
            StepHand(right, rightTarget);

            Vector3 push = Vector3.zero;
            int count = 0;
            if (left.touching) { push += left.pos - leftTarget; count++; }
            if (right.touching) { push += right.pos - rightTarget; count++; }

            if (count > 0)
            {
                push /= count;
                Vector3 v = push / dt;
                history[historyIndex] = v;
                historyIndex = (historyIndex + 1) % history.Length;

                body.useGravity = false;
                SetVelocity(v);
                wasTouching = true;
            }
            else
            {
                if (wasTouching) Launch();
                wasTouching = false;
                body.useGravity = true;
                for (int i = 0; i < history.Length; i++) history[i] = Vector3.zero;
            }

            if (left.touching && !leftWas) Touched(true, left);
            if (right.touching && !rightWas) Touched(false, right);
        }

        void LateUpdate()
        {
            if (gorilla)
            {
                // Gorilla Locomotion places the hands (it stops them at surfaces); add the controllers' rotation.
                if (leftHandVisual && leftController) leftHandVisual.rotation = leftController.rotation;
                if (rightHandVisual && rightController) rightHandVisual.rotation = rightController.rotation;
                return;
            }
            // Visual hands sit where the hands really are. While free they follow the controller
            // every frame so they don't lag at 72-120 Hz.
            if (leftHandVisual && leftController)
                leftHandVisual.SetPositionAndRotation(left.touching ? left.pos : leftController.position, leftController.rotation);
            if (rightHandVisual && rightController)
                rightHandVisual.SetPositionAndRotation(right.touching ? right.pos : rightController.position, rightController.rotation);
        }

        void StepHand(Hand hand, Vector3 target)
        {
            Vector3 from = hand.touching ? hand.pos + hand.normal * 0.01f : hand.pos;
            Vector3 delta = target - from;
            float dist = delta.magnitude;

            if ((target - hand.pos).sqrMagnitude > maxArmLength * maxArmLength)
            {
                hand.pos = target;
                hand.touching = false;
                return;
            }

            if (dist > 0.0001f && Physics.SphereCast(from, handRadius, delta / dist, out RaycastHit hit,
                    dist, climbableLayers, QueryTriggerInteraction.Ignore))
            {
                hand.pos = from + delta / dist * hit.distance;
                hand.normal = hit.normal;
                hand.lastHit = hit;
                hand.touching = true;
                return;
            }

            // Still pressed into something we started inside of? Stay put.
            if (Physics.CheckSphere(target, handRadius * 0.9f, climbableLayers, QueryTriggerInteraction.Ignore))
            {
                if (!hand.touching) hand.pos = from;
                hand.touching = true;
                return;
            }

            hand.pos = target;
            hand.touching = false;
        }

        void Launch()
        {
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < history.Length; i++) sum += history[i];
            Vector3 v = sum / history.Length;

            if (v.magnitude < minJumpSpeed) { SetVelocity(Vector3.zero); return; }
            v *= jumpMultiplier;
            SetVelocity(Vector3.ClampMagnitude(v, maxJumpSpeed));
        }

        /// Move the whole rig (respawn, portals). Stops all movement and lets go of both hands.
        public void Teleport(Vector3 rootPosition, Quaternion rootRotation)
        {
            if (!body) body = GetComponent<Rigidbody>();
            transform.SetPositionAndRotation(rootPosition, rootRotation);
            body.position = rootPosition;
            body.rotation = rootRotation;
            Physics.SyncTransforms();
            ResetMomentum();
        }

        /// Forgets all speed, hand contacts and the hand-movement history the launch is averaged from, and puts
        /// the hands back on the controllers. Without this, a respawn while running kept the old run in Gorilla
        /// Locomotion's averaged velocity and every hand touch afterwards pulled you that way.
        public void ResetMomentum()
        {
            if (!body) body = GetComponent<Rigidbody>();
            if (!body.isKinematic) { SetVelocity(Vector3.zero); body.angularVelocity = Vector3.zero; }
            left.touching = right.touching = false;
            if (leftController) left.pos = leftController.position;
            if (rightController) right.pos = rightController.position;
            if (history != null) for (int i = 0; i < history.Length; i++) history[i] = Vector3.zero;
            wasTouching = false;
            if (gorilla)
            {
                if (leftHandVisual && leftController) leftHandVisual.position = leftController.position;
                if (rightHandVisual && rightController) rightHandVisual.position = rightController.position;
                gorillaLeftWas = gorillaRightWas = false;
                if (gorilla.headCollider && gorilla.bodyCollider && gorilla.leftHandFollower && gorilla.rightHandFollower)
                    gorilla.InitializeValues(); // forget the old hand/head positions and the averaged speed
            }
        }

        void SetVelocity(Vector3 v)
        {
#if UNITY_6000_0_OR_NEWER
            body.linearVelocity = v;
#else
            body.velocity = v;
#endif
        }

        void Touched(bool isLeft, Hand hand)
        {
            HandTouched?.Invoke(isLeft, hand.lastHit);
            if (!hapticsOnTouch) return;
            var device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(isLeft ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand);
            if (device.isValid) device.SendHapticImpulse(0, hapticStrength, 0.05f);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = left.touching ? Color.green : Color.cyan;
            Gizmos.DrawWireSphere(left.pos, handRadius);
            Gizmos.color = right.touching ? Color.green : Color.cyan;
            Gizmos.DrawWireSphere(right.pos, handRadius);
        }
    }
}
