// Snowman Imprection - game mode pedestal
// The JOIN button on a ModePedestal. Touch it with a hand (KeyPresser) to press it.

using UnityEngine;

namespace SnowmanImprection.Lobby
{
    [RequireComponent(typeof(Collider))]
    public class PedestalButton : MonoBehaviour
    {
        public ModePedestal pedestal;
        [Tooltip("How far the button sinks when pressed, in metres.")]
        public float pressDepth = 0.05f;
        [Tooltip("Seconds before it can be pressed again.")]
        public float cooldown = 1f;

        float nextPress, pressedUntil;
        Vector3 restLocal;

        void Start()
        {
            GetComponent<Collider>().isTrigger = true; // hands go into it, they don't climb on it
            restLocal = transform.localPosition;
            if (!pedestal) pedestal = GetComponentInParent<ModePedestal>();
        }

        void OnTriggerEnter(Collider other)
        {
            var hand = other.GetComponentInParent<KeyPresser>();
            if (!hand || Time.time < nextPress) return;
            hand.Buzz(0.7f, 0.08f);
            Press();
        }

        public void Press()
        {
            nextPress = Time.time + cooldown;
            pressedUntil = Time.time + 0.3f;
            if (pedestal) pedestal.Join();
        }

        void Update()
        {
            // sinks along its own down (the button face points along its local up; its parent has scale 1)
            transform.localPosition = Time.time < pressedUntil ? restLocal - transform.localRotation * Vector3.up * pressDepth : restLocal;
        }
    }
}
