// Snowman Imprection - head flashlight
// A spot light on the head that points wherever you look, like a flashlight strapped to your face.
// Toggle it with B on Quest or Y on Steam Frame (FlashlightInput does that), or call Toggle().
//
//  Local:  put on the head camera. NetPlayer sends on/off to everyone else (1 byte on the pose).
//  Remote: put on the remote player's Head. NetPlayer turns it on and off from what it receives,
//          so you see other players' flashlights too.
//
// Performance: shadows are off by default (cheap on Quest). Turning them on lets the beam cast
// shadows on PC; Quest builds always skip them. Intensity is capped at 20 (the project's light rule).

using UnityEngine;

namespace SnowmanImprection.Player
{
    [DisallowMultipleComponent]
    public class HeadFlashlight : MonoBehaviour
    {
        public const float MaxIntensity = 20f;

        [Header("Beam")]
        [Range(0, MaxIntensity)] public float intensity = 6f;
        [Tooltip("How far the beam reaches, in metres.")]
        public float range = 25f;
        [Tooltip("Full cone angle of the beam.")]
        [Range(5, 120)] public float spotAngle = 50f;
        [Tooltip("Bright centre of the beam (URP / HDRP use it; built-in ignores it).")]
        [Range(1, 120)] public float innerSpotAngle = 25f;
        public Color color = new Color(1f, 0.95f, 0.82f);
        [Tooltip("Where the light sits, from the head: a little in front so it isn't inside your own snowman head.")]
        public Vector3 offset = new Vector3(0f, -0.05f, 0.25f);

        [Header("Performance")]
        [Tooltip("Shadows from the beam on PC. Always off on Quest.")]
        public bool shadowsOnPC = false;

        [Header("Sound (optional)")]
        public AudioClip clickSound;
        [Range(0, 1)] public float clickVolume = 0.6f;

        [Tooltip("Starts switched on.")]
        [SerializeField] bool startOn = false;

        Light beam;
        bool on;

        /// True while the flashlight is shining. Setting it plays the click if it changed.
        public bool On
        {
            get => on;
            set
            {
                if (on == value && beam) return;
                bool changed = on != value;
                on = value;
                EnsureLight();
                beam.enabled = on;
                if (changed && clickSound) AudioSource.PlayClipAtPoint(clickSound, transform.position, clickVolume);
            }
        }

        public void Toggle() => On = !On;

        void Awake()
        {
            EnsureLight();
            on = startOn;
            beam.enabled = on;
        }

        void OnValidate()
        {
            intensity = Mathf.Clamp(intensity, 0f, MaxIntensity);
            innerSpotAngle = Mathf.Min(innerSpotAngle, spotAngle);
            if (beam) Apply();
        }

        void EnsureLight()
        {
            if (beam) return;
            var t = transform.Find("Flashlight Beam");
            if (!t)
            {
                t = new GameObject("Flashlight Beam").transform;
                t.SetParent(transform, false);
            }
            beam = t.GetComponent<Light>();
            if (!beam) beam = t.gameObject.AddComponent<Light>();
            Apply();
        }

        void Apply()
        {
            beam.transform.localPosition = offset;
            beam.transform.localRotation = Quaternion.identity; // looks down the head's forward
            beam.type = LightType.Spot;
            beam.intensity = Mathf.Min(intensity, MaxIntensity);
            beam.range = range;
            beam.spotAngle = spotAngle;
            beam.innerSpotAngle = Mathf.Min(innerSpotAngle, spotAngle);
            beam.color = color;
            beam.renderMode = LightRenderMode.ForcePixel; // a flashlight looks wrong as a vertex light
#if UNITY_ANDROID && !UNITY_EDITOR
            beam.shadows = LightShadows.None;
#else
            beam.shadows = shadowsOnPC ? LightShadows.Soft : LightShadows.None;
#endif
        }
    }
}
