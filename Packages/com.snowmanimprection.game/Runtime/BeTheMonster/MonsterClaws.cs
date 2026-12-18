// Snowman Imprection - Be the Monster: the monster's hands
// While you're the monster, your mittens become claws (Hoarclaw: four long ice talons) or pincers
// (Broodpincer: two hooked blades that close when you squeeze the grip). Everyone sees them exactly where
// your real hands are, so survivors can see a punch coming and the monster can see what it grabs.
// Made from a few primitives at runtime (no colliders), sized for the snowman scale.

using System;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public class MonsterClaws : MonoBehaviour
    {
        /// Grip 0..1 (closes the pincers / curls the talons).
        public Func<float> grip;
        Transform[] fingers = Array.Empty<Transform>();
        Quaternion[] open, closed;
        float shown;

        /// Builds claws on a hand. local = your own hands (sized by the scaled rig) or a remote player's.
        public static MonsterClaws Build(MonsterDefinition def, Transform hand, bool isLeft, bool local)
        {
            if (!hand || def == null) return null;
            var root = new GameObject(def.displayName + (isLeft ? " Left Claw" : " Right Claw"));
            root.layer = 2;
            root.transform.SetParent(hand, false);
            // real-size metres -> this parent's space
            float parentScale = Mathf.Max(0.0001f, hand.lossyScale.x);
            root.transform.localScale = Vector3.one * (Player.PlayerSize.Current / parentScale);
            var claws = root.AddComponent<MonsterClaws>();
            var main = BtmUi.Flat(def.clawColor);
            var dark = BtmUi.Flat(Color.Lerp(def.clawColor, Color.black, 0.6f));
            var accent = BtmUi.Flat(def.accent);
            float side = isLeft ? -1f : 1f;

            if (def.pincers)
            {
                // a chitin wrist and two hooked blades
                BtmUi.Shape(PrimitiveType.Sphere, root.transform, "Wrist", new Vector3(0, 0, -0.03f), new Vector3(0.13f, 0.11f, 0.17f), dark);
                var list = new System.Collections.Generic.List<Transform>();
                foreach (float up in new[] { 1f, -1f })
                {
                    var pivot = new GameObject(up > 0 ? "Upper Blade" : "Lower Blade").transform;
                    pivot.SetParent(root.transform, false);
                    pivot.localPosition = new Vector3(0, 0.03f * up, 0.05f);
                    BtmUi.Shape(PrimitiveType.Capsule, pivot, "Blade", new Vector3(0, 0.015f * up, 0.13f), new Vector3(0.035f, 0.13f, 0.035f), main)
                        .transform.localRotation = Quaternion.Euler(90f - 12f * up, 0, 0);
                    BtmUi.Shape(PrimitiveType.Capsule, pivot, "Hook", new Vector3(0, -0.02f * up, 0.25f), new Vector3(0.028f, 0.06f, 0.028f), accent)
                        .transform.localRotation = Quaternion.Euler(90f + 50f * up, 0, 0);
                    list.Add(pivot);
                }
                claws.fingers = list.ToArray();
                claws.open = new[] { Quaternion.Euler(-28f, 0, 0), Quaternion.Euler(28f, 0, 0) };
                claws.closed = new[] { Quaternion.Euler(6f, 0, 0), Quaternion.Euler(-6f, 0, 0) };
            }
            else
            {
                // an icy fist with four long talons
                BtmUi.Shape(PrimitiveType.Sphere, root.transform, "Palm", new Vector3(0, 0, 0), new Vector3(0.15f, 0.09f, 0.16f), dark);
                BtmUi.Shape(PrimitiveType.Sphere, root.transform, "Frost", new Vector3(0, 0.03f, -0.02f), new Vector3(0.11f, 0.06f, 0.12f), main);
                var list = new System.Collections.Generic.List<Transform>();
                for (int i = 0; i < 4; i++)
                {
                    float x = (-0.054f + 0.036f * i) * side;
                    var pivot = new GameObject("Talon" + i).transform;
                    pivot.SetParent(root.transform, false);
                    pivot.localPosition = new Vector3(x, 0.01f, 0.06f);
                    float len = i == 1 || i == 2 ? 0.2f : 0.16f;
                    BtmUi.Shape(PrimitiveType.Capsule, pivot, "Talon", new Vector3(0, 0, len * 0.5f), new Vector3(0.026f, len * 0.5f, 0.026f), main)
                        .transform.localRotation = Quaternion.Euler(90f, 0, 0);
                    BtmUi.Shape(PrimitiveType.Capsule, pivot, "Tip", new Vector3(0, -0.02f, len + 0.02f), new Vector3(0.016f, 0.035f, 0.016f), accent)
                        .transform.localRotation = Quaternion.Euler(140f, 0, 0);
                    list.Add(pivot);
                }
                // the thumb talon
                var thumb = new GameObject("Thumb").transform;
                thumb.SetParent(root.transform, false);
                thumb.localPosition = new Vector3(0.07f * -side, -0.02f, 0.02f);
                BtmUi.Shape(PrimitiveType.Capsule, thumb, "Talon", new Vector3(0, 0, 0.06f), new Vector3(0.024f, 0.06f, 0.024f), main)
                    .transform.localRotation = Quaternion.Euler(90f, 25f * side, 0);
                list.Add(thumb);
                claws.fingers = list.ToArray();
                claws.open = new Quaternion[list.Count];
                claws.closed = new Quaternion[list.Count];
                for (int i = 0; i < list.Count; i++) { claws.open[i] = Quaternion.Euler(-8f, 0, 0); claws.closed[i] = Quaternion.Euler(70f, 0, 0); }
            }
            claws.grip = local ? () => BtmInput.Grip(isLeft) : (Func<float>)null;
            claws.Update();
            return claws;
        }

        void Update()
        {
            float g = grip != null ? Mathf.Clamp01(grip()) : 0f;
            shown = Mathf.MoveTowards(shown, g, Time.deltaTime * 8f);
            for (int i = 0; i < fingers.Length; i++)
                if (fingers[i]) fingers[i].localRotation = Quaternion.Slerp(open[i], closed[i], shown);
        }
    }
}
