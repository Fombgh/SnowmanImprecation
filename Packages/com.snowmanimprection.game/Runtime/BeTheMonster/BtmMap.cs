// Snowman Imprection - Be the Monster: one playable map
// Put on the root of each map (Build Game Scene makes Foundation, Forest and Cave). It lists the spawn
// points (survivors all start together in one area, the monster in its own den far away), where the
// selector's preview camera looks from, and the map's atmosphere (fog, ambient light, how far you can see,
// the ambience loop). The order of maps is their `index` (sent over the network).
// Spawns are plain child transforms: move them in the scene to reconfigure a map.

using System.Collections.Generic;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public class BtmMap : MonoBehaviour
    {
        [Tooltip("0, 1, 2... the same on every headset. The map selector shows maps in this order.")]
        public int index;
        public string displayName = "Map";
        [TextArea(2, 4)] public string description = "";
        public Color accent = Color.white;

        [Header("Spawns")]
        [Tooltip("Where survivors start (spread over these, all in the same area).")]
        public Transform[] survivorSpawns = new Transform[0];
        [Tooltip("Where the monster starts (its den). Far from the survivors.")]
        public Transform[] monsterSpawns = new Transform[0];

        [Header("Map selector preview")]
        [Tooltip("The preview picture is taken from here.")]
        public Transform previewPoint;

        [Header("Atmosphere (applied while you're on this map)")]
        [Tooltip("Ambient light from the side (the main ambient colour).")]
        public Color ambientLight = new Color(0.1f, 0.1f, 0.12f);
        [Tooltip("Ambient light from above and from below.")]
        public Color ambientSky = new Color(0.12f, 0.12f, 0.15f), ambientGround = new Color(0.05f, 0.05f, 0.06f);
        [Tooltip("Optional moonlight (a directional light under the map): only on while you are on this map.")]
        public Light sun;
        public bool fog = true;
        public Color fogColor = new Color(0.05f, 0.06f, 0.08f);
        [Range(0f, 0.2f)] public float fogDensity = 0.02f;
        [Tooltip("Camera far plane on this map (shorter = faster on Quest).")]
        public float viewDistance = 200f;
        [Tooltip("Looping ambience (a sound name in Resources/SnowmanImprection/Sounds).")]
        public string ambienceLoop = "";
        [Range(0f, 1f)] public float ambienceVolume = 0.5f;
        [Tooltip("Random one-shots around you (numbered sound sets, e.g. Cave_Drip), with seconds between them.")]
        public string[] randomSoundSets = new string[0];
        public Vector2 randomSoundGap = new Vector2(4f, 10f);

        [Header("Bounds (filled in by Build Game Scene)")]
        public Bounds bounds = new Bounds(Vector3.zero, Vector3.one * 100f);

        static readonly List<BtmMap> all = new();
        /// Every map in the scene, sorted by index.
        public static IReadOnlyList<BtmMap> All => all;

        public static BtmMap Get(int index)
        {
            foreach (var m in all) if (m.index == index) return m;
            return null;
        }

        /// The map the point is on, or null (the lobby).
        public static BtmMap At(Vector3 p)
        {
            foreach (var m in all) if (m.bounds.Contains(p)) return m;
            return null;
        }

        void OnEnable() { all.Add(this); all.Sort((a, b) => a.index.CompareTo(b.index)); }
        void OnDisable() { all.Remove(this); }

        public Transform Spawn(bool monster, int i)
        {
            var list = monster ? monsterSpawns : survivorSpawns;
            if (list == null || list.Length == 0) return transform;
            var t = list[Mathf.Abs(i) % list.Length];
            return t ? t : transform;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(accent.r, accent.g, accent.b, 0.3f);
            Gizmos.DrawWireCube(bounds.center, bounds.size);
            Gizmos.color = Color.cyan;
            if (survivorSpawns != null) foreach (var s in survivorSpawns) if (s) Gizmos.DrawWireSphere(s.position, 0.6f);
            Gizmos.color = Color.red;
            if (monsterSpawns != null) foreach (var s in monsterSpawns) if (s) Gizmos.DrawWireSphere(s.position, 1.2f);
        }
    }
}
