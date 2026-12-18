// Snowman Imprection - Be the Monster: the button panel next to a blast door
// A big mushroom button on a yellow-and-black panel. Press it with your mitten to close its door, press
// again to open it. Its light shows the door: green = open, red = closed, dark = destroyed. Survivors can use
// it during a round (anyone in the lobby phases, to try it); the monster can't, it has to break the door.
// The press goes to the round's host (BtmRound.PressDoor), which decides, so every headset agrees.

using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    [RequireComponent(typeof(PokeButton))]
    public class BlastDoorButton : MonoBehaviour
    {
        public BlastDoor door;
        [Tooltip("The light that shows the door's state.")]
        public Renderer stateLight;
        public TextMesh label;

        void Start()
        {
            var b = GetComponent<PokeButton>();
            b.clickSound = "Btm_DoorButton";
            b.cooldown = 0.8f;
            b.OnPress += Pressed;
            if (door) door.Register(this);
        }

        void Pressed()
        {
            var round = BtmRound.Instance;
            if (!round || !door) return;
            var me = round.Me;
            if (me != null && me.Role == BtmRole.Monster && round.State.InRound)
            {
                if (label) StartCoroutine(Say("BREAK IT"));
                return;
            }
            round.PressDoor(door.doorIndex);
        }

        System.Collections.IEnumerator Say(string s)
        {
            string was = label.text;
            label.text = s;
            yield return new WaitForSeconds(1f);
            label.text = was;
        }

        public void SetLight(Material m) { if (stateLight) stateLight.sharedMaterial = m; }
    }
}
