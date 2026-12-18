// Snowman Imprection - Be the Monster controls (Input System)
// Reads the controllers for Be the Monster and puts the values in BtmInput, where the gameplay scripts read
// them (they live in the runtime assembly, which doesn't use the Input System directly).
//   Left stick   walk (joystick monsters)           no headset: W A S D
//   Right stick  smooth turn (joystick monsters)    no headset: Q / E
//   X            jump (joystick monsters)           no headset: Space
//   A            the monster's ability: tap / hold   no headset: R (hold R to hold)
//   Both triggers wall crawl (Broodpincer)           no headset: hold C
//   B / Y        shapeshift (the flashlight button)  no headset: F
//   Grip         grab (the monster) / mitten         no headset: G (both hands)
//   no headset only: 1 / 2 / 3 = limb / head / body finisher while holding a survivor (there's no way to tear
//   two mouse hands apart)
// Build Game Scene puts it on the Be the Monster player.

using SnowmanImprection.BeTheMonster;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SnowmanImprection.Player
{
    [DefaultExecutionOrder(-90)]
    public class BtmInputReader : MonoBehaviour
    {
        InputActionMap map;
        InputAction leftStick, rightStick, jump, ability, shift, leftGrip, rightGrip, leftTrigger, rightTrigger;
        DesktopTestControls desktop;

        void Awake()
        {
            desktop = GetComponent<DesktopTestControls>();
            map = new InputActionMap("Be the Monster");
            leftStick = map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            leftStick.AddBinding("<XRController>{LeftHand}/{Primary2DAxis}");
            leftStick.AddBinding("<XRController>{LeftHand}/thumbstick");
            rightStick = map.AddAction("Turn", InputActionType.Value, expectedControlLayout: "Vector2");
            rightStick.AddBinding("<XRController>{RightHand}/{Primary2DAxis}");
            rightStick.AddBinding("<XRController>{RightHand}/thumbstick");
            jump = map.AddAction("Jump", InputActionType.Button);
            foreach (var b in MittenInput.LeftThumbBindings) jump.AddBinding(b); // X on Quest
            ability = map.AddAction("Ability", InputActionType.Button);
            foreach (var b in MittenInput.RightThumbBindings) ability.AddBinding(b); // A: under the flashlight button
            shift = map.AddAction("Shift", InputActionType.Button);
            foreach (var b in FlashlightInput.ToggleBindings) if (!b.StartsWith("<Keyboard>")) shift.AddBinding(b);
            leftGrip = map.AddAction("LeftGrip", InputActionType.Value, expectedControlLayout: "Axis");
            foreach (var b in MittenInput.LeftGripBindings) leftGrip.AddBinding(b);
            rightGrip = map.AddAction("RightGrip", InputActionType.Value, expectedControlLayout: "Axis");
            foreach (var b in MittenInput.RightGripBindings) rightGrip.AddBinding(b);
            leftTrigger = map.AddAction("LeftTrigger", InputActionType.Value, expectedControlLayout: "Axis");
            leftTrigger.AddBinding("<XRController>{LeftHand}/trigger");
            leftTrigger.AddBinding("<XRController>{LeftHand}/{Trigger}");
            rightTrigger = map.AddAction("RightTrigger", InputActionType.Value, expectedControlLayout: "Axis");
            rightTrigger.AddBinding("<XRController>{RightHand}/trigger");
            rightTrigger.AddBinding("<XRController>{RightHand}/{Trigger}");
        }

        void OnEnable() => map?.Enable();
        void OnDisable() => map?.Disable();
        void OnDestroy() => map?.Dispose();

        void Update()
        {
            BtmInput.Frame = Time.frameCount;
            Vector2 l = leftStick.ReadValue<Vector2>(), r = rightStick.ReadValue<Vector2>();
            bool j = jump.IsPressed();
            if (ability.WasPressedThisFrame()) BtmInput.AbilityFrame = Time.frameCount;
            bool held = ability.IsPressed();
            float lt = leftTrigger.ReadValue<float>(), rt = rightTrigger.ReadValue<float>();
            if (shift.WasPressedThisFrame()) BtmInput.ShiftFrame = Time.frameCount;
            float lg = leftGrip.ReadValue<float>(), rg = rightGrip.ReadValue<float>();

            if (desktop && desktop.Active)
            {
                var kb = Keyboard.current;
                if (kb != null)
                {
                    if (kb.wKey.isPressed) l.y += 1; if (kb.sKey.isPressed) l.y -= 1;
                    if (kb.dKey.isPressed) l.x += 1; if (kb.aKey.isPressed) l.x -= 1;
                    if (kb.eKey.isPressed) r.x += 1; if (kb.qKey.isPressed) r.x -= 1;
                    j |= kb.spaceKey.isPressed;
                    if (kb.gKey.isPressed) { lg = 1f; rg = 1f; }
                    if (kb.rKey.wasPressedThisFrame) BtmInput.AbilityFrame = Time.frameCount;
                    held |= kb.rKey.isPressed;
                    if (kb.cKey.isPressed) { lt = 1f; rt = 1f; }
                    if (kb.fKey.wasPressedThisFrame) BtmInput.ShiftFrame = Time.frameCount;
                    if (kb.digit1Key.wasPressedThisFrame) Finisher(ElimStyle.Limb);
                    if (kb.digit2Key.wasPressedThisFrame) Finisher(ElimStyle.Head);
                    if (kb.digit3Key.wasPressedThisFrame) Finisher(ElimStyle.Body);
                }
            }
            BtmInput.LeftStick = Vector2.ClampMagnitude(l, 1f);
            BtmInput.RightStick = Vector2.ClampMagnitude(r, 1f);
            BtmInput.Jump = j;
            BtmInput.LeftGrip = Mathf.Clamp01(lg);
            BtmInput.RightGrip = Mathf.Clamp01(rg);
            BtmInput.AbilityHeld = held;
            BtmInput.LeftTrigger = Mathf.Clamp01(lt);
            BtmInput.RightTrigger = Mathf.Clamp01(rt);
        }

        static void Finisher(ElimStyle s) { BtmInput.DebugFinisher = s; BtmInput.DebugFinisherPressed = true; }
    }
}
