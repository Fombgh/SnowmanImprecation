// Snowman Imprection - lobby computer
// One key of the lobby computer model (an object called Key_<something>). Touch it with a hand
// (KeyPresser) to press it. SnowmanOS adds this to every key when the game starts.

using UnityEngine;
using SnowmanImprection.Audio;

namespace SnowmanImprection.Lobby
{
    public class OSKey : MonoBehaviour
    {
        /// What the key does: a letter or digit, or one of the named keys below.
        public enum Kind { Character, Up, Down, Option1, Option2, Option3, Enter, Backspace }

        public Kind kind;
        public char character;
        public SnowmanOS os;
        [Tooltip("Seconds before the same key can be pressed again.")]
        public float cooldown = 0.25f;
        [Tooltip("How far the key sinks when pressed, in metres.")]
        public float pressDepth = 0.04f;
        [Range(0, 1)] public float clickVolume = 0.8f;

        float nextPress, pressedUntil;
        Vector3 restLocal, pressLocalOffset;

        /// Works out the key from its object name (Key_A, Key_7, Key_Up, Key_Option1, Key_Enter, Key_Backspace...).
        public static bool TryParse(string objectName, out Kind kind, out char ch)
        {
            kind = Kind.Character; ch = '\0';
            if (!objectName.StartsWith("Key_")) return false;
            string n = objectName.Substring(4);
            int dot = n.IndexOf('.'); if (dot >= 0) n = n.Substring(0, dot); // "Key_A.001" from duplicated objects
            switch (n)
            {
                case "Up": kind = Kind.Up; return true;
                case "Down": kind = Kind.Down; return true;
                case "Option1": kind = Kind.Option1; return true;
                case "Option2": kind = Kind.Option2; return true;
                case "Option3": kind = Kind.Option3; return true;
                case "Enter": kind = Kind.Enter; return true;
                case "Backspace": kind = Kind.Backspace; return true;
            }
            if (n.Length == 1 && char.IsLetterOrDigit(n[0])) { ch = char.ToUpperInvariant(n[0]); return true; }
            return false;
        }

        void Start()
        {
            var box = GetComponent<BoxCollider>();
            if (!box) box = gameObject.AddComponent<BoxCollider>(); // fits the keycap mesh
            box.isTrigger = true;
            // A key can't be part of the climbable world, or the hand would stop on top of it.
            foreach (var mc in GetComponents<MeshCollider>()) Destroy(mc);

            // The keycap sits on one side of its pivot: that side is "up" for this key.
            restLocal = transform.localPosition;
            Vector3 up = Vector3.up;
            var mf = GetComponent<MeshFilter>();
            if (mf && mf.sharedMesh)
            {
                Vector3 c = mf.sharedMesh.bounds.center;
                int ax = Mathf.Abs(c.x) > Mathf.Abs(c.y) ? (Mathf.Abs(c.x) > Mathf.Abs(c.z) ? 0 : 2) : (Mathf.Abs(c.y) > Mathf.Abs(c.z) ? 1 : 2);
                up = Vector3.zero; up[ax] = Mathf.Sign(c[ax]);
                // make the trigger a bit taller so a quick poke always registers
                box.center = mf.sharedMesh.bounds.center + up * mf.sharedMesh.bounds.extents[ax] * 0.5f;
                var size = mf.sharedMesh.bounds.size; size[ax] *= 1.5f; box.size = size;
            }
            Vector3 worldDown = -transform.TransformDirection(up).normalized * pressDepth;
            pressLocalOffset = transform.parent ? transform.parent.InverseTransformVector(worldDown) : worldDown;
        }

        void OnTriggerEnter(Collider other)
        {
            var hand = other.GetComponentInParent<KeyPresser>();
            if (!hand || Time.time < nextPress) return;
            Press(hand);
        }

        /// Presses the key (also callable from code or a test button).
        public void Press(KeyPresser hand = null)
        {
            nextPress = Time.time + cooldown;
            pressedUntil = Time.time + 0.15f;
            if (hand) hand.Buzz();
            // plastic click; the big keys (Enter, Backspace, options) sound a little deeper
            float pitch = (kind == Kind.Character || kind == Kind.Up || kind == Kind.Down ? 1.05f : 0.88f) * Random.Range(0.95f, 1.05f);
            GameSounds.PlayAt(GameSounds.Pick("Key_Click"), transform.position, clickVolume, 0.5f, 10f, pitch);
            if (os) os.OnKey(this);
        }

        void Update()
        {
            transform.localPosition = Time.time < pressedUntil ? restLocal + pressLocalOffset : restLocal;
        }
    }
}
