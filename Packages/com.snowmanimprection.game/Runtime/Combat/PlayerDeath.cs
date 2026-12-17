// Snowman Imprection - player death: jumpscare, then back to spawn
// Put on your Player rig next to PlayerStats (Build Game Scene does this). When your health hits 0:
//   1. the monster that killed you lunges at your face (a copy of it, or "Default Jumpscare Model"),
//      the jumpscare sound plays (JumpscareHit.wav, the same for every monster), the screen flashes red
//      and the controllers buzz
//   2. the screen fades to black
//   3. you are teleported to the spawn point, facing the way it faces
//   4. health is reset to full, with a couple of seconds of spawn protection, and the screen fades in
// You can't move while this plays. Getting hit (without dying) flashes the screen red and buzzes.
// Works the same with a headset or the desktop test controls.

using System.Collections;
using SnowmanImprection.Locomotion;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR;

namespace SnowmanImprection.Combat
{
    [RequireComponent(typeof(PlayerStats))]
    public class PlayerDeath : MonoBehaviour
    {
        [Header("Spawn")]
        [Tooltip("Where you come back. Empty = an object called 'PlayerSpawn', or else where you started.")]
        public Transform spawnPoint;

        [Header("Jumpscare")]
        [Tooltip("Used when what killed you has no model (or set 'Always Use Default').")]
        public GameObject defaultJumpscareModel;
        public bool alwaysUseDefault = false;
        [Tooltip("Jumpscare sound. Empty = the package's JumpscareHit sound (Resources/SnowmanImprection/JumpscareHit).")]
        public AudioClip defaultScream;
        [Tooltip("On: every jumpscare plays the sound above, whatever killed you. Off: a monster's own DamageDealer sound wins.")]
        public bool sameSoundForEveryJumpscare = true;
        [Range(0f, 1f)] public float screamVolume = 1f;
        [Tooltip("Seconds the monster stays in your face.")]
        [Min(0.1f)] public float jumpscareSeconds = 1.4f;
        [Tooltip("Seconds it takes to lunge from far away to your face.")]
        [Min(0.01f)] public float lungeSeconds = 0.18f;
        [Tooltip("How big the monster's copy is in front of you (metres, before player size).")]
        [Min(0.1f)] public float jumpscareSize = 1.1f;
        [Tooltip("How far in front of your eyes the face stops (metres, before player size).")]
        [Min(0.05f)] public float faceDistance = 0.3f;
        [Min(0f)] public float shake = 0.03f;

        [Header("Screen")]
        public Color hurtFlash = new Color(0.8f, 0f, 0f, 0.35f);
        public Color deathFlash = new Color(0.5f, 0f, 0f, 0.45f);
        [Min(0f)] public float fadeOutSeconds = 0.35f;
        [Tooltip("Black screen time while you are moved.")]
        [Min(0f)] public float blackSeconds = 0.4f;
        [Min(0f)] public float fadeInSeconds = 0.6f;

        [Header("Controls frozen while dead (empty = ArmLocomotion)")]
        public Behaviour[] disableWhileDead;

        [Header("Haptics")]
        [Range(0f, 1f)] public float hitBuzz = 0.5f;
        [Range(0f, 1f)] public float deathBuzz = 1f;

        [Header("Events")]
        public UnityEvent onJumpscare;
        public UnityEvent onRespawned;

        public bool IsDying { get; private set; }

        PlayerStats stats;
        ArmLocomotion loco;
        Rigidbody body;
        Transform cam;
        Vector3 startPos; Quaternion startRot;
        Renderer overlay; Material overlayMat;
        AudioSource audioSrc;
        Color overlayColor;
        float hurtFade;
        static AudioClip builtInScream;

        void Awake()
        {
            stats = GetComponent<PlayerStats>();
            loco = GetComponent<ArmLocomotion>();
            body = GetComponent<Rigidbody>();
        }

