// Snowman Imprection - hand hits the ground
// A soft snow crunch, a rock knock or a wood thud when a mitten slaps a surface, louder the harder it
// hits. NetPlayer adds this to every player.
//
// Local player: watches Gorilla Locomotion's hand contacts. Other players: their headset sends which
// hands are touching in the pose flags (NetPlayer), so you hear other people climbing around too.

using UnityEngine;
using SnowmanImprection.Audio;
using SnowmanImprection.Net;

namespace SnowmanImprection.Player
{
    public class HandTapSounds : MonoBehaviour
    {
        [Range(0, 1)] public float volume = 0.8f;
        [Range(0, 1)] public float otherPlayersVolume = 0.7f;
        [Tooltip("Hand speed (m/s) for the loudest tap.")]
        public float loudSpeed = 3f;
        [Tooltip("Fewest seconds between two taps of the same hand.")]
        public float cooldown = 0.12f;
        public float minDistance = 0.6f;
        public float maxDistance = 14f;

        NetPlayer net;
        global::GorillaLocomotion.Player gorilla;
        readonly Hand left = new(), right = new();

        class Hand { public bool touching; public float next, speed; public Vector3 lastPos; public bool hasLast; }

        /// Bits 0/1 = left/right hand touching a surface (sent in NetPlayer's pose flags, shifted by 1).
        public byte TouchBits => (byte)((left.touching ? 1 : 0) | (right.touching ? 2 : 0));

        void Awake()
        {
            net = GetComponent<NetPlayer>();
            gorilla = GetComponent<global::GorillaLocomotion.Player>();
        }

        void Update()
        {
            if (net && !net.IsLocal)
            {
                byte bits = net.RemoteHandBits;
                Step(left, (bits & 1) != 0, net.leftHand, net.leftHand, otherPlayersVolume);
                Step(right, (bits & 2) != 0, net.rightHand, net.rightHand, otherPlayersVolume);
            }
            else if (gorilla)
            {
                Step(left, gorilla.wasLeftHandTouching, gorilla.leftHandTransform, gorilla.leftHandFollower, volume);
                Step(right, gorilla.wasRightHandTouching, gorilla.rightHandTransform, gorilla.rightHandFollower, volume);
            }
        }

        void Step(Hand h, bool touching, Transform tracked, Transform contact, float vol)
        {
            if (!tracked) return;
            Vector3 p = tracked.position;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            float v = h.hasLast ? Vector3.Distance(p, h.lastPos) / dt : 0f;
            if (v > 30f) v = 0f; // teleport
            h.speed = Mathf.Max(h.speed * Mathf.Exp(-dt * 12f), v); // recent peak speed
            h.lastPos = p; h.hasLast = true;

            if (touching && !h.touching && Time.time >= h.next)
            {
                h.next = Time.time + cooldown;
                float k = Mathf.Clamp01(h.speed / loudSpeed);
                if (k > 0.05f || net == null || !net.IsLocal)
                {
                    Vector3 at = contact ? contact.position : p;
                    var clip = GameSounds.Pick("Tap_" + SurfaceAt(at));
                    GameSounds.PlayAt(clip, at, vol * Mathf.Lerp(0.3f, 1f, k), minDistance, maxDistance, Random.Range(0.9f, 1.1f));
                }
            }
            h.touching = touching;
        }

        static readonly Collider[] hits = new Collider[8];

        /// "Snow", "Stone" or "Wood", guessed from the names of what the hand is touching.
        public static string SurfaceAt(Vector3 at)
        {
            int n = Physics.OverlapSphereNonAlloc(at, 0.2f, hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            int playerLayer = LayerMask.NameToLayer("Player");
            for (int i = 0; i < n; i++)
            {
                var c = hits[i];
                if (!c || c.gameObject.layer == playerLayer || c.attachedRigidbody) continue;
                string s = c.name;
                var r = c.GetComponent<Renderer>();
                if (r && r.sharedMaterial) s += " " + r.sharedMaterial.name;
                s = s.ToLowerInvariant();
                if (Has(s, "wood", "plank", "desk", "log", "bark", "table", "crate", "beam", "ladder", "shelf")) return "Wood";
                if (Has(s, "rock", "stone", "granite", "mine", "cliff", "crystal", "wall", "metal", "dirt", "cave", "ore", "shop")) return "Stone";
                return "Snow";
            }
            return "Snow";
        }

        static bool Has(string s, params string[] words)
        {
            foreach (var w in words) if (s.Contains(w)) return true;
            return false;
        }
    }
}
