// Snowman Imprection - desktop test controls
// Lets you press Play and walk around without a headset. If no headset is running 3 seconds
// after Play starts, the keyboard and mouse take over the head and both hands:
//   Click the Game view   lock the mouse (Esc unlocks it)
//   Mouse                 look around
//   W A S D               walk (hold Shift to run), Space jumps
//   Left / Right mouse    push the left / right mitten forward (press computer keys, grab walls)
//   Mouse wheel           how far the mittens reach
//   G                     close both mittens (fist)
//   F                     head flashlight on/off (B on Quest, Y on Steam Frame; see FlashlightInput)
// With a hand pressed against something, moving the mouse moves you, like arm locomotion in VR.
// With a headset (Quest Link, Air Link, Steam Link or SteamVR) this does nothing.

using System.Collections.Generic;
using SnowmanImprection.Locomotion;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace SnowmanImprection.Player
{
    [DefaultExecutionOrder(-40)] // after ArmLocomotion (-50) so walking only applies when no hand is holding on
    [RequireComponent(typeof(ArmLocomotion))]
    public class DesktopTestControls : MonoBehaviour
    {
        public enum Mode { WhenNoHeadset, Always, Never }

        public Mode mode = Mode.WhenNoHeadset;
        [Tooltip("Seconds after Play to wait for a headset before switching to desktop controls.")]
        public float headsetWait = 3f;

        [Header("Moving (real-size metres; Player Size scales them)")]
        public float walkSpeed = 2.2f;
        public float runMultiplier = 2.2f;
        public float jumpSpeed = 3.2f;
        [Tooltip("How high the head floats above the ground while walking.")]
        public float standHeight = 1.15f;

        [Header("Looking")]
        public float mouseSensitivity = 0.1f;
        [Tooltip("Head height inside the rig (like a standing player).")]
        public float eyeHeight = 1.6f;

        [Header("Mittens")]
        public float handReach = 0.75f;

        public bool Active { get; private set; }

        ArmLocomotion loco;
        Rigidbody body;
        SnowmanAvatar avatar;
        float decideAt, yaw, pitch, leftExt, rightExt;
        bool jumpQueued;
        static readonly List<XRDisplaySubsystem> displays = new();

        void Start()
        {
            loco = GetComponent<ArmLocomotion>();
            body = GetComponent<Rigidbody>();
            avatar = GetComponentInChildren<SnowmanAvatar>();
            decideAt = Time.unscaledTime + headsetWait;
            if (mode == Mode.Always) Activate();
        }

        public static bool HeadsetRunning()
        {
#pragma warning disable CS0618
            SubsystemManager.GetInstances(displays);
#pragma warning restore CS0618
            foreach (var d in displays) if (d.running) return true;
            return false;
        }

        void Activate()
        {
            if (Active || !loco || !loco.head || !loco.leftController || !loco.rightController) return;
            Active = true;
            foreach (var t in new[] { loco.head, loco.leftController, loco.rightController })
                foreach (var b in t.GetComponents<Behaviour>())
                    if (b.GetType().Name == "TrackedPoseDriver") b.enabled = false; // nothing to track
            loco.head.localPosition = new Vector3(0, eyeHeight, 0);
            loco.head.localRotation = Quaternion.identity;
            yaw = pitch = 0f;
            Debug.Log("[Snowman] No headset found, so desktop test controls are on: click the Game view, mouse looks, " +
                      "WASD walks, Space jumps, left/right mouse push the mittens forward, mouse wheel = reach, G = fist, Esc frees the mouse.");
        }

        /// A headset started after all (e.g. SteamVR was still starting): hand control back to it.
        void Deactivate()
        {
            Active = false;
            foreach (var t in new[] { loco.head, loco.leftController, loco.rightController })
                foreach (var b in t.GetComponents<Behaviour>())
                    if (b.GetType().Name == "TrackedPoseDriver") b.enabled = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Debug.Log("[Snowman] Headset found, desktop test controls are off.");
        }

        void Update()
        {
            if (!Active)
            {
                if (mode == Mode.WhenNoHeadset && Time.unscaledTime > decideAt && decideAt > 0f)
                {
                    decideAt = -1f;
                    if (!HeadsetRunning()) Activate();
                }
                if (!Active) return;
            }
            if (mode == Mode.WhenNoHeadset && Time.frameCount % 30 == 0 && HeadsetRunning()) { Deactivate(); return; }

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            float dt = Time.deltaTime;

            // ---- mouse lock + look
            if (mouse != null)
            {
                if (Cursor.lockState != CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame && MouseInGameView(mouse))
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    Vector2 d = mouse.delta.ReadValue() * mouseSensitivity;
                    yaw += d.x;
                    pitch = Mathf.Clamp(pitch - d.y, -85f, 85f);
                }
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) handReach = Mathf.Clamp(handReach + Mathf.Sign(scroll) * 0.05f, 0.4f, 1.4f);
            }
            if (kb != null && kb.escapeKey.wasPressedThisFrame) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            loco.head.localPosition = new Vector3(0, eyeHeight, 0);
            loco.head.localRotation = Quaternion.Euler(pitch, yaw, 0);

            // ---- mittens
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            bool leftHeld = locked && mouse != null && mouse.leftButton.isPressed;
            bool rightHeld = locked && mouse != null && mouse.rightButton.isPressed;
            leftExt = Mathf.MoveTowards(leftExt, leftHeld ? 1f : 0f, dt * 5f);
            rightExt = Mathf.MoveTowards(rightExt, rightHeld ? 1f : 0f, dt * 5f);
            PlaceHand(loco.leftController, -1f, leftExt);
            PlaceHand(loco.rightController, 1f, rightExt);
            if (kb != null && kb.spaceKey.wasPressedThisFrame) jumpQueued = true;
        }

        void LateUpdate()
        {
            // after MittenInput (which reads the absent controllers as "open")
            var kb = Keyboard.current;
            if (Active && avatar && kb != null && kb.gKey.isPressed) avatar.SetMittens(1f, 1f, 1f, 1f);
        }

        void PlaceHand(Transform controller, float side, float ext)
        {
            var rest = new Vector3(0.28f * side, -0.45f, 0.35f);
            var reach = new Vector3(0.12f * side, -0.12f, handReach);
            var local = Vector3.Lerp(rest, reach, Mathf.SmoothStep(0f, 1f, ext));
            controller.localPosition = loco.head.localPosition + loco.head.localRotation * local;
            controller.localRotation = loco.head.localRotation;
        }

        void FixedUpdate()
        {
            // a hand is holding on: arm locomotion moves you. A game mode can also take over (LocomotionOverride).
            if (!Active || loco.AnyTouching || LocomotionOverride.DesktopWalkingBlocked) { jumpQueued = false; return; }

            var kb = Keyboard.current;
            float size = transform.lossyScale.y;
            Vector2 input = Vector2.zero;
            bool run = false;
            if (kb != null)
            {
                if (kb.wKey.isPressed) input.y += 1;
                if (kb.sKey.isPressed) input.y -= 1;
                if (kb.dKey.isPressed) input.x += 1;
                if (kb.aKey.isPressed) input.x -= 1;
                run = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            }
            if (input.sqrMagnitude > 1f) input.Normalize();

            var flatYaw = Quaternion.Euler(0, loco.head.eulerAngles.y, 0);
            Vector3 move = flatYaw * new Vector3(input.x, 0, input.y) * walkSpeed * size * (run ? runMultiplier : 1f);

            Vector3 v = GetVelocity();
            v.x = move.x; v.z = move.z;

            // "legs": keep the head standHeight above the ground while walking
            Vector3 headPos = loco.head.position;
            float stand = standHeight * size;
            bool grounded = Physics.Raycast(headPos, Vector3.down, out RaycastHit hit, stand + 0.35f * size,
                loco.climbableLayers, QueryTriggerInteraction.Ignore);
            if (grounded && v.y <= 0.5f * size)
            {
                float wantY = hit.point.y + stand;
                v.y = Mathf.Clamp((wantY - headPos.y) * 10f, -3f * size, 3f * size) - Physics.gravity.y * Time.fixedDeltaTime;
                if (jumpQueued) v.y = jumpSpeed * size;
            }
            jumpQueued = false;
            SetVelocity(v);
        }

        Vector3 GetVelocity()
        {
#if UNITY_6000_0_OR_NEWER
            return body.linearVelocity;
#else
            return body.velocity;
#endif
        }

        void SetVelocity(Vector3 v)
        {
#if UNITY_6000_0_OR_NEWER
            body.linearVelocity = v;
#else
            body.velocity = v;
#endif
        }

        static bool MouseInGameView(Mouse mouse)
        {
            var p = mouse.position.ReadValue();
            return p.x >= 0 && p.y >= 0 && p.x <= Screen.width && p.y <= Screen.height;
        }

        void OnDisable()
        {
            if (!Active) return;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
