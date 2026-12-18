// Snowman Imprection - area ambience (mines + forest)
// Looping 2D ambience (like music) for two parts of the map, each fading in and out over a couple of
// seconds as you cross between areas:
//   Mines:  the entrance hall, upper tunnels, The Drop and the three deep levels.
//   Forest: the snowy forest outside, below the lobby tower (also the shaft and scaffold up to it).
// Silent in the lobby, the boss arena and the crystal cave.
//
// Where you are comes from what's under you: a ray straight down from your head finds the floor, and the
// map piece's name says which area it belongs to (so it works whatever the import axes are):
//   mines  = Mines* (Mines_Tunnels, Mines_TheDrop, Mines_Entrance, MinesDeep_L1_Rooms...)
//   forest = Terrain, Outdoor*, Shaft*, Scaffold*
//   lobby  = Lobby*
//   bosses = BossArena*, BossDoor*, CrystalCave*, GiantCrystal*, Pedestal_*
// Anything else under you (props, items, players) is looked through. In mid-air it keeps the last area.
//
// Sounds: Resources "SnowmanImprection/Sounds/MinesAmbience" and ".../ForestAmbience" (any Resources
// folder, so files dropped in Assets/Resources/SnowmanImprection/Sounds/ work), else the built-in
// Mines_AmbienceFallback / Forest_AmbienceFallback. Starts by itself in any scene that has the map.

using UnityEngine;
using UnityEngine.SceneManagement;

namespace SnowmanImprection.Audio
{
    public class AreaAmbience : MonoBehaviour
    {
        public enum Area { Unknown, Mines, Forest, Lobby, Boss }

        [Tooltip("Which area this ambience plays in.")]
        public Area area = Area.Mines;
        public AudioClip clip;
        [Range(0, 1)] public float volume = 0.7f;
        [Tooltip("Seconds to fade in when you enter the mines, and out when you leave or reach a boss area.")]
        public float fadeSeconds = 2.5f;
        [Tooltip("How often to check where you are (seconds).")]
        public float checkEvery = 0.2f;

        public Area Current { get; private set; } = Area.Unknown;

        AudioSource src;
        Transform listener;
        float level, nextCheck;
        int mask;
        static readonly RaycastHit[] hits = new RaycastHit[16];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (FindObjectOfType<AreaAmbience>() || !SceneHasMines()) return;
            foreach (var a in new[] { Area.Mines, Area.Forest })
            {
                var go = new GameObject(a + "Ambience");
                SceneManager.MoveGameObjectToScene(go, scene);
                go.AddComponent<AreaAmbience>().area = a;
            }
        }

        static bool SceneHasMines()
        {
            foreach (var c in FindObjectsOfType<MeshCollider>()) if (c.name.StartsWith("Mines")) return true;
            return false;
        }

        void Start()
        {
            if (!clip) clip = Resources.Load<AudioClip>("SnowmanImprection/Sounds/" + area + "Ambience");
            if (!clip) clip = GameSounds.Get(area + "_AmbienceFallback");
            src = gameObject.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 0f; // all around you, not from a point
            src.volume = 0f;
            src.priority = 32;
            mask = Physics.DefaultRaycastLayers;
            foreach (var n in new[] { "Player", "PlayerBody", "Monster" }) { int l = LayerMask.NameToLayer(n); if (l >= 0) mask &= ~(1 << l); }
        }

        void Update()
        {
            if (!src || !clip) return;
            if (!listener || !listener.gameObject.activeInHierarchy)
            {
                var l = FindObjectOfType<AudioListener>();
                listener = l ? l.transform : (Camera.main ? Camera.main.transform : null);
                if (!listener) return;
            }
            if (Time.time >= nextCheck)
            {
                nextCheck = Time.time + checkEvery;
                var a = AreaAt(listener.position, mask);
                if (a != Area.Unknown) Current = a;
            }

            float target = Current == area ? 1f : 0f;
            level = Mathf.MoveTowards(level, target, Time.deltaTime / Mathf.Max(0.05f, fadeSeconds));
            src.volume = volume * level * level * (3f - 2f * level); // smoothstep
            if (src.volume > 0.001f) { if (!src.isPlaying) src.Play(); }
            else if (src.isPlaying) src.Pause(); // keeps its place for next time
        }

        /// Which area the floor under a point belongs to (Unknown if no map floor is under it).
        public static Area AreaAt(Vector3 p, int layerMask = Physics.DefaultRaycastLayers)
        {
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 0.2f, Vector3.down, hits, 300f, layerMask, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, 0, n, HitComparer.Instance);
            for (int i = 0; i < n; i++)
            {
                var a = Classify(hits[i].collider.transform);
                if (a != Area.Unknown) return a;
            }
            return Area.Unknown;
        }

        static Area Classify(Transform t)
        {
            for (int up = 0; t && up < 3; up++, t = t.parent) // the collider or its parent carries the map name
            {
                string n = t.name;
                if (n.StartsWith("Mines")) return Area.Mines;
                if (n.StartsWith("BossArena") || n.StartsWith("BossDoor") || n.StartsWith("CrystalCave")
                    || n.StartsWith("GiantCrystal") || n.StartsWith("Pedestal_")) return Area.Boss;
                if (n.StartsWith("Lobby")) return Area.Lobby;
                if (n.StartsWith("Terrain") || n.StartsWith("Outdoor") || n.StartsWith("Shaft")
                    || n.StartsWith("Scaffold")) return Area.Forest;
            }
            return Area.Unknown;
        }

        class HitComparer : System.Collections.Generic.IComparer<RaycastHit>
        {
            public static readonly HitComparer Instance = new();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