        void Start()
        {
            startPos = transform.position; startRot = transform.rotation;
            cam = loco && loco.head ? loco.head : Camera.main ? Camera.main.transform : transform;
            if (!spawnPoint) { var go = GameObject.Find("PlayerSpawn"); if (go) spawnPoint = go.transform; }
            if (disableWhileDead == null || disableWhileDead.Length == 0) disableWhileDead = loco ? new Behaviour[] { loco } : new Behaviour[0];
            BuildOverlay();
            audioSrc = cam.gameObject.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false; audioSrc.spatialBlend = 0f; audioSrc.priority = 0;
        }

        void OnEnable() { if (!stats) stats = GetComponent<PlayerStats>(); stats.OnDied += Died; stats.OnDamaged += Hurt; }
        void OnDisable() { stats.OnDied -= Died; stats.OnDamaged -= Hurt; }

        void Hurt(DamageInfo hit)
        {
            Buzz(hitBuzz, 0.15f);
            hurtFade = 1f;
        }

        void Update()
        {
            if (IsDying || hurtFade <= 0f) return;
            hurtFade = Mathf.Max(0f, hurtFade - Time.deltaTime / 0.35f);
            SetOverlay(new Color(hurtFlash.r, hurtFlash.g, hurtFlash.b, hurtFlash.a * hurtFade));
        }

        void Died(PlayerStats s)
        {
            if (!s.IsLocal || IsDying) return;
            StartCoroutine(DeathRoutine());
        }

        // ---------------------------------------------------------------- the sequence
        IEnumerator DeathRoutine()
        {
            IsDying = true;
            Freeze(true);
            onJumpscare?.Invoke();

            var hit = stats.LastHit;
            GameObject source = alwaysUseDefault ? null : hit.dealer ? (hit.dealer.jumpscareModel ? hit.dealer.jumpscareModel : hit.dealer.MonsterRoot) : null;
            if (!source) source = defaultJumpscareModel;
            var clip = !sameSoundForEveryJumpscare && hit.dealer && hit.dealer.jumpscareSound ? hit.dealer.jumpscareSound : JumpscareSound(defaultScream);
            audioSrc.PlayOneShot(clip, screamVolume);
            Buzz(deathBuzz, Mathf.Min(1f, jumpscareSeconds));

            var scare = MakeScareCopy(source);
            float t = 0f;
            while (t < jumpscareSeconds)
            {
                t += Time.deltaTime;
                if (scare.root)
                {
                    float k = Mathf.Clamp01(t / lungeSeconds);
                    k = 1f - (1f - k) * (1f - k);
                    float dist = Mathf.Lerp(faceDistance * 8f, faceDistance, k);
                    Vector3 jitter = Random.insideUnitSphere * shake * (k >= 1f ? 1f : 0.3f);
                    scare.root.localPosition = new Vector3(0, 0, dist) - scare.facePoint + jitter;
                }
                float pulse = 0.6f + 0.4f * Mathf.Sin(t * 30f);
                SetOverlay(new Color(deathFlash.r, deathFlash.g, deathFlash.b, deathFlash.a * pulse));
                yield return null;
            }

            yield return Fade(overlayColor, Color.black, fadeOutSeconds);
            if (scare.root) Destroy(scare.root.gameObject);

            TeleportToSpawn();
            stats.Respawn();
            yield return new WaitForSeconds(blackSeconds);
            Freeze(false);
            yield return Fade(Color.black, new Color(0, 0, 0, 0), fadeInSeconds);
            hurtFade = 0f;
            IsDying = false;
            onRespawned?.Invoke();
        }

        IEnumerator Fade(Color from, Color to, float seconds)
        {
            for (float t = 0; t < seconds; t += Time.deltaTime) { SetOverlay(Color.Lerp(from, to, t / seconds)); yield return null; }
            SetOverlay(to);
        }

