// Snowman Imprection - a torch you carry (from the dispenser)
// A burning torch: its flame lights up the caves around you as you carry it. This makes the flame and its
// light flicker like real fire. Build Game Scene makes the Torch prefab (Grabbable, so you pick it up like
// the pickaxe) and puts it in the dispenser.

using UnityEngine;

namespace SnowmanImprection.World
{
    public class HandTorch : MonoBehaviour
    {
        public Light flameLight;
        public Transform flame;
        [Min(0f)] public float intensity = 2.2f;
        [Range(0f, 1f)] public float flicker = 0.25f;
        [Min(0.1f)] public float flickerSpeed = 9f;

        Vector3 flameScale;
        float seed;

        void Awake()
        {
            if (!flameLight) flameLight = GetComponentInChildren<Light>();
            if (flame) flameScale = flame.localScale;
            seed = Random.value * 100f;
        }

        void Update()
        {
            float t = Time.time * flickerSpeed + seed;
            float n = Mathf.PerlinNoise(t, seed) * 0.7f + Mathf.PerlinNoise(t * 2.3f, seed + 7f) * 0.3f; // 0..1
            float k = 1f - flicker + flicker * 2f * n;
            if (flameLight) flameLight.intensity = Mathf.Min(intensity * k, 20f);
            if (flame) flame.localScale = new Vector3(flameScale.x * (0.9f + 0.2f * n), flameScale.y * k, flameScale.z * (0.9f + 0.2f * n));
        }
    }
}
