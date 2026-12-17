// Snowman Imprection - monster clip player
// Plays a monster's animation clips by name ("Idle", "Crawl", "Attack") with smooth cross-fades.
//
// Why: glTFast imports .glb files in the editor as Mecanim clips on an Animator, but the Animator
// Controller it makes isn't saved with the model, so Animator.CrossFade("Crawl") does nothing and the
// monster slides around stuck in one pose. This drives the Animator directly with a PlayableGraph, so
// no controller is needed. Build Game Scene fills in the clips from the model file.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace SnowmanImprection.Monsters
{
    [DisallowMultipleComponent]
    public class MonsterClipPlayer : MonoBehaviour
    {
        [Tooltip("Every clip of the model (Build Game Scene fills these in from the .glb).")]
        public AnimationClip[] clips;
        [Tooltip("The model's Animator (found automatically; added if missing).")]
        public Animator animator;
        [Tooltip("Clip played when the game starts.")]
        public string startClip = "Idle";

        public bool HasClips => clips != null && clips.Length > 0;
        public string Current => current >= 0 ? clips[current].name : "";

        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        readonly List<AnimationClipPlayable> playables = new();
        float[] weights;
        bool[] loops;
        int current = -1;
        float fade = 0.2f;
        bool built;

        void Awake() { Build(); }

        void Build()
        {
            if (built || !HasClips) return;
            if (!animator) animator = GetComponentInChildren<Animator>();
            if (!animator) animator = gameObject.AddComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.applyRootMotion = false;
            animator.runtimeAnimatorController = null; // glTFast's unsaved controller would fight the clips

            graph = PlayableGraph.Create(name + " clips");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            mixer = AnimationMixerPlayable.Create(graph, clips.Length);
            weights = new float[clips.Length];
            loops = new bool[clips.Length];
            for (int i = 0; i < clips.Length; i++)
            {
                var p = AnimationClipPlayable.Create(graph, clips[i]);
                p.SetApplyFootIK(false);
                graph.Connect(p, 0, mixer, i);
                mixer.SetInputWeight(i, 0f);
                playables.Add(p);
                loops[i] = true;
            }
            var output = AnimationPlayableOutput.Create(graph, "Animation", animator);
            output.SetSourcePlayable(mixer);
            graph.Play();
            built = true;
            if (!string.IsNullOrEmpty(startClip)) Play(startClip, 0f);
        }

        void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

        int IndexOf(string clip)
        {
            if (clips == null || string.IsNullOrEmpty(clip)) return -1;
            for (int i = 0; i < clips.Length; i++)
            {
                if (!clips[i]) continue;
                var n = clips[i].name;
                if (n == clip || n.EndsWith("|" + clip) || n.EndsWith("/" + clip)) return i;
            }
            return -1;
        }

        public bool Has(string clip) => IndexOf(clip) >= 0;

        /// Cross-fades to a clip. Returns its length in seconds (0 if there is no such clip).
        /// loop = false holds the last frame at the end. restart = play from the start even if already playing.
        public float Play(string clip, float crossFade, bool loop = true, bool restart = false, float speed = 1f)
        {
            Build();
            int i = IndexOf(clip);
            if (i < 0 || !built) return 0f;
            loops[i] = loop;
            if (i != current || restart) playables[i].SetTime(0);
            playables[i].SetSpeed(speed);
            current = i;
            fade = crossFade;
            if (crossFade <= 0f) for (int k = 0; k < weights.Length; k++) weights[k] = k == i ? 1f : 0f;
            Apply();
            return clips[i].length;
        }

        /// Changes how fast the current clip plays (1 = normal).
        public void SetSpeed(float speed) { if (current >= 0) playables[current].SetSpeed(speed); }

        void Update()
        {
            if (!built || current < 0) return;
            float step = fade > 0f ? Time.deltaTime / fade : 1f;
            for (int k = 0; k < weights.Length; k++) weights[k] = Mathf.MoveTowards(weights[k], k == current ? 1f : 0f, step);
            // one-shot clips (Attack, Jumpscare) stop on their last frame instead of looping
            for (int k = 0; k < playables.Count; k++)
            {
                if (loops[k] || weights[k] <= 0f) continue;
                float len = clips[k].length;
                if (playables[k].GetTime() >= len) { playables[k].SetTime(len - 0.001f); playables[k].SetSpeed(0); }
            }
            Apply();
        }

        void Apply()
        {
            for (int k = 0; k < weights.Length; k++) mixer.SetInputWeight(k, weights[k]);
        }
    }
}
