// Snowman Imprection - Slushcrawler jumpscare
// When a Slushcrawler kills you, your view goes pitch black (the camera shows nothing but the jumpscare,
// on a solid black background) and the Slushcrawler lunges out of the dark at your face, playing its
// "Jumpscare" clip (rears up, arm raised, head thrashing, fanged grin).
// It plugs into the shared PlayerDeath: PlayerDeath still plays the scream, buzzes the controllers, fades
// out and respawns you; this only swaps PlayerDeath's in-world jumpscare for the black-background one.
//
// Put it on the Slushcrawler next to SlushcrawlerAttack / DamageDealer.

using System.Collections;
using SnowmanImprection.Combat;
using UnityEngine;

namespace SnowmanImprection.Monsters
{
    public class SlushcrawlerJumpscare : MonoBehaviour
    {
        [Tooltip("The model that jumps at you (the Slushcrawler glTF). Empty = a copy of this monster.")]
        public GameObject scareModel;
        public string jumpscareClip = "Jumpscare";
        [Tooltip("How far in front of your eyes its face stops (metres).")]
        [Min(0.1f)] public float faceDistance = 0.45f;
        [Tooltip("How far away it starts its lunge (metres).")]
        [Min(0.2f)] public float startDistance = 3f;
        [Min(0.01f)] public float lungeSeconds = 0.16f;
        [Min(0f)] public float shake = 0.02f;
        [Tooltip("Layer used to draw only the jumpscare while it plays (an empty layer). -1 = the 'Jumpscare' layer if it exists, else 31.")]
        public int jumpscareLayer = -1;
        [Tooltip("Cold light on its face so it stands out of the dark.")]
        public Color faceLight = new Color(0.75f, 0.85f, 1f);
        [Min(0f)] public float faceLightIntensity = 2.5f;
        [Min(0.1f)] public float faceLightRange = 3f;
        [Tooltip("Where the light sits, from your eyes.")]
        public Vector3 faceLightOffset = new Vector3(0f, 0.15f, 0.1f);
        [Tooltip("Turn off PlayerDeath's red pulse during this jumpscare, so the background stays pure black.")]
        public bool noRedFlash = true;
        [Tooltip("Show it at the size it really is in the world (else the model file's own scale, made bigger by the player size).")]
        public bool realSize = false;
        [Tooltip("Extra size of the jumpscare copy (1 = as set above).")]
        [Min(0.05f)] public float sizeMultiplier = 1f;
        [Tooltip("Keep its eyes centred in front of you every frame while the clip plays (else only lined up at the start).")]
        public bool followFace = false;

        PlayerStats hooked;
        GameObject noDefault;

        void Awake()
        {
            // Tell PlayerDeath not to fly its own copy of us at the player: give it an empty model.
            noDefault = new GameObject("NoDefaultJumpscare");
            noDefault.transform.SetParent(transform, false);
            foreach (var d in GetComponentsInChildren<DamageDealer>(true)) d.jumpscareModel = noDefault;
        }

        void Update()
        {
            var local = PlayerStats.Local;
            if (local == hooked) return;
            if (hooked) hooked.OnDied -= Died;
            hooked = local;
            if (hooked) hooked.OnDied += Died;
        }

        void OnDisable() { if (hooked) hooked.OnDied -= Died; hooked = null; }

        void Died(PlayerStats s)
        {
            var dealer = s.LastHit.dealer;
            if (!dealer || dealer.GetComponentInParent<SlushcrawlerJumpscare>() != this) return; // something else killed you
            StartCoroutine(Scare(s));
        }

