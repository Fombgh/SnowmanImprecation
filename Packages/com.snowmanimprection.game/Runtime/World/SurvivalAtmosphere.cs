// Snowman Imprection - light and fog that change with where you are (Survival map)
// One night look for the whole map made the caves flat and grey (the moon lit them through the rock) and
// the forest murky. This blends between a look per area as you walk between them (over a couple of seconds):
//   Forest: cold moonlight, blue sky light from above, pale snow light from below, light blue mist.
//   Mines:  no moonlight underground, a dim warm ambient so the rock shows, thick dark dust, and a soft
//           warm glow around you (like your eyes getting used to the dark), so walls near you read.
//   Boss areas (arena, crystal cave): cold purple-blue. Lobby: warm and clear.
// Which area you're in comes from AreaAmbience (the map piece under your head). Every value is editable.
// Build Game Scene puts it in the Survival scene with the moonlight.

using SnowmanImprection.Audio;
using UnityEngine;

namespace SnowmanImprection.World
{
    public class SurvivalAtmosphere : MonoBehaviour
    {
        [System.Serializable]
        public class Look
        {
            public Color sky = new Color(0.16f, 0.2f, 0.3f);
            public Color equator = new Color(0.1f, 0.12f, 0.17f);
            public Color ground = new Color(0.14f, 0.16f, 0.2f);
            public Color fog = new Color(0.05f, 0.07f, 0.11f);
            [Min(0f)] public float fogDensity = 0.01f;
            [Tooltip("Moonlight strength in this area (1 = the Moon Intensity below).")]
            [Range(0f, 1.5f)] public float moon = 1f;
            [Tooltip("Soft light around you (0 = off).")]
            [Min(0f)] public float glow = 0f;
            public Color glowColor = new Color(1f, 0.75f, 0.5f);
        }

        public Light moon;
        [Min(0f)] public float moonIntensity = 0.55f;
        [Tooltip("Range of the glow around you in dark areas (metres, before player size).")]
        [Min(1f)] public float glowRange = 9f;
        [Min(0.05f)] public float blendSeconds = 2f;
        [Min(0.05f)] public float checkEvery = 0.25f;

        public Look forest = new Look
        {
            sky = new Color(0.2f, 0.26f, 0.42f), equator = new Color(0.13f, 0.16f, 0.24f), ground = new Color(0.2f, 0.22f, 0.27f),
            fog = new Color(0.07f, 0.1f, 0.16f), fogDensity = 0.011f, moon = 1f, glow = 0f,
        };
        public Look mines = new Look
        {
            sky = new Color(0.16f, 0.13f, 0.11f), equator = new Color(0.12f, 0.1f, 0.085f), ground = new Color(0.09f, 0.075f, 0.065f),
            fog = new Color(0.025f, 0.02f, 0.017f), fogDensity = 0.03f, moon = 0f, glow = 0.9f, glowColor = new Color(1f, 0.78f, 0.55f),
        };
        public Look boss = new Look
        {
            sky = new Color(0.16f, 0.12f, 0.24f), equator = new Color(0.1f, 0.08f, 0.16f), ground = new Color(0.07f, 0.06f, 0.1f),
            fog = new Color(0.04f, 0.03f, 0.07f), fogDensity = 0.012f, moon = 0f, glow = 0.6f, glowColor = new Color(0.75f, 0.7f, 1f),
        };
        public Look lobby = new Look
        {
            sky = new Color(0.24f, 0.2f, 0.17f), equator = new Color(0.18f, 0.15f, 0.12f), ground = new Color(0.12f, 0.1f, 0.08f),
            fog = new Color(0.06f, 0.07f, 0.1f), fogDensity = 0.004f, moon = 0.8f, glow = 0f,
        };

        public AreaAmbience.Area Current { get; private set; } = AreaAmbience.Area.Forest;

        Look now;
        Light glowLight;
        Transform head;
        float nextCheck;
        int mask;

        void Start()
        {
            if (!moon) moon = RenderSettings.sun;
            now = Copy(forest);
            mask = Physics.DefaultRaycastLayers;
            foreach (var n in new[] { "Player", "PlayerBody", "Monster" }) { int l = LayerMask.NameToLayer(n); if (l >= 0) mask &= ~(1 << l); }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            Apply(1f);
        }

        void Update()
        {
            if (!head || !head.gameObject.activeInHierarchy)
            {
                var cam = Camera.main;
                head = cam ? cam.transform : null;
                if (!head) return;
            }
            if (Time.time >= nextCheck)
            {
                nextCheck = Time.time + checkEvery;
                var a = AreaAmbience.AreaAt(head.position, mask);
                if (a != AreaAmbience.Area.Unknown) Current = a;
            }
            Apply(1f - Mathf.Exp(-Time.deltaTime * 3f / blendSeconds));
        }

        Look Target => Current switch
        {
            AreaAmbience.Area.Mines => mines,
            AreaAmbience.Area.Boss => boss,
            AreaAmbience.Area.Lobby => lobby,
            _ => forest,
        };

        void Apply(float k)
        {
            var t = Target;
            now.sky = Color.Lerp(now.sky, t.sky, k);
            now.equator = Color.Lerp(now.equator, t.equator, k);
            now.ground = Color.Lerp(now.ground, t.ground, k);
            now.fog = Color.Lerp(now.fog, t.fog, k);
            now.fogDensity = Mathf.Lerp(now.fogDensity, t.fogDensity, k);
            now.moon = Mathf.Lerp(now.moon, t.moon, k);
            now.glow = Mathf.Lerp(now.glow, t.glow, k);
            now.glowColor = Color.Lerp(now.glowColor, t.glowColor, k);

            RenderSettings.ambientSkyColor = now.sky;
            RenderSettings.ambientEquatorColor = now.equator;
            RenderSettings.ambientGroundColor = now.ground;
            RenderSettings.fogColor = now.fog;
            RenderSettings.fogDensity = now.fogDensity;
            if (moon)
            {
                moon.intensity = Mathf.Min(20f, moonIntensity * now.moon);
                moon.enabled = moon.intensity > 0.005f;
            }
            var cam = head ? head.GetComponent<Camera>() : null;
            if (cam && cam.clearFlags == CameraClearFlags.SolidColor && cam.cullingMask != 0 && !Jumpscaring(cam)) cam.backgroundColor = now.fog;
            UpdateGlow();
        }

        // the black-background jumpscares draw one layer on pure black: leave their background alone
        static bool Jumpscaring(Camera cam) => cam.backgroundColor == Color.black && (cam.cullingMask & (cam.cullingMask - 1)) == 0;

        void UpdateGlow()
        {
            if (!head) return;
            if (!glowLight)
            {
                var go = new GameObject("Area Glow");
                go.transform.SetParent(head, false);
                go.transform.localPosition = new Vector3(0f, 0.1f, 0.2f);
                glowLight = go.AddComponent<Light>();
                glowLight.type = LightType.Point;
                glowLight.shadows = LightShadows.None;
                glowLight.renderMode = LightRenderMode.ForcePixel; // the closest light to you: always per pixel
            }
            float size = Player.PlayerSize.Current > 0f ? Player.PlayerSize.Current : 1f;
            glowLight.range = glowRange * size;
            glowLight.color = now.glowColor;
            glowLight.intensity = now.glow;
            glowLight.enabled = now.glow > 0.02f;
        }

        static Look Copy(Look l) => new Look
        {
            sky = l.sky, equator = l.equator, ground = l.ground, fog = l.fog, fogDensity = l.fogDensity,
            moon = l.moon, glow = l.glow, glowColor = l.glowColor,
        };
    }
}