        void Freeze(bool on)
        {
            if (on) foreach (var b in disableWhileDead) if (b) b.enabled = false;
            if (body)
            {
                if (!on) body.isKinematic = false;
                // no speed going in or coming out: you start the new life standing still
#if UNITY_6000_0_OR_NEWER
                if (!body.isKinematic) body.linearVelocity = Vector3.zero;
#else
                if (!body.isKinematic) body.velocity = Vector3.zero;
#endif
                if (!body.isKinematic) body.angularVelocity = Vector3.zero;
                if (on) body.isKinematic = true;
            }
            // turned back on after the body is dynamic again, so ArmLocomotion's reset (OnEnable) can clear its speed
            if (!on) foreach (var b in disableWhileDead) if (b) b.enabled = true;
            if (!on && loco) loco.ResetMomentum();
        }

        /// Puts your HEAD over the spawn point (you may be standing anywhere in your play space) facing its forward.
        public void TeleportToSpawn()
        {
            Vector3 pos = spawnPoint ? spawnPoint.position : startPos;
            float yaw = (spawnPoint ? spawnPoint.rotation : startRot).eulerAngles.y;

            Vector3 headOffset = Vector3.ProjectOnPlane(cam.position - transform.position, Vector3.up);
            float headYaw = Quaternion.LookRotation(Vector3.ProjectOnPlane(cam.forward, Vector3.up).sqrMagnitude > 0.001f ? Vector3.ProjectOnPlane(cam.forward, Vector3.up) : transform.forward).eulerAngles.y;
            var turn = Quaternion.Euler(0, yaw - headYaw, 0);
            var rot = turn * transform.rotation;
            var root = pos - turn * headOffset;

            if (loco) loco.Teleport(root, rot);
            else
            {
                transform.SetPositionAndRotation(root, rot);
                if (body) { body.position = root; body.rotation = rot; }
            }
        }

        // ---------------------------------------------------------------- jumpscare model
        struct Scare { public Transform root; public Vector3 facePoint; }

        Scare MakeScareCopy(GameObject source)
        {
            var result = new Scare();
            if (!source) return result;

            // Copy under an inactive holder so none of the monster's scripts wake up, then strip them.
            var holder = new GameObject("JumpscareHolder");
            holder.SetActive(false);
            var copy = Instantiate(source, holder.transform);
            copy.name = "Jumpscare";
            Strip(copy);

            var root = new GameObject("JumpscareRoot").transform;
            root.SetParent(cam, false);
            copy.transform.SetParent(root, false);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.Euler(0, 180, 0); // its face looks at you
            copy.transform.localScale = Vector3.one;
            Destroy(holder);
            SetLayer(copy, cam.gameObject.layer);
            foreach (var smr in copy.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = true;

            // Size it: the tallest side becomes jumpscareSize; aim at a point 85% up (the face).
            var rends = copy.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) { Destroy(root.gameObject); return result; }
            Bounds b = LocalBounds(root, rends);
            float big = Mathf.Max(b.size.x, b.size.y, b.size.z);
            float s = big > 0.0001f ? jumpscareSize / big : 1f;
            copy.transform.localScale = Vector3.one * s;
            b = LocalBounds(root, rends);
            result.root = root;
            result.facePoint = new Vector3(b.center.x, b.min.y + b.size.y * 0.85f, b.min.z); // min z = the side facing you
            root.localPosition = new Vector3(0, 0, faceDistance * 8f) - result.facePoint;
            return result;
        }

