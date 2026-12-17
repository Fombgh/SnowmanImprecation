// Snowman Imprection - things you can pick up (the shop's pickaxe)
// Put it on an object with a Collider and a Rigidbody. Touch it with a mitten and squeeze the grip
// to hold it; let go of the grip to drop it (it keeps the hand's speed, so you can throw it).
// The hands are the KeyPresser objects on the player (the mitten visuals); how closed each mitten is
// comes from the local SnowmanAvatar (MittenInput sets it from the grip buttons).
//
// While held it follows the hand and its collider is a trigger, so arm locomotion can't climb on it.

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
        [Tooltip("Squeeze above this to grab, below the release value to let go (0-1).")]
        [Range(0, 1)] public float grabAt = 0.6f, releaseAt = 0.3f;

        public bool IsHeld => holder != null;
        public bool IsHeldLeft { get; private set; }
        public event System.Action<Grabbable> OnGrabbed, OnReleased;

        static readonly List<Grabbable> all = new();
        static KeyPresser[] hands;
        static SnowmanAvatar avatar;
        static float nextLookup;
        static readonly Dictionary<KeyPresser, Grabbable> heldBy = new();

        Transform holder;
        Rigidbody rb;
        Collider[] cols;
        Vector3 lastHandPos; Vector3 handVel;
        readonly bool[] wasClosed = new bool[2];

        void Awake() { rb = GetComponent<Rigidbody>(); cols = GetComponentsInChildren<Collider>(true); }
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

        static float Squeeze(KeyPresser h) => avatar ? (h.isLeftHand ? avatar.LeftFingers : avatar.RightFingers) : 0f;

        void Update()
        {
            FindHands();
            if (hands == null) return;
            float size = PlayerSize.Current;
            foreach (var h in hands)
            {
                if (!h) continue;
                float sq = Squeeze(h);
                int side = h.isLeftHand ? 0 : 1;
                bool closed = sq >= grabAt, open = sq <= releaseAt;
                if (holder == h.transform)
                {
                    if (open) Release();
                }
                else if (closed && !wasClosed[side] && !heldBy.ContainsKey(h))
                {
                    // just squeezed: grab the nearest free item in reach
                    Vector3 p = h.transform.position;
                    float best = grabRadius * size; Grabbable pick = null;
                    foreach (var g in all)
                    {
                        if (g.IsHeld) continue;
                        float d = g.Distance(p);
                        if (d < best) { best = d; pick = g; }
                    }
                    if (pick == this) Grab(h);
                }
                if (closed) wasClosed[side] = true; else if (open) wasClosed[side] = false;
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
            holder = h.transform; IsHeldLeft = h.isLeftHand; heldBy[h] = this;
            rb.isKinematic = true;
            foreach (var c in cols) if (c) c.isTrigger = true;
            transform.SetParent(null, true);
            lastHandPos = holder.position; handVel = Vector3.zero;
            h.Buzz(0.6f, 0.06f);
            OnGrabbed?.Invoke(this);
        }

        public void Release()
        {
            KeyPresser key = null;
            foreach (var kv in heldBy) if (kv.Value == this) key = kv.Key;
            if (key) heldBy.Remove(key);
            holder = null;
            foreach (var c in cols) if (c) c.isTrigger = false;
            rb.isKinematic = false;
            rb.velocity = handVel;
            OnReleased?.Invoke(this);
        }

        void LateUpdate()
        {
            if (!holder) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            handVel = Vector3.Lerp(handVel, (holder.position - lastHandPos) / dt, 0.5f);
            lastHandPos = holder.position;
            // place the item so its grip sits in the mitten, handle along the mitten's up axis
            Quaternion rot = holder.rotation * Quaternion.Euler(holdRotation);
            Transform g = grip ? grip : transform;
            Quaternion gripRel = Quaternion.Inverse(transform.rotation) * g.rotation;
            Vector3 gripOffset = transform.InverseTransformPoint(g.position);
            transform.rotation = rot * Quaternion.Inverse(gripRel);
            transform.position = holder.position - transform.TransformVector(gripOffset);
        }
    }
}
