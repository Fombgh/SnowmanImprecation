// Snowman Imprection - mines ambience
// Plays a looping cave ambience (2D, like music) while you're anywhere in the mines: the entrance hall,
// the upper tunnels, The Drop and the three deep levels. Not in the lobby or outside, and not in the boss
// arena or the crystal cave. It fades in and out over a couple of seconds as you cross those edges.
//
// Where you are comes from what's under you: a ray straight down from your head finds the floor, and the
// map piece's name says which area it belongs to (so it works whatever the import axes are):
//   mines  = Mines* (Mines_Tunnels, Mines_TheDrop, Mines_Entrance, MinesDeep_L1_Rooms...)
//   bosses = BossArena*, BossDoor*, CrystalCave*, GiantCrystal*, Pedestal_*
//   other  = Terrain, Lobby*, Outdoor*, Shaft*, Scaffold* (outside / lobby)
// Anything else under you (props, items, players) is looked through. In mid-air (jumping down The Drop)
// it keeps the last area.
//
// Sound: Resources "SnowmanImprection/Sounds/MinesAmbience" (any Resources folder, so a file dropped in
// Assets/Resources/SnowmanImprection/Sounds/ works), else the built-in Mines_AmbienceFallback.
// Starts by itself in any scene that has the map, no scene rebuild needed.

using UnityEngine;
using UnityEngine.SceneManagement;

namespace SnowmanImprection.Audio
{
    public class MinesAmbience : MonoBehaviour
    {
        public enum Area { Unknown, Mines, Boss, Outside }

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
            if (FindObjectOfType<MinesAmbience>() || !SceneHasMines()) return;
            var go = new GameObject("MinesAmbience");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<MinesAmbience>();
        }

        static bool SceneHasMines()
        {
            foreach (var c in FindObjectsOfType<MeshCollider>()) if (c.name.StartsWith("Mines")) return true;
            return false;
        }

        void Start()
        {
            if (!clip) clip = Resources.Load<AudioClip>("SnowmanImprection/Sounds/MinesAmbience");
            if (!clip) clip = GameSounds.Get("Mines_AmbienceFallback");
            src = gameObject.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 0f; // all around you, not from a point
            src.volume = 0f;
            src.priority = 32;
            mask = Physics.DefaultRaycastLayers;
            foreach (var n in new[] { "Player", "Monster" }) { int l = LayerMask.NameToLayer(n); if (l >= 0) mask &= ~(1 << l); }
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

            float target = Current == Area.Mines ? 1f : 0f;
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
                if (n.StartsWith("Terrain") || n.StartsWith("Lobby") || n.StartsWith("Outdoor")
                    || n.StartsWith("Shaft") || n.StartsWith("Scaffold")) return Area.Outside;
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