        static Bounds LocalBounds(Transform space, Renderer[] rends)
        {
            bool any = false; var b = new Bounds();
            foreach (var r in rends)
            {
                var wb = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = wb.center + Vector3.Scale(wb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = space.InverseTransformPoint(c);
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        static void Strip(GameObject go)
        {
            // Several passes: some components can't go until the ones that need them are gone.
            for (int pass = 0; pass < 4; pass++)
            {
                bool left = false;
                foreach (var c in go.GetComponentsInChildren<Component>(true))
                {
                    if (c == null || c is Transform || c is Renderer || c is MeshFilter || c is Animator || c is LODGroup) continue;
                    left = true;
                    DestroyImmediate(c);
                }
                if (!left) break;
            }
            foreach (var a in go.GetComponentsInChildren<Animator>(true)) a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        static void SetLayer(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform c in go.transform) SetLayer(c.gameObject, layer);
        }

        // ---------------------------------------------------------------- screen overlay
        void BuildOverlay()
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "DamageOverlay";
            Destroy(q.GetComponent<Collider>());
            q.layer = cam.gameObject.layer;
            q.transform.SetParent(cam, false);
            var camComp = cam.GetComponent<Camera>();
            float near = camComp ? camComp.nearClipPlane : 0.02f;
            float d = Mathf.Max(near * 1.5f, 0.03f) / Mathf.Max(0.0001f, cam.lossyScale.z); // just past the near plane
            q.transform.localPosition = new Vector3(0, 0, d);
            q.transform.localScale = Vector3.one * d * 6f; // covers ~143 degrees
            var sh = Shader.Find("Sprites/Default");
            if (!sh) sh = Shader.Find("Universal Render Pipeline/Unlit");
            overlayMat = new Material(sh) { renderQueue = 4000 };
            overlay = q.GetComponent<Renderer>();
            overlay.sharedMaterial = overlayMat;
            overlay.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            overlay.receiveShadows = false;
            SetOverlay(new Color(0, 0, 0, 0));
        }

        void SetOverlay(Color c)
        {
            overlayColor = c;
            if (!overlay) return;
            overlay.enabled = c.a > 0.001f;
            if (overlayMat.HasProperty("_Color")) overlayMat.SetColor("_Color", c);
            if (overlayMat.HasProperty("_BaseColor")) overlayMat.SetColor("_BaseColor", c);
        }

        void OnDestroy() { if (overlayMat) Destroy(overlayMat); }

        // ---------------------------------------------------------------- feedback
        static void Buzz(float amp, float seconds)
        {
            if (amp <= 0f) return;
            foreach (var node in new[] { XRNode.LeftHand, XRNode.RightHand })
            {
                var d = InputDevices.GetDeviceAtXRNode(node);
                if (d.isValid) d.SendHapticImpulse(0, amp, seconds);
            }
        }

        static AudioClip packageSound;
        static bool packageSoundLoaded;

        /// The sound every jumpscare plays: the clip given, else the package's JumpscareHit.wav, else a built-in scream.
        public static AudioClip JumpscareSound(AudioClip preferred = null)
        {
            if (preferred) return preferred;
            if (!packageSoundLoaded) { packageSound = Resources.Load<AudioClip>("SnowmanImprection/JumpscareHit"); packageSoundLoaded = true; }
            return packageSound ? packageSound : BuiltInScream();
        }

        /// A 1.2 s harsh scream made from noise and a falling buzz, so there's always a sound.
        static AudioClip BuiltInScream()
        {
            if (builtInScream) return builtInScream;
            const int rate = 44100; int n = (int)(rate * 1.2f);
            var data = new float[n];
            var rng = new System.Random(7);
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Min(1f, t / 0.02f) * Mathf.Clamp01(1.2f - t);
                float freq = Mathf.Lerp(900f, 180f, t / 1.2f) * (1f + 0.04f * Mathf.Sin(t * 70f));
                phase += freq / rate;
                float saw = 2f * (phase - Mathf.Floor(phase + 0.5f));
                float noise = (float)(rng.NextDouble() * 2 - 1);
                data[i] = Mathf.Clamp((saw * 0.6f + noise * 0.5f) * env * 1.4f, -1f, 1f) * 0.8f;
            }
            builtInScream = AudioClip.Create("BuiltInScream", n, 1, rate, false);
            builtInScream.SetData(data, 0);
            return builtInScream;
        }
    }
}
