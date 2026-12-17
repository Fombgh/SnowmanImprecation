// Snowman Imprection - flashlight button
//   Quest 2 / 3 / 3S (Touch controllers):  B (right controller, top button)
//   Steam Frame (Frame controllers):       Y (right controller, top face button)
//   No headset (desktop test controls):    F
// Steam Frame's own layout needs Valve's OpenXR Utilities + the "Steam Frame Controller" profile
// (see MittenInput). Without it the Frame emulates Touch controllers and B is used.
// The Frame's right controller has A/B/X/Y, and its X is what the Input System calls
// "SecondaryButton", so the generic binding below is by name (secondaryButton), not by usage,
// to keep X from turning the light on.
//
// Put this on the local player and drag in the HeadFlashlight on the head camera. Leave the action
// empty for the built-in bindings, or point it at an action from your own Input Actions asset.

using UnityEngine;
using UnityEngine.InputSystem;

namespace SnowmanImprection.Player
{
    public class FlashlightInput : MonoBehaviour
    {
        public HeadFlashlight flashlight;

        [Header("Optional: your own action (leave empty for the defaults)")]
        public InputActionProperty toggle;

        public static readonly string[] ToggleBindings =
        {
            "<XRController>{RightHand}/secondaryButton",        // Quest: B (and other controllers' top button)
            "<SteamFrameController>{RightHand}/faceButtonTop",  // Steam Frame: Y
            "<Keyboard>/f",                                     // desktop testing
        };

        InputAction action;
        InputActionMap defaults;

        void Awake()
        {
            if (!flashlight) flashlight = GetComponentInChildren<HeadFlashlight>();
            if (toggle.action != null && (toggle.reference != null || toggle.action.bindings.Count > 0))
                action = toggle.action;
            else
            {
                defaults = new InputActionMap("Flashlight (defaults)");
                action = defaults.AddAction("ToggleFlashlight", InputActionType.Button);
                foreach (var b in ToggleBindings) action.AddBinding(b);
            }
        }

        void OnEnable()
        {
            action.performed += OnToggle;
            if (!action.enabled) action.Enable();
        }

        void OnDisable()
        {
            action.performed -= OnToggle;
            defaults?.Disable();
        }

        void OnDestroy() => defaults?.Dispose();

        void OnToggle(InputAction.CallbackContext _)
        {
            if (flashlight && isActiveAndEnabled) flashlight.Toggle();
        }
    }
}
