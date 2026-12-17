// Snowman Imprection - monster sounds
// Ambient loop while a monster wanders, a scarier loop + a sting when it starts chasing, footsteps
// paced by how fast it really moves, and the odd call (moan) now and then. All 3D, from the monster.
//
// Multiplayer: every headset runs this on its own copy. The chase/idle state comes from the AI's
// synced mode and the footsteps from the synced position, so everyone hears the same monster.
//
// SlushcrawlerAI and BroodpincerAI add this themselves and fill in their own sounds (UseSlushcrawler /
// UseBroodpincer). Clips you assign in the Inspector are kept.

using System;
using UnityEngine;
using SnowmanImprection.Audio;

namespace SnowmanImprection.Monsters
{
    public class MonsterSounds : MonoBehaviour
    {
        [Header("Loops")]
        public AudioClip idleLoop;
        public AudioClip chaseLoop;
        [Range(0, 1)] public float idleVolume = 0.6f;
        [Range(0, 1)] public float chaseVolume = 0.9f;
        [Tooltip("How fast the loops fade between idle and chase (volume per second).")]
        public float fadeSpeed = 1.5f;

        [Header("One-shots")]
        [Tooltip("Plays when it starts chasing.")]
        public AudioClip chaseSting;
        [Range(0, 1)] public float stingVolume = 1f;
        public float stingCooldown = 8f;
        [Tooltip("Random calls (moans, chitters) every few seconds.")]
        public AudioClip[] calls;
        [Range(0, 1)] public float callVolume = 0.8f;
        public Vector2 callGap = new Vector2(7f, 16f);
        public bool callsWhileChasing = true;

        [Header("Footsteps")]
        public AudioClip[] steps;
        [Range(0, 1)] public float stepVolume = 0.7f;
        [Tooltip("Footstep sounds per metre moved.")]
        public float stepsPerMetre = 1.5f;
        [Tooltip("Fewest seconds between two footstep sounds.")]
        public float minStepGap = 0.12f;

        [Header("3D")]
        public float minDistance = 2f;
        public float maxDistance = 30f;
        [Tooltip("Where the sound comes from, above the monster's feet (metres).")]
        public float height = 0.5f;
        [Tooltip("Each monster gets a slightly different pitch so a group doesn't sound like copies.")]
        public float pitchSpread = 0.08f;

        /// Set by the AI: is it chasing someone right now?
        public Func<bool> isChasing;
        /// Set by the AI: should it be silent (dead)?
        public Func<bool> isSilent;

        AudioSource idleSrc, chaseSrc, oneShot;
        Transform emitter;
        Vector3 lastPos;
        float basePitch = 1f, stepCount, nextStep, nextCall, lastSting = -999f;
        bool wasChasing, started;

        public static MonsterSounds On(GameObject go)
        {
            var s = go.GetComponent<MonsterSounds>();
            return s ? s : go.AddComponent<MonsterSounds>();
        }

        /// The melted zombie: wet breathing + gurgles, snarling when chasing, moans, slushy drags.
        public void UseSlushcrawler(SlushcrawlerAI ai)
        {
            if (!idleLoop) idleLoop = GameSounds.Get("Slush_IdleLoop");
            if (!chaseLoop) chaseLoop = GameSounds.Get("Slush_ChaseLoop");
            if (!chaseSting) chaseSting = GameSounds.Get("Slush_Screech");
            if (calls == null || calls.Length == 0) calls = GameSounds.Set("Slush_Moan");
            if (steps == null || steps.Length == 0) steps = GameSounds.Set("Slush_Drag");
            stepsPerMetre = 1.4f; minStepGap = 0.3f; height = 0.3f;
            idleVolume = 0.55f; chaseVolume = 0.85f; stepVolume = 0.6f;
            minDistance = 2f; maxDistance = 28f;
            isChasing = () => ai && (ai.CurrentMode == SlushcrawlerAI.Mode.Chase || ai.CurrentMode == SlushcrawlerAI.Mode.Attack);
            SilentWhenDead();
        }

