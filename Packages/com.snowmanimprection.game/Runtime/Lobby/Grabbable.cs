// Snowman Imprection - things you can pick up (the shop's pickaxe)
// Put it on an object with a Collider and a Rigidbody. Touch it with a mitten and press the grip once
// to pick it up (you don't have to keep holding the grip; the mitten stays closed around it). Press
// the grip again to drop it (it keeps the hand's speed, so you can throw it).
// The hands are the KeyPresser objects on the player (the mitten visuals); how closed each mitten is
// comes from the local SnowmanAvatar (MittenInput sets it from the grip buttons).
//
// While held it is pulled to the hand by physics (velocity, not teleporting), so its colliders stay
// solid and it stops at the floor and walls instead of passing through them. It sits on the
// Ignore Raycast layer while held, so arm locomotion can't climb on it, and it never bumps your own body.

using System.Collections.Generic;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.Lobby
{
    [RequireComponent(typeof(Rigidbody))]
    public class Grabbable : MonoBehaviour
    {
        [Tooltip("Where the mitten holds it. Empty = the object's origin (the pickaxe's origin is its grip).")]
        public Transform grip;
        [Tooltip("Extra turn of the item in the hand (degrees).")]
        public Vector3 holdRotation = new Vector3(45f, 0f, 0f); // handle tilted forward out of the fist
        [Tooltip("How close (metres) the mitten must be to grab it. Scaled by PlayerSize.")]
        public float grabRadius = 0.18f;
        [Tooltip("A grip press counts when the squeeze goes above grabAt; it must fall below releaseAt before the next press (0-1).")]
        [Range(0, 1)] public float grabAt = 0.6f, releaseAt = 0.3f;

        public bool IsHeld => holder != null;
        public bool IsHeldLeft { get; private set; }
        /// Someone else (another player) has it in their hand or on their back: you can't grab it.
        /// Set by NetItem. Turning it on while you hold it makes you let go.
        public bool Locked { get => locked; set { locked = value; if (value && holder) Release(); } }
        bool locked;
        /// Extra reach (metres, scaled by PlayerSize) for grabbing it, e.g. off your back where you can't see it.
        [System.NonSerialized] public float grabRadiusBonus;
        /// The mitten that held it last (still set in OnReleased, so you can see where it was let go).
        public KeyPresser LastHand { get; private set; }
        public event System.Action<Grabbable> OnGrabbed, OnReleased;

        static readonly List<Grabbable> all = new();
        static KeyPresser[] hands;
        static SnowmanAvatar avatar;
        static float nextLookup;
        static readonly Dictionary<KeyPresser, Grabbable> heldBy = new();
        static readonly Dictionary<KeyPresser, bool> gripDown = new();
        static int handledFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { all.Clear(); hands = null; avatar = null; nextLookup = 0; heldBy.Clear(); gripDown.Clear(); handledFrame = -1; }

        Transform holder;
        Rigidbody rb;
        Collider[] cols;
        Vector3 lastHandPos; Vector3 handVel;
        readonly List<(GameObject go, int layer)> layers = new();
        readonly List<Collider> ignored = new();
        bool hadGravity;

        [Tooltip("If the hand gets this far (metres, scaled by PlayerSize) from the item, it jumps back into the hand.")]
        public float snapDistance = 1.2f;

        void Awake()
        {
            rb = GetComponent<Rigidbody>(); cols = GetComponentsInChildren<Collider>(true);
            rb.maxAngularVelocity = 50f;
        }
        void OnEnable() => all.Add(this);
        void OnDisable() { all.Remove(this); if (holder) Release(); }

        static void FindHands()
        {
            if (Time.unscaledTime < nextLookup && hands != null && avatar) return;
            nextLookup = Time.unscaledTime + 2f;
            hands = FindObjectsOfType<KeyPresser>();
            avatar = null;
            foreach (var a in FindObjectsOfType<SnowmanAvatar>()) if (a.isLocalPlayer) { avatar = a; break; }
        }

        // the real grip button, not the mitten pose (the mitten stays closed while it holds something)
        static float Squeeze(KeyPresser h) => avatar ? (h.isLeftHand ? avatar.LeftGrip : avatar.RightGrip) : 0f;

        void Update()
        {
            // one item handles every hand once a frame, so a press drops OR grabs, never both
            if (handledFrame == Time.frameCount) return;
            handledFrame = Time.frameCount;
            FindHands();
            if (hands == null) return;
            float size = PlayerSize.Current;
            foreach (var h in hands)
            {
                if (!h) continue;
                float sq = Squeeze(h);
                gripDown.TryGetValue(h, out bool down);
                bool pressed = false;
                if (!down && sq >= grabAt) { down = true; pressed = true; }
                else if (down && sq <= releaseAt) down = false;
                gripDown[h] = down;
                if (!pressed) continue;

                if (heldBy.TryGetValue(h, out var held) && held) { held.Release(); continue; }
                heldBy.Remove(h);
                // grab the nearest free item in reach
                Vector3 p = h.transform.position;
                Grabbable pick = null; float bestGap = float.MaxValue;
                foreach (var g in all)
                {
                    if (!g || g.IsHeld || g.Locked || !g.isActiveAndEnabled) continue;
                    float reach = (g.grabRadius + g.grabRadiusBonus) * size;
                    float d = g.Distance(p);
                    if (d >= reach) continue;
                    d -= g.grabRadiusBonus * size; // a normal item right in your hand beats one you only just reach
                    if (d < bestGap) { bestGap = d; pick = g; }
                }
                if (pick) pick.Grab(h);
            }
        }

        float Distance(Vector3 p)
        {
            float best = float.MaxValue;
            foreach (var c in cols)
            {
                if (!c || !c.enabled) continue;
                best = Mathf.Min(best, Vector3.Distance(p, c.ClosestPoint(p)));
            }
            return best == float.MaxValue ? Vector3.Distance(p, transform.position) : best;
        }

        void Grab(KeyPresser h)
        {
            holder = h.transform; IsHeldLeft = h.isLeftHand; heldBy[h] = this; LastHand = h;
            transform.SetParent(null, true);
            rb.isKinematic = false;
            hadGravity = rb.useGravity; rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            if (rb.collisionDetectionMode == CollisionDetectionMode.Discrete)
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            foreach (var c in cols) if (c) c.isTrigger = false;
            // Ignore Raycast: arm locomotion doesn't climb on it, so it can't fling you
            layers.Clear();
            foreach (var t in GetComponentsInChildren<Transform>(true)) { layers.Add((t.gameObject, t.gameObject.layer)); t.gameObject.layer = 2; }
            IgnoreOwnBody(h, true);
            lastHandPos = holder.position; handVel = Vector3.zero;
            rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            SetHolding(h, true);
            h.Buzz(0.6f, 0.06f);
            OnGrabbed?.Invoke(this);
        }

        static void SetHolding(KeyPresser h, bool on)
        {
            if (!avatar || !h) return;
            if (h.isLeftHand) avatar.HoldingLeft = on; else avatar.HoldingRight = on;
        }

        // the player's own colliders (head, body, mittens) shouldn't shove the item around
        void IgnoreOwnBody(KeyPresser h, bool ignore)
        {
            if (ignore)
            {
                ignored.Clear();
                var roots = new HashSet<Transform> { h.transform.root };
                if (avatar) roots.Add(avatar.transform.root);
                foreach (var r in roots)
                    foreach (var pc in r.GetComponentsInChildren<Collider>(true)) if (pc && !ignored.Contains(pc)) ignored.Add(pc);
            }
            foreach (var pc in ignored)
                foreach (var c in cols)
                    if (pc && c && pc != c) Physics.IgnoreCollision(c, pc, ignore);
            if (!ignore) ignored.Clear();
        }

        public void Release()
        {
            if (!holder) return;
            KeyPresser key = null;
            foreach (var kv in heldBy) if (kv.Value == this) key = kv.Key;
            if (key) { heldBy.Remove(key); SetHolding(key, false); key.Buzz(0.3f, 0.04f); }
            holder = null;
            foreach (var (go, layer) in layers) if (go) go.layer = layer;
            layers.Clear();
            IgnoreOwnBody(key, false);
            foreach (var c in cols) if (c) c.isTrigger = false;
            rb.isKinematic = false;
            rb.useGravity = hadGravity;
            rb.velocity = handVel;
            OnReleased?.Invoke(this);
        }

        // where the item should be so its grip sits in the mitten, handle along the mitten's up axis
        void HandPose(out Vector3 pos, out Quaternion rot)
        {
            Transform g = grip ? grip : transform;
            Quaternion gripRel = Quaternion.Inverse(transform.rotation) * g.rotation;
            Vector3 gripOffset = Vector3.Scale(transform.InverseTransformPoint(g.position), transform.lossyScale);
            rot = holder.rotation * Quaternion.Euler(holdRotation) * Quaternion.Inverse(gripRel);
            pos = holder.position - rot * gripOffset;
        }

        void FixedUpdate()
        {
            if (!holder) return;
            float dt = Mathf.Max(Time.fixedDeltaTime, 1e-4f);
            handVel = Vector3.Lerp(handVel, (holder.position - lastHandPos) / dt, 0.5f);
            lastHandPos = holder.position;

            HandPose(out var pos, out var rot);
            if (Vector3.Distance(rb.position, pos) > snapDistance * PlayerSize.Current)
            {
                // stuck behind something while the hand moved on: put it back in the hand
                rb.position = pos; rb.rotation = rot;
                rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                return;
            }
            // pull it to the hand by velocity, so the physics stops it at the floor and walls
            rb.velocity = (pos - rb.position) / dt;
            (rot * Quaternion.Inverse(rb.rotation)).ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            rb.angularVelocity = !float.IsNaN(axis.x) && !float.IsInfinity(axis.x) && Mathf.Abs(angle) > 0.01f ? axis * (angle * Mathf.Deg2Rad / dt) : Vector3.zero;
        }
    }
}