        IEnumerator Scare(PlayerStats s)
        {
            var death = s.GetComponent<PlayerDeath>();
            float seconds = death ? death.jumpscareSeconds + death.fadeOutSeconds : 1.75f;
            Color oldFlash = death ? death.deathFlash : default;
            if (death && noRedFlash) death.deathFlash = new Color(0, 0, 0, 0);

            var camComp = Camera.main;
            Transform cam = camComp ? camComp.transform : s.transform;
            int layer = jumpscareLayer >= 0 ? jumpscareLayer : LayerMask.NameToLayer("Jumpscare");
            if (layer < 0) layer = 31;

            // pure black background: the camera draws only the jumpscare layer on solid black
            CameraClearFlags oldClear = default; Color oldBg = default; int oldMask = 0;
            if (camComp)
            {
                oldClear = camComp.clearFlags; oldBg = camComp.backgroundColor; oldMask = camComp.cullingMask;
                camComp.clearFlags = CameraClearFlags.SolidColor;
                camComp.backgroundColor = Color.black;
                camComp.cullingMask = 1 << layer;
            }

            // the zombie, stripped of its scripts and physics
            var holder = new GameObject("JumpscareHolder");
            holder.SetActive(false);
            var copy = Instantiate(scareModel ? scareModel : gameObject, holder.transform);
            Strip(copy);
            var root = new GameObject("SlushcrawlerJumpscare").transform;
            root.SetParent(cam, false);
            copy.transform.SetParent(root, false);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.Euler(0, 180, 0); // its face looks at you
            float camScale = Mathf.Max(0.0001f, cam.lossyScale.x);
            copy.transform.localScale = (realSize ? transform.lossyScale / camScale : scareModel ? scareModel.transform.localScale : transform.lossyScale) * sizeMultiplier;
            Destroy(holder);
            SetLayer(copy, layer);
            foreach (var smr in copy.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = true;

            var lightGo = new GameObject("JumpscareLight");
            lightGo.transform.SetParent(cam, false);
            lightGo.transform.localPosition = faceLightOffset;
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point; light.range = faceLightRange; light.color = faceLight; light.intensity = faceLightIntensity;
            light.shadows = LightShadows.None;
            light.cullingMask = 1 << layer;

            var anim = copy.GetComponentInChildren<Animation>();
            var animator = copy.GetComponentInChildren<Animator>();
            var myClips = GetComponent<MonsterClipPlayer>();
            if ((!anim || anim[jumpscareClip] == null) && myClips && myClips.Has(jumpscareClip))
            {   // the model's clips are Mecanim clips with no controller: play them straight on the copy
                var cp = copy.GetComponent<MonsterClipPlayer>();
                if (!cp) cp = copy.AddComponent<MonsterClipPlayer>();
                cp.clips = myClips.clips; cp.startClip = "";
                cp.Play(jumpscareClip, 0f, loop: false, restart: true);
            }
            else if (anim && anim[jumpscareClip] != null) { anim[jumpscareClip].wrapMode = WrapMode.ClampForever; anim.Play(jumpscareClip); anim.Sample(); }
            else if (animator) { animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; animator.Play(jumpscareClip, 0, 0f); animator.Update(0f); }

            // aim its face (EyeCenter bone, else the top of the model) at the camera
            var eye = SlushcrawlerAttack.FindDeep(copy.transform, "EyeCenter");
            Vector3 face = eye ? root.InverseTransformPoint(eye.position) : TopFront(root, copy);

            float t = 0f;
            while (t < seconds)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / lungeSeconds);
                k = 1f - (1f - k) * (1f - k);
                float dist = Mathf.Lerp(startDistance, faceDistance, k);
                if (followFace && eye)
                {   // the clip moves the head a lot (lunges, rears up): keep the eyes in front of the camera
                    var now = root.InverseTransformPoint(eye.position);
                    face = Vector3.Lerp(face, now, 1f - Mathf.Exp(-Time.deltaTime * 18f));
                }
                Vector3 jitter = Random.insideUnitSphere * shake * (k >= 1f ? 1f : 0.3f);
                // distances are in world metres, so divide by the player's size; 'face' is already in the camera's own units
                root.localPosition = (new Vector3(0, 0, dist) + jitter) / Mathf.Max(0.0001f, cam.lossyScale.x) - face;
                // fade it into the dark while PlayerDeath fades the screen out
                float fadeStart = seconds - (death ? death.fadeOutSeconds : 0.35f);
                light.intensity = faceLightIntensity * (1f - Mathf.Clamp01((t - fadeStart) / Mathf.Max(0.01f, seconds - fadeStart)));
                yield return null;
            }

            Destroy(root.gameObject); Destroy(lightGo);
            if (camComp) { camComp.clearFlags = oldClear; camComp.backgroundColor = oldBg; camComp.cullingMask = oldMask; }
            if (death && noRedFlash) death.deathFlash = oldFlash;
        }

        // ---------------------------------------------------------------- helpers
        static Vector3 TopFront(Transform space, GameObject go)
        {
            var rends = go.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) return Vector3.zero;
            var b = rends[0].bounds; foreach (var r in rends) b.Encapsulate(r.bounds);
            var c = space.InverseTransformPoint(b.center);
            return new Vector3(c.x, space.InverseTransformPoint(b.max).y * 0.85f, space.InverseTransformPoint(b.min).z);
        }

        static void Strip(GameObject go)
        {
            for (int pass = 0; pass < 4; pass++)
            {
                bool left = false;
                foreach (var c in go.GetComponentsInChildren<Component>(true))
                {
                    if (c == null || c is Transform || c is Renderer || c is MeshFilter || c is Animator || c is Animation || c is LODGroup) continue;
                    left = true;
                    DestroyImmediate(c);
                }
                if (!left) break;
            }
        }

        static void SetLayer(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform c in go.transform) SetLayer(c.gameObject, layer);
        }
    }
}
