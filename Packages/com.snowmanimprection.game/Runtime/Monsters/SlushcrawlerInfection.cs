using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace SnowmanImprection.Monsters
{
    /// <summary>
    /// Plays the Slushcrawler infection cutscene (Slushcrawler_Infection_*.glb): "KillPlayer" (the zombie hooks the
    /// player with its severed arm, drags them down and bites), then "PlayerTurns" (the dead player melts, loses its
    /// left arm and a new Slushcrawler rises out of the puddle). Put it on the imported glTF's root.
    /// glTFast imports the clips on a legacy Animation component by default.
    /// Optionally spawns a real Slushcrawler (with your AI) where the new one rose, so the zombies keep spreading.
    /// </summary>
    public class SlushcrawlerInfection : MonoBehaviour
    {
        public Animation anim;
        public bool playOnStart = true;
        public string killClip = "KillPlayer";
        public string turnClip = "PlayerTurns";
        [Tooltip("Optional: a Slushcrawler prefab spawned at the new zombie's spot when the cutscene ends.")]
        public GameObject newZombiePrefab;
        public bool destroyWhenDone;
        public UnityEvent onPlayerKilled;
        public UnityEvent onZombieRisen;

        void Reset() { anim = GetComponentInChildren<Animation>(); }

        void Start() { if (playOnStart) Play(); }

        public void Play()
        {
            StopAllCoroutines();
            StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            if (!anim) anim = GetComponentInChildren<Animation>();
            if (!anim) { Debug.LogWarning("[Slushcrawler] No Animation component found for the infection cutscene.", this); yield break; }

            anim.Play(killClip);
            yield return new WaitForSeconds(Length(killClip));
            onPlayerKilled?.Invoke();

            anim.Play(turnClip);
            yield return new WaitForSeconds(Length(turnClip));

            if (newZombiePrefab)
            {
                var born = FindDeep(transform, "Newborn");
                var pos = born ? born.position : transform.position;
                var rot = born ? born.rotation : transform.rotation;
                Instantiate(newZombiePrefab, pos, rot);
                if (born) born.gameObject.SetActive(false);
                var mesh = FindDeep(transform, "Newborn_Mesh");
                if (mesh) mesh.gameObject.SetActive(false);
            }
            onZombieRisen?.Invoke();
            if (destroyWhenDone) Destroy(gameObject);
        }

        float Length(string clip)
        {
            var state = anim[clip];
            return state != null ? state.length / Mathf.Max(0.01f, Mathf.Abs(state.speed)) : 0f;
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var r = FindDeep(c, name);
                if (r) return r;
            }
            return null;
        }
    }
}
