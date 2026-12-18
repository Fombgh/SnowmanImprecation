// Snowman Imprection - joystick locomotion (Broodpincer, and any monster set to Joystick movement)
// Classic VR stick movement instead of arm swinging:
//   Left stick     walk where your head looks (smooth, with acceleration and slowing down)
//   Right stick    smooth turn (turns around your head, so you don't swing around the room)
//   X              jump (Space with no headset; WASD walks, Q / E turn)
//   Both triggers  wall crawl: stick to the nearest wall or ceiling and walk on it (C with no headset)
//   Web rope       BtmLocalPlayer calls StartRope / StopRope: you swing on it like a pendulum, reel in a little,
//                  and keep your speed when you let go
// It's a kinematic character mover: the body (feet to head) is swept through the world with capsule casts,
// slides along walls, steps up small ledges, follows slopes and ramps and falls with gravity, so it never
// pushes into walls or gets stuck in them. A floor check from the head every step lifts you back up if you
// ever end up below a floor (fast falls onto thin floors). Your real head and hands are still tracked; the
// mittens stop at walls instead of going through them. Turned on and off by BtmLocalPlayer.

using SnowmanImprection.Locomotion;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    [DefaultExecutionOrder(-45)]
    public class JoystickLocomotion : MonoBehaviour
    {
        [Header("Moving (real-size metres; Player Size scales them)")]
        public float moveSpeed = 8f;
        public float acceleration = 16f;
        public float deceleration = 18f;
        [Tooltip("Upward speed of a jump.")]
        public float jumpSpeed = 6.8f;
        public float gravity = 16f;
        [Tooltip("Steps and ledges up to this high are walked up.")]
        public float stepHeight = 0.4f;
        [Tooltip("Body radius (real size).")]
        public float radius = 0.28f;
        [Range(0f, 0.5f)] public float deadzone = 0.15f;

        [Header("Turning")]
        public float turnSpeed = 140f;

        [Header("Wall crawl (both triggers)")]
        [Tooltip("How far (real size) a wall can be from your head to grab on to it.")]
        public float crawlReach = 1.1f;
        [Tooltip("Your eyes stay this far from the wall while crawling.")]
        public float crawlHeight = 0.55f;
        public float crawlSpeed = 5.5f;

        [Header("Web rope")]
        [Tooltip("The rope shortens by this much per second while you hold it (pulls you up into the swing).")]
        public float reelSpeed = 2.5f;
        public float minRope = 1.5f;
        [Tooltip("How much the stick steers you while swinging.")]
        public float swingControl = 6f;
        [Tooltip("Speed limit while swinging / flying off a rope.")]
        public float maxSwingSpeed = 26f;

        ArmLocomotion loco;
        Rigidbody body;
        Vector3 velocity;     // horizontal
        float vertical;       // up/down speed
        bool grounded, jumpWas;
        int mask;

        public bool Grounded => grounded || crawling;
        public bool Crawling => crawling;
        public Vector3 CrawlNormal => crawlNormal;
        public bool Roping => roping;
        public Vector3 RopeAnchor => ropeAnchor;
        /// The current speed (m/s, world).
        public Vector3 Velocity => velocity + Vector3.up * vertical;

        bool crawling; Vector3 crawlNormal = Vector3.up; float crawlCooldown;
        bool roping; Vector3 ropeAnchor; float ropeLength;
        bool airborneFromRope; // after letting go: keep the momentum (no air slowdown) until you land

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
            acceleration = Mathf.Max(acceleration, def.moveSpeed * 2f);
        }

        void OnEnable()
        {
            if (!body) Awake();
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            ResetMotion();
        }

        void OnDisable() { crawling = false; roping = false; }

        public void ResetMotion() { velocity = Vector3.zero; vertical = 0f; crawling = false; roping = false; airborneFromRope = false; }

        // ================================================================== rope
        /// Hangs you from `anchor` (a web stuck to a wall or ceiling). The rope is as long as you are from it now.
        public void StartRope(Vector3 anchor)
        {
            if (!loco || !loco.head) return;
            float size = Player.PlayerSize.Current;
            roping = true; crawling = false;
            ropeAnchor = anchor;
            ropeLength = Mathf.Max(minRope * size, Vector3.Distance(loco.head.position, anchor));
            if (grounded) vertical = Mathf.Max(vertical, 2.5f * size); // a little hop so the swing starts
            grounded = false;
        }

        /// Lets go of the rope: you keep flying the way you were swinging.
        public void StopRope()
        {
            if (!roping) return;
            roping = false;
            airborneFromRope = true;
        }

        // ================================================================== step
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
                var q = Quaternion.AngleAxis(turn * turnSpeed * dt, crawling ? crawlNormal : Vector3.up);
                Vector3 pivot = head.position;
                root = pivot + q * (root - pivot);
                rot = q * rot;
            }
            Vector3 headOffset = head.position - body.position; // where the head is in the rig, in world space

            Vector2 stick = BtmInput.LeftStick;
            float mag = stick.magnitude;
            stick = mag < deadzone ? Vector2.zero : stick / mag * Mathf.InverseLerp(deadzone, 1f, Mathf.Min(1f, mag));

            // ---- wall crawl: both triggers held and a surface in reach
            crawlCooldown -= dt;
            bool wantCrawl = BtmInput.BothTriggers && !roping && crawlCooldown <= 0f;
            if (wantCrawl && !crawling && FindSurface(head.position, crawlReach * size, out var n0)) { crawling = true; crawlNormal = n0; }
            if (crawling && !wantCrawl) LeaveWall(false);
            if (crawling)
            {
                root = Crawl(root, headOffset, head, stick, dt, size);
                body.MovePosition(root);
                body.MoveRotation(rot);
                return;
            }

            if (roping)
            {
                root = Swing(root, headOffset, head, stick, dt, size);
                body.MovePosition(root);
                body.MoveRotation(rot);
                return;
            }

            // ---- wanted horizontal speed, in the direction the head looks
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(head.up, Vector3.up);
            fwd.Normalize();
            Vector3 rightDir = Vector3.Cross(Vector3.up, fwd);
            Vector3 want = (fwd * stick.y + rightDir * stick.x) * moveSpeed * size;
            if (airborneFromRope && !grounded)
            {   // flying off a rope: the stick only nudges, the swing's speed carries you
                velocity += Vector3.ClampMagnitude(want, moveSpeed * size) * (0.4f * dt);
            }
            else
            {
                float rate = (want.sqrMagnitude > velocity.sqrMagnitude ? acceleration : deceleration) * size * (grounded ? 1f : 0.35f);
                velocity = Vector3.MoveTowards(velocity, want, rate * dt);
            }

            // ---- jump + gravity
            bool jump = BtmInput.Jump;
            if (grounded && jump && !jumpWas) { vertical = jumpSpeed * size; grounded = false; }
            jumpWas = jump;
            if (!grounded) vertical -= gravity * size * dt;

            // ---- the body: a capsule from just above the feet (step height) to the head
            float r = radius * size;
            float step = stepHeight * size;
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
                root.y = groundY > root.y ? Mathf.MoveTowards(root.y, groundY, 8f * size * dt) : groundY;
                vertical = 0f;
                grounded = true;
                airborneFromRope = false;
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

            root = AntiSink(root, headOffset, size);
            body.MovePosition(root);
            body.MoveRotation(rot);
        }

        /// Never below a floor: a ray from the head straight down finds the floor's top; if the feet ended up under
        /// it (a fast fall through a thin floor, a step-up into a mesh), you're put back on top of it.
        Vector3 AntiSink(Vector3 root, Vector3 headOffset, float size)
        {
            Vector3 h = root + headOffset;
            float above = Mathf.Max(0.3f * size, headOffset.y - stepHeight * size);
            if (Physics.Raycast(h + Vector3.up * 0.05f * size, Vector3.down, out var hit, above, mask, QueryTriggerInteraction.Ignore)
                && Vector3.Angle(hit.normal, Vector3.up) < 55f && hit.point.y > root.y + 0.02f * size)
            {
                root.y = hit.point.y;
                if (vertical < 0f) vertical = 0f;
                grounded = true;
            }
            return root;
        }

        // ================================================================== wall crawl
        static readonly Vector3[] probeDirs =
        {
            Vector3.down, Vector3.up, Vector3.forward, Vector3.back, Vector3.left, Vector3.right,
            new Vector3(1, -1, 0), new Vector3(-1, -1, 0), new Vector3(0, -1, 1), new Vector3(0, -1, -1),
            new Vector3(1, 1, 0), new Vector3(-1, 1, 0), new Vector3(0, 1, 1), new Vector3(0, 1, -1),
        };

        /// The nearest wall / floor / ceiling within `reach` of `from` (and the look direction first).
        bool FindSurface(Vector3 from, float reach, out Vector3 normal)
        {
            normal = Vector3.up;
            float best = float.MaxValue;
            if (Physics.Raycast(from, loco.head.forward, out var hl, reach, mask, QueryTriggerInteraction.Ignore))
            { best = hl.distance * 0.8f; normal = hl.normal; } // prefer the wall you look at
            foreach (var d in probeDirs)
                if (Physics.Raycast(from, d.normalized, out var h, reach, mask, QueryTriggerInteraction.Ignore) && h.distance < best)
                { best = h.distance; normal = h.normal; }
            return best < float.MaxValue;
        }

        void LeaveWall(bool jump)
        {
            if (!crawling) return;
            crawling = false;
            float size = Player.PlayerSize.Current;
            velocity = Vector3.ProjectOnPlane(velocity, Vector3.up);
            vertical = 0f;
            if (jump) { Vector3 push = crawlNormal * jumpSpeed * size; velocity += Vector3.ProjectOnPlane(push, Vector3.up); vertical = Mathf.Max(push.y, 2f * size); }
            crawlCooldown = jump ? 0.35f : 0.1f;
            crawlNormal = Vector3.up;
            grounded = false;
        }

        Vector3 Crawl(Vector3 root, Vector3 headOffset, Transform head, Vector2 stick, float dt, float size)
        {
            Vector3 h = root + headOffset;
            float reach = crawlReach * size * 1.4f;
            // stick to the surface under you (follows curved rock, wraps over edges)
            if (Physics.SphereCast(h + crawlNormal * 0.1f * size, 0.12f * size, -crawlNormal, out var under, reach, mask, QueryTriggerInteraction.Ignore))
                crawlNormal = Vector3.Slerp(crawlNormal, under.normal, 1f - Mathf.Exp(-14f * dt)).normalized;
            else if (!FindSurface(h, reach, out crawlNormal)) { LeaveWall(false); return root; } // nothing to hold on to

            // walk along the surface where you look (look up a wall and push forward = climb)
            Vector3 n = crawlNormal;
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, n);
            if (fwd.sqrMagnitude < 0.04f) fwd = Vector3.ProjectOnPlane(head.up, n);
            fwd.Normalize();
            Vector3 right = Vector3.Cross(n, fwd);
            Vector3 want = (fwd * stick.y + right * stick.x) * crawlSpeed * size;
            Vector3 v = velocity + Vector3.up * vertical;
            v = Vector3.ProjectOnPlane(v, n);
            v = Vector3.MoveTowards(v, want, acceleration * size * dt);

            // jump off the wall
            bool jump = BtmInput.Jump;
            if (jump && !jumpWas) { jumpWas = true; velocity = v; LeaveWall(true); return root; }
            jumpWas = jump;

            // move, sliding round corners (a wall in front becomes the new surface: walk up into it)
            Vector3 move = v * dt;
            float hr = 0.2f * size;
            if (move.sqrMagnitude > 1e-8f && Physics.SphereCast(h, hr, move.normalized, out var hit, move.magnitude + 0.05f * size, mask, QueryTriggerInteraction.Ignore))
            {
                float go = Mathf.Max(0f, hit.distance - 0.05f * size);
                h += move.normalized * go;
                if (Vector3.Angle(hit.normal, n) > 30f) crawlNormal = hit.normal; // inside corner: climb onto it
                v = Vector3.ProjectOnPlane(v, hit.normal);
            }
            else h += move;

            // keep the eyes crawlHeight above the surface
            if (Physics.Raycast(h, -crawlNormal, out var below, reach, mask, QueryTriggerInteraction.Ignore))
            {
                Vector3 want2 = below.point + crawlNormal * crawlHeight * size;
                Vector3 target = Vector3.MoveTowards(h, want2, 3f * size * dt);
                Vector3 d = target - h;
                if (d.sqrMagnitude > 1e-8f && !Physics.SphereCast(h, hr * 0.8f, d.normalized, out _, d.magnitude, mask, QueryTriggerInteraction.Ignore)) h = target;
            }
            velocity = new Vector3(v.x, 0f, v.z);
            vertical = v.y;
            grounded = false;
            return h - headOffset;
        }

        // ================================================================== swinging on a web rope
        Vector3 Swing(Vector3 root, Vector3 headOffset, Transform head, Vector2 stick, float dt, float size)
        {
            Vector3 h = root + headOffset;
            Vector3 v = velocity + Vector3.up * vertical;
            v += Vector3.down * gravity * size * dt;
            // the stick pumps the swing (where you look)
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            v += (fwd * stick.y + right * stick.x) * swingControl * size * dt;
            ropeLength = Mathf.Max(minRope * size, ropeLength - reelSpeed * size * dt);

            Vector3 next = h + v * dt;
            Vector3 fromAnchor = next - ropeAnchor;
            float len = fromAnchor.magnitude;
            if (len > ropeLength)
            {   // the rope is tight: pulled back onto the circle, the outward speed is taken away
                Vector3 dir = fromAnchor / len;
                next = ropeAnchor + dir * ropeLength;
                float outward = Vector3.Dot(v, dir);
                if (outward > 0f) v -= dir * outward;
            }
            v = Vector3.ClampMagnitude(v, maxSwingSpeed * size);

            // don't swing through walls
            Vector3 move = next - h;
            float hr = 0.22f * size;
            if (move.sqrMagnitude > 1e-8f && Physics.SphereCast(h, hr, move.normalized, out var hit, move.magnitude, mask, QueryTriggerInteraction.Ignore))
            {
                next = h + move.normalized * Mathf.Max(0f, hit.distance - 0.03f * size);
                v = Vector3.ProjectOnPlane(v, hit.normal) * 0.8f;
            }
            // feet on the ground: stand up (the rope stays, so you can run and swing again)
            Vector3 newRoot = next - headOffset;
            if (v.y <= 0f && Physics.Raycast(next, Vector3.down, out var g, Mathf.Max(0.3f * size, headOffset.y), mask, QueryTriggerInteraction.Ignore) && g.point.y > newRoot.y)
            { newRoot.y = g.point.y; v.y = 0f; }
            velocity = new Vector3(v.x, 0f, v.z);
            vertical = v.y;
            grounded = false;
            return newRoot;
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
