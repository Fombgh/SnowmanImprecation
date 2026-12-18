// Snowman Imprection - Be the Monster: a button you press with your mitten
// Any button in this mode (PLAY, SELECT, VOTE, the blast door buttons): touch it with a hand (KeyPresser)
// and it sinks in, clicks, buzzes the controller and runs onPress. A short cooldown stops one touch
// counting twice. Made in code by the menus, or in the scene by Build Game Scene (door buttons).

using System;
using SnowmanImprection.Audio;
using SnowmanImprection.Lobby;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    [RequireComponent(typeof(Collider))]
    public class PokeButton : MonoBehaviour
    {
        [Tooltip("The part that sinks in and changes colour (a child). Empty = this object.")]
        public Transform cap;
        public float pressDepth = 0.035f;
        public float cooldown = 0.5f;
        public TextMesh label;
        public string clickSound = "Key_Click";

        public event Action OnPress;

        Vector3 capRest;
        float nextPress, pressedUntil;
        Renderer capRenderer;

        void Awake()
        {
            var c = GetComponent<Collider>();
            c.isTrigger = true; // hands go into it instead of climbing on it
            gameObject.layer = 2;
            if (!cap) cap = transform;
            capRest = cap.localPosition;
            capRenderer = cap.GetComponent<Renderer>();
        }

        void OnTriggerEnter(Collider other)
        {
            var hand = other.GetComponentInParent<KeyPresser>();
            if (!hand || Time.time < nextPress) return;
            hand.Buzz(0.6f, 0.06f);
            Press();
        }

        /// Presses it (also callable from code / tests).
        public void Press()
        {
            if (Time.time < nextPress) return;
            nextPress = Time.time + cooldown;
            pressedUntil = Time.time + 0.18f;
            var clip = GameSounds.Pick(clickSound);
            if (!clip) clip = GameSounds.Get(clickSound);
            GameSounds.PlayAt(clip, transform.position, 0.8f, 1f, 10f);
            OnPress?.Invoke();
        }

        public void SetColor(Color c) { if (capRenderer) capRenderer.sharedMaterial = BtmUi.Flat(c); }
        public void SetLabel(string s) { if (label && label.text != s) label.text = s; }

        void Update()
        {
            if (cap == transform) return;
            cap.localPosition = Time.time < pressedUntil ? capRest - Vector3.forward * pressDepth : capRest;
        }

        /// A button panel facing the parent's +Z: a dark backing, a coloured cap with a label, and a trigger
        /// that reaches a little in front of it. width/height in metres (parent space).
        public static PokeButton Create(Transform parent, string name, Vector3 localPos, float width, float height, Color color, string text, float letter = 0f)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            BtmUi.Shape(PrimitiveType.Cube, root.transform, "Backing", new Vector3(0, 0, -0.01f), new Vector3(width + 0.03f, height + 0.03f, 0.02f), BtmUi.Flat(new Color(0.04f, 0.04f, 0.05f)));
            var cap = BtmUi.Shape(PrimitiveType.Cube, root.transform, "Cap", new Vector3(0, 0, 0.02f), new Vector3(width, height, 0.04f), BtmUi.Flat(color));
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0, 0, 0.05f);
            box.size = new Vector3(width, height, 0.1f);
            var b = root.AddComponent<PokeButton>();
            b.cap = cap.transform;
            b.capRest = cap.transform.localPosition;
            b.capRenderer = cap.GetComponent<Renderer>();
            var t = BtmUi.Text(cap.transform, "Label", text, new Vector3(0, 0, 0.6f), 1f, Color.white);
            // the cap is scaled; undo it so letters keep their shape
            t.transform.localScale = new Vector3(1f / width, 1f / height, 1f) * (letter > 0f ? letter : height * 0.45f);
            b.label = t;
            return b;
        }
    }
}
