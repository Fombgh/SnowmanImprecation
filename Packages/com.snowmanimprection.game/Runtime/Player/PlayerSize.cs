// Snowman Imprection - player size
// Makes you (and every other snowman) bigger compared to the world. Put it on the Player object
// (the one with ArmLocomotion). The headset, hands and snowman all scale together, so at 1.8 the
// map feels 1.8x smaller. Arm-locomotion reach and jump speeds scale with it.
// Remote snowmen use the same size, so set it once here.

using SnowmanImprection.Locomotion;
using UnityEngine;

namespace SnowmanImprection.Player
{
    [DefaultExecutionOrder(-60)] // before ArmLocomotion (-50) and SnowmanAvatar
    public class PlayerSize : MonoBehaviour
    {
        [Tooltip("1 = real-world size. Bigger = you are bigger compared to the map.")]
        [Range(0.5f, 4f)] public float size = 1.8f;

        /// The size every snowman in this game uses (remote players read it too).
        public static float Current { get; private set; } = 1f;

        void Awake()
        {
            Current = size;
            transform.localScale = Vector3.one * size;
            var loco = GetComponent<ArmLocomotion>();
            if (loco)
            {
                // headRadius is a collider radius in local space, so the transform scale already covers it.
                loco.handRadius *= size;
                loco.maxArmLength *= size;
                loco.minJumpSpeed *= size;
                loco.maxJumpSpeed *= size;
            }
            var gorilla = GetComponent<GorillaLocomotion.Player>();
            if (gorilla)
            {
                // Another Axiom's numbers are in metres for a real-size player; colliders scale with the transform.
                gorilla.maxArmLength *= size;
                gorilla.unStickDistance *= size;
                gorilla.stuckReleaseDistance *= size;
                gorilla.minimumRaycastDistance *= size;
                gorilla.velocityLimit *= size;
                gorilla.maxJumpSpeed *= size;
                gorilla.InitializeValues();
            }
        }

        void OnValidate()
        {
            if (!Application.isPlaying) transform.localScale = Vector3.one * size; // preview in the editor
        }
    }
}
