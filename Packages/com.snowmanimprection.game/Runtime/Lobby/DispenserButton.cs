// Snowman Imprection - one button on the shop TV (see DispenserScreen)
// Touch it with a mitten (KeyPresser) to press it. DispenserScreen makes these when the game starts.

using SnowmanImprection.Audio;
using UnityEngine;

namespace SnowmanImprection.Lobby
{
    /// One button on the dispenser's screen: touch it with a mitten (KeyPresser) to press it.
    public class DispenserButton : MonoBehaviour
    {
        public enum Kind { Previous, Next, Dispense, TabShop, TabSell, OpenSell, SellPocket }
        public DispenserScreen screen;
        public Kind kind;
        public Transform cap;
        public float cooldown = 0.4f;
        float nextPress, pressedUntil;
        Vector3 capRest;
        bool hasRest;

        void OnTriggerEnter(Collider other)
        {
            var hand = other.GetComponentInParent<KeyPresser>();
            if (!hand || Time.time < nextPress) return;
            hand.Buzz(0.5f, 0.05f);
            Press();
        }

        public void Press()
        {
            if (Time.time < nextPress) return;
            nextPress = Time.time + cooldown;
            pressedUntil = Time.time + 0.15f;
            GameSounds.PlayAt(GameSounds.Pick("Key_Click"), transform.position, 0.6f, 0.5f, 10f, kind == Kind.Dispense || kind == Kind.OpenSell ? 0.85f : 1.05f);
            if (screen) screen.Press(kind);
        }

        void Update()
        {
            if (!cap) return;
            if (!hasRest) { capRest = cap.localPosition; hasRest = true; }
            cap.localPosition = Time.time < pressedUntil ? capRest + Vector3.forward * 0.025f : capRest;
        }
    }
}
