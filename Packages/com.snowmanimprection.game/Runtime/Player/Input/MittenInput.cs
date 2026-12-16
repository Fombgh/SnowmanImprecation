// Snowman Imprection - mitten controls (Input System)
// Grip closes the mitten (fingers) - analog, so a half squeeze is a half-closed mitten.
// Thumbs:
//   Quest 2 / 3 / 3S (Touch controllers):  X closes the left thumb,      A closes the right thumb.
//   Steam Frame (Frame controllers):       D-pad down closes the left thumb, A closes the right thumb.
// On both, these are the controller's bottom face button, which the Input System calls
// "PrimaryButton", so the generic binding covers other OpenXR controllers too.
// For Steam Frame's own layout (D-pad on the left controller) install Valve's OpenXR Utilities
// (https://github.com/ValveSoftware/Unity.git?path=com.valvesoftware.openxr.utils) and enable the
// "Steam Frame Controller" interaction profile. Without it the Frame emulates Touch controllers and
// the Quest bindings are used.
//
// Put this next to SnowmanAvatar on the LOCAL player's model. Leave the action fields empty to use
// the built-in bindings below, or point them at actions from your own Input Actions asset.

using UnityEngine;
using UnityEngine.InputSystem;

namespace SnowmanImprection.Player
{
    [RequireComponent(typeof(SnowmanAvatar))]
    [DefaultExecutionOrder(100)]
    public class MittenInput : MonoBehaviour
    {
        [Header("Optional: your own actions (leave empty for the defaults)")]
        public InputActionProperty leftGrip;
        public InputActionProperty rightGrip;
        public InputActionProperty leftThumb;
        public InputActionProperty rightThumb;

        [Header("Feel")]
        [Tooltip("Grip below this counts as fully open.")]
        [Range(0, 0.5f)] public float gripDeadzone = 0.05f;
        [Tooltip("Grip above this counts as fully closed.")]
        [Range(0.5f, 1)] public float gripFull = 0.9f;

        SnowmanAvatar avatar;
        InputAction lg, rg, lt, rt;
        InputActionMap defaults;

        public static readonly string[] LeftGripBindings = { "<XRController>{LeftHand}/grip" };
        public static readonly string[] RightGripBindings = { "<XRController>{RightHand}/grip" };
        public static readonly string[] LeftThumbBindings =
        {
            "<OculusTouchController>{LeftHand}/primaryButton",   // Quest: X
            "<SteamFrameController>{LeftHand}/faceButtonBottom", // Steam Frame: D-pad down
            "<XRController>{LeftHand}/{PrimaryButton}",          // anything else
        };
        public static readonly string[] RightThumbBindings =
        {
            "<OculusTouchController>{RightHand}/primaryButton",  // Quest: A
            "<SteamFrameController>{RightHand}/faceButtonBottom",// Steam Frame: A
            "<XRController>{RightHand}/{PrimaryButton}",
        };

        void Awake()
        {
            avatar = GetComponent<SnowmanAvatar>();
            defaults = new InputActionMap("Mittens (defaults)");
            lg = Pick(leftGrip, "LeftGrip", InputActionType.Value, LeftGripBindings);
            rg = Pick(rightGrip, "RightGrip", InputActionType.Value, RightGripBindings);
            lt = Pick(leftThumb, "LeftThumb", InputActionType.Button, LeftThumbBindings);
            rt = Pick(rightThumb, "RightThumb", InputActionType.Button, RightThumbBindings);
        }

        InputAction Pick(InputActionProperty prop, string name, InputActionType type, string[] bindings)
        {
            if (prop.action != null && (prop.reference != null || prop.action.bindings.Count > 0))
                return prop.action;
            var a = defaults.AddAction(name, type, expectedControlLayout: type == InputActionType.Value ? "Axis" : "Button");
            foreach (var b in bindings) a.AddBinding(b);
            return a;
        }

        void OnEnable()
        {
            defaults?.Enable();
            foreach (var a in new[] { lg, rg, lt, rt })
                if (a != null && !a.enabled) a.Enable();
        }

        void OnDisable() => defaults?.Disable();

        void OnDestroy() => defaults?.Dispose();

        void Update()
        {
            avatar.SetMittens(Grip(lg), Button(lt), Grip(rg), Button(rt));
        }

        float Grip(InputAction a)
        {
            float v = a != null ? a.ReadValue<float>() : 0f;
            return Mathf.Clamp01(Mathf.InverseLerp(gripDeadzone, gripFull, v));
        }

        static float Button(InputAction a) => a != null && a.IsPressed() ? 1f : 0f;
    }
}
