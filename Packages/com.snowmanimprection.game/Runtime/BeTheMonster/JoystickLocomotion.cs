// Snowman Imprection - joystick locomotion (Broodpincer, and any monster set to Joystick movement)
// Classic VR stick movement instead of arm swinging:
//   Left stick   walk where your head looks (smooth, with acceleration and slowing down)
//   Right stick  smooth turn (turns around your head, so you don't swing around the room)
//   A            jump (Space with no headset; WASD walks, Q / E turn)
// It's a kinematic character mover: the body (feet to head) is swept through the world with capsule casts,
// slides along walls, steps up small ledges, follows slopes and ramps and falls with gravity, so it never
// pushes into walls or gets stuck in them. Your real head and hands are still tracked; the mittens stop at
// walls instead of going through them. Turned on and off by BtmLocalPlayer.

using SnowmanImprection.Locomotion;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    [DefaultExecutionOrder(-45)]
    public class JoystickLocomotion : MonoBehaviour
    {
        [Header("Moving (real-size metres; Player Size scales them)")]
        public float moveSpeed = 3.1f;
        public float acceleration = 9f;
        public float deceleration = 14f;
        [Tooltip("Upward speed of a jump.")]
        public float jumpSpeed = 3.4f;
        public float gravity = 14f;
        [Tooltip("Steps and ledges up to this high are walked up.")]
        public float stepHeight = 0.32f;
        [Tooltip("Body radius (real size).")]
        public float radius = 0.28f;
        [Range(0f, 0.5f)] public float deadzone = 0.15f;

        [Header("Turning")]
        public float turnSpeed = 140f;

        ArmLocomotion loco;
        Rigidbody body;
        Vector3 velocity;     // horizontal
        float vertical;       // up/down speed
        bool grounded, jumpWas;
        int mask;
        static readonly RaycastHit[] hits = new RaycastHit[8];

        public bool Grounded => grounded;

        void Awake()
        {
            loco = GetComponent<ArmLocomotion>();
            body = GetComponent<Rigidbody>();
        }

        /// Takes the monster's own speed and jump.
        public void Configure(MonsterDefinition def)
        {
            if (def == null) return;
            moveSpeed = def.moveSpeed;
            jumpSpeed = def.jumpSpeed;
        }

        void OnEnable()
        {
            if (!body) Awake();
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            ResetMotion();
        }

        public void ResetMotion() { velocity = Vector3.zero; vertical = 0f; }

        void FixedUpdate()
        {
            if (!loco || !loco.head) return;
            float dt = Time.fixedDeltaTime;
            float size = Player.PlayerSize.Current;
            mask = loco.climbableLayers;
            Transform head = loco.head;

            // ---- turning (around the head)
            Quaternion rot = body.rotation;
            Vector3 root = body.position;
            float turn = Mathf.Abs(BtmInput.RightStick.x) > deadzone ? BtmInput.RightStick.x : 0f;
            if (turn != 0f)
            {
                var q = Quaternion.AngleAxis(turn * turnSpeed * dt, Vector3.up);
                Vector3 pivot = head.position;
                root = pivot + q * (root - pivot);
                rot = q * rot;
            }

            // ---- wanted horizontal speed, in the direction the head looks
            Vector2 stick = BtmInput.LeftStick;
            float mag = stick.magnitude;
            stick = mag < deadzone ? Vector2.zero : stick / mag * Mathf.InverseLerp(deadzone, 1f, Mathf.Min(1f, mag));
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(head.up, Vector3.up);
            fwd.Normalize();
            Vector3 rightDir = Vector3.Cross(Vector3.up, fwd);
            Vector3 want = (fwd * stick.y + rightDir * stick.x) * moveSpeed * size;
            float rate = (want.sqrMagnitude > velocity.sqrMagnitude ? acceleration : deceleration) * size * (grounded ? 1f : 0.35f);
            velocity = Vector3.MoveTowards(velocity, want, rate * dt);

            // ---- jump + gravity
            bool jump = BtmInput.Jump;
            if (grounded && jump && !jumpWas) { vertical = jumpSpeed * size; grounded = false; }
            jumpWas = jump;
            if (!grounded) vertical -= gravity * size * dt;

            // ---- the body: a capsule from just above the feet (step height) to the head
            float r = radius * size;
            float step = stepHeight * size;
            Vector3 headOffset = head.position - body.position; // where the head is in the rig, in world space
            Vector3 feetFlat = new Vector3(headOffset.x, 0f, headOffset.z);

            // horizontal move with sliding
            Vector3 move = velocity * dt;
            for (int i = 0; i < 3 && move.sqrMagnitude > 1e-8f; i++)
            {
                Capsule(root + feetFlat, headOffset.y, r, step, out var p1, out var p2);
                float dist = move.magnitude;
                Vector3 dir = move / dist;
                if (Physics.CapsuleCast(p1, p2, r, dir, out var hit, dist + 0.02f * size, mask, QueryTriggerInteraction.Ignore))
                {
                    float go = Mathf.Max(0f, hit.distance - 0.02f * size);
                    root += dir * go;
                    Vector3 rest = move - dir * go;
                    Vector3 n = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
                    move = Vector3.ProjectOnPlane(rest, n);
                    velocity = Vector3.ProjectOnPlane(velocity, n);
                }
                else { root += move; move = Vector3.zero; }
            }

            // vertical: find the ground under the feet (step up onto ledges, follow slopes down)
            Vector3 feet = root + feetFlat;
            float probeUp = step + r;
            float probeDown = (grounded ? step * 1.5f : 0f) + Mathf.Max(0f, -vertical * dt) + 0.05f * size;
            grounded = false;
            if (vertical <= 0.01f && Physics.SphereCast(feet + Vector3.up * probeUp, r * 0.9f, Vector3.down, out var g, probeUp + probeDown, mask, QueryTriggerInteraction.Ignore)
                && Vector3.Angle(g.normal, Vector3.up) < 55f)
            {
                float groundY = g.point.y;
                // step up smoothly, snap down
                root.y = groundY > root.y ? Mathf.MoveTowards(root.y, groundY, 6f * size * dt) : groundY;
                vertical = 0f;
                grounded = true;
            }
            else
            {
                float dy = vertical * dt;
                if (dy > 0f)
                {
                    // head bump
                    if (Physics.SphereCast(root + headOffset, r * 0.8f, Vector3.up, out var c, dy + 0.05f * size, mask, QueryTriggerInteraction.Ignore))
                    { dy = Mathf.Max(0f, c.distance - 0.05f * size); vertical = 0f; }
                }
                root.y += dy;
            }

            body.MovePosition(root);
            body.MoveRotation(rot);
        }

        static void Capsule(Vector3 feet, float headHeight, float r, float step, out Vector3 bottom, out Vector3 top)
        {
            bottom = feet + Vector3.up * (step + r);
            top = feet + Vector3.up * Mathf.Max(step + r, headHeight - r * 0.5f);
        }

        void LateUpdate()
        {
            // the mittens follow the controllers but stop at walls (arm locomotion would do this, but it's off)
            PlaceHand(loco.leftHandVisual, loco.leftController);
            PlaceHand(loco.rightHandVisual, loco.rightController);
        }

        void PlaceHand(Transform visual, Transform controller)
        {
            if (!visual || !controller || !loco.head) return;
            Vector3 from = loco.head.position, to = controller.position;
            Vector3 d = to - from;
            float len = d.magnitude;
            float hr = loco.handRadius;
            Vector3 pos = to;
            if (len > 0.001f && Physics.SphereCast(from, hr, d / len, out var hit, len, mask, QueryTriggerInteraction.Ignore))
                pos = from + d / len * hit.distance;
            visual.SetPositionAndRotation(pos, controller.rotation);
        }
    }
}