        /// The spider: quiet chittering, clicking leg taps when it walks, a hiss and fast clatter when it runs at you.
        public void UseBroodpincer(BroodpincerAI ai)
        {
            if (!idleLoop) idleLoop = GameSounds.Get("Spider_IdleLoop");
            if (!chaseLoop) chaseLoop = GameSounds.Get("Spider_ChaseLoop");
            if (!chaseSting) chaseSting = GameSounds.Get("Spider_Hiss");
            if (steps == null || steps.Length == 0) steps = GameSounds.Set("Spider_Step");
            stepsPerMetre = 4f; minStepGap = 0.065f; height = 0.6f;
            idleVolume = 0.5f; chaseVolume = 0.8f; stepVolume = 0.75f;
            callGap = new Vector2(10f, 20f);
            minDistance = 2.5f; maxDistance = 32f;
            isChasing = () => ai && (ai.CurrentMode == BroodpincerAI.Mode.Chase || ai.CurrentMode == BroodpincerAI.Mode.Drop || ai.CurrentMode == BroodpincerAI.Mode.Attack);
            SilentWhenDead();
        }

        void SilentWhenDead()
        {
            var health = GetComponent<MonsterHealth>();
            if (health) isSilent = () => health && health.IsDead;
        }

        void Start()
        {
            var old = transform.Find("Sounds"); // copied along when a live monster is cloned
            if (old) Destroy(old.gameObject);
            var go = new GameObject("Sounds");
            emitter = go.transform;
            emitter.SetParent(transform, false);
            emitter.localPosition = Vector3.up * height / Mathf.Max(0.01f, transform.lossyScale.y);
            basePitch = 1f + UnityEngine.Random.Range(-pitchSpread, pitchSpread);
            idleSrc = Loop(go, idleLoop);
            chaseSrc = Loop(go, chaseLoop);
            oneShot = GameSounds.AddSource(go, minDistance, maxDistance);
            oneShot.pitch = basePitch;
            lastPos = transform.position;
            nextCall = Time.time + UnityEngine.Random.Range(2f, callGap.y);
            started = true;
        }

        AudioSource Loop(GameObject go, AudioClip clip)
        {
            if (!clip) return null;
            var s = GameSounds.AddSource(go, minDistance, maxDistance, loop: true);
            s.clip = clip; s.volume = 0f; s.pitch = basePitch;
            return s;
        }

        void OnEnable()
        {
            if (!started) return;
            lastPos = transform.position; // don't count a respawn jump as walking
        }

        void Update()
        {
            bool silent = isSilent != null && isSilent();
            bool chasing = !silent && isChasing != null && isChasing();

            Fade(idleSrc, silent || chasing ? 0f : idleVolume);
            Fade(chaseSrc, chasing ? chaseVolume : 0f);

            if (chasing && !wasChasing && Time.time > lastSting + stingCooldown && chaseSting)
            {
                oneShot.PlayOneShot(chaseSting, stingVolume);
                lastSting = Time.time;
                nextCall = Mathf.Max(nextCall, Time.time + 3f);
            }
            wasChasing = chasing;

            // footsteps from how far it really moved (the same on every headset)
            Vector3 p = transform.position;
            float moved = Vector3.Distance(p, lastPos);
            lastPos = p;
            if (silent || moved > 3f) { stepCount = 0f; } // dead, or teleported / respawned
            else if (steps != null && steps.Length > 0)
            {
                stepCount += moved * stepsPerMetre;
                if (stepCount >= 1f && Time.time >= nextStep)
                {
                    stepCount = Mathf.Min(stepCount - 1f, 1f);
                    nextStep = Time.time + minStepGap;
                    var c = steps[UnityEngine.Random.Range(0, steps.Length)];
                    float pitch = basePitch * UnityEngine.Random.Range(0.92f, 1.08f);
                    GameSounds.PlayAt(c, emitter.position - Vector3.up * height * 0.8f, stepVolume * UnityEngine.Random.Range(0.8f, 1f), minDistance * 0.6f, maxDistance * 0.7f, pitch);
                }
            }

            if (!silent && calls != null && calls.Length > 0 && Time.time >= nextCall && (callsWhileChasing || !chasing))
            {
                oneShot.PlayOneShot(calls[UnityEngine.Random.Range(0, calls.Length)], callVolume);
                float gap = UnityEngine.Random.Range(callGap.x, callGap.y);
                nextCall = Time.time + (chasing ? gap * 0.6f : gap);
            }
        }

        void Fade(AudioSource s, float target)
        {
            if (!s) return;
            s.volume = Mathf.MoveTowards(s.volume, target, fadeSpeed * Time.deltaTime);
            if (s.volume <= 0.001f) { if (s.isPlaying) s.Pause(); }
            else if (!s.isPlaying)
            {
                if (s.time <= 0f) s.time = UnityEngine.Random.Range(0f, s.clip.length * 0.9f); // copies don't breathe in sync
                s.Play();
            }
        }
    }
}
