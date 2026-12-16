// Snowman Imprection - lobby computer
// One key on the lobby computer's keyboard. Press it by touching it with a hand (KeyPresser).

using UnityEngine;

namespace SnowmanImprection.Lobby
{
    [RequireComponent(typeof(BoxCollider))]
    public class ComputerKey : MonoBehaviour
    {
        public enum Action { Character, Backspace, Join, QuickJoin, Leave, ToggleMic, MicDown, MicUp, VoiceDown, VoiceUp }

        public Action action;
        public char character;
        public LobbyComputer computer;
        [Tooltip("Seconds before the same key can be pressed again.")]
        public float cooldown = 0.25f;

        float nextPress;
        Vector3 restPos;
        float pressedUntil;

        void Awake()
        {
            GetComponent<BoxCollider>().isTrigger = true;
            restPos = transform.localPosition;
        }

        void OnTriggerEnter(Collider other)
        {
            var hand = other.GetComponent<KeyPresser>();
            if (!hand || Time.time < nextPress) return;
            nextPress = Time.time + cooldown;
            pressedUntil = Time.time + 0.12f;
            hand.Buzz();
            if (computer) computer.Press(this);
        }

        void Update()
        {
            // little press-down animation
            transform.localPosition = Time.time < pressedUntil ? restPos + Vector3.down * 0.01f : restPos;
        }
    }
}
