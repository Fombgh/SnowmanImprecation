// Snowman Imprection - sound helper
// Loads the game's built-in sound effects from Resources/SnowmanImprection/Sounds (all made by
// SourceArt/Sounds/make_sounds.py from noise and oscillators, so they are free to ship) and plays
// one-shots as 3D sounds from a small pool of AudioSources, so nothing is created while playing.

using System.Collections.Generic;
using UnityEngine;

namespace SnowmanImprection.Audio
{
    public static class GameSounds
    {
        const string Folder = "SnowmanImprection/Sounds/";
        const int PoolSize = 24;

        static readonly Dictionary<string, AudioClip> clips = new();
        static readonly Dictionary<string, AudioClip[]> sets = new();
        static AudioSource[] pool;
        static int next;

        /// Overall game loudness (0..1). Everything the game plays goes through Unity's AudioListener, so this
        /// turns every sound effect, ambience, monster and jumpscare down together. Voice chat is boosted back
        /// by the same amount in VoiceChat, so other players sound as loud as before.
        public const float MasterVolume = 0.35f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { clips.Clear(); sets.Clear(); pool = null; next = 0; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplyMasterVolume() => AudioListener.volume = MasterVolume;

        /// One clip by name (e.g. "Shop_Generate"). Null if it isn't there.
        public static AudioClip Get(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (!clips.TryGetValue(name, out var c)) { c = Resources.Load<AudioClip>(Folder + name); clips[name] = c; }
            return c;
        }

        /// All numbered variations of a sound: prefix1, prefix2, ... (e.g. "Key_Click" -> Key_Click1..3).
        public static AudioClip[] Set(string prefix)
        {
            if (sets.TryGetValue(prefix, out var s)) return s;
            var list = new List<AudioClip>();
            for (int i = 1; i < 32; i++) { var c = Get(prefix + i); if (!c) break; list.Add(c); }
            s = list.ToArray(); sets[prefix] = s;
            return s;
        }

        /// A random variation from a set (see Set).
        public static AudioClip Pick(string prefix) => Pick(Set(prefix));
        public static AudioClip Pick(AudioClip[] set) => set == null || set.Length == 0 ? null : set[Random.Range(0, set.Length)];

        /// Plays a clip once as a 3D sound at a point in the world.
        public static void PlayAt(AudioClip clip, Vector3 position, float volume = 1f, float minDistance = 1f, float maxDistance = 20f, float pitch = 1f)
        {
            if (!clip) return;
            var src = NextSource();
            if (!src) return;
            src.transform.position = position;
            Configure(src, minDistance, maxDistance);
            src.pitch = pitch;
            src.volume = Mathf.Clamp01(volume);
            src.clip = clip;
            src.loop = false;
            src.Play();
        }

        /// Adds a 3D AudioSource set up the way all game sounds are (falls to silence at maxDistance).
        public static AudioSource AddSource(GameObject go, float minDistance, float maxDistance, bool loop = false)
        {
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            Configure(src, minDistance, maxDistance);
            return src;
        }

        public static void Configure(AudioSource src, float minDistance, float maxDistance)
        {
            src.spatialBlend = 1f;
            src.dopplerLevel = 0f;
            src.spread = 0f;
            maxDistance = Mathf.Max(maxDistance, minDistance + 0.1f);
            if (src.rolloffMode == AudioRolloffMode.Custom && Mathf.Approximately(src.maxDistance, maxDistance) && Mathf.Approximately(src.minDistance, minDistance)) return;
            src.minDistance = minDistance;
            src.maxDistance = maxDistance;
            // natural 1/distance falloff that still reaches silence at maxDistance (Unity's own
            // logarithmic mode never goes quiet, so far monsters would be heard across the map)
            src.rolloffMode = AudioRolloffMode.Custom;
            src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Rolloff(minDistance / maxDistance));
        }

        static AnimationCurve Rolloff(float minN)
        {
            var keys = new Keyframe[12];
            for (int i = 0; i < keys.Length; i++)
            {
                float x = i == 0 ? 0f : Mathf.Lerp(minN, 1f, (i - 1) / (float)(keys.Length - 2));
                float y = Mathf.Clamp01(minN / Mathf.Max(x, minN)) * (1f - x);
                keys[i] = new Keyframe(x, y);
            }
            var curve = new AnimationCurve(keys);
            for (int i = 0; i < keys.Length; i++) curve.SmoothTangents(i, 0f);
            return curve;
        }

        static AudioSource NextSource()
        {
            if (pool == null || !pool[0])
            {
                var root = new GameObject("GameSounds");
                Object.DontDestroyOnLoad(root);
                pool = new AudioSource[PoolSize];
                for (int i = 0; i < PoolSize; i++)
                {
                    var go = new GameObject("Sound" + i);
                    go.transform.SetParent(root.transform, false);
                    pool[i] = AddSource(go, 1f, 20f);
                }
            }
            // prefer a free source; if all are busy, reuse the oldest one
            for (int i = 0; i < PoolSize; i++)
            {
                var s = pool[(next + i) % PoolSize];
                if (!s.isPlaying) { next = (next + i + 1) % PoolSize; return s; }
            }
            var r = pool[next]; next = (next + 1) % PoolSize;
            return r;
        }
    }
}
