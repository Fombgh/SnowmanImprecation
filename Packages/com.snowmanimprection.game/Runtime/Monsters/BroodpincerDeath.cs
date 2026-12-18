// Snowman Imprection - Broodpincer death
// The spider model has no Death clip, so this plays one in code when its MonsterHealth runs out:
// it drops off the wall or ceiling, flips onto its back on the floor and curls its legs and pincers in
// like a dead bug, with a few last twitches. It runs on every headset (MonsterHealth's death is sent to all),
// and the corpse stops being synced so each headset finishes the fall by itself.

using SnowmanImprection.Net;
using UnityEngine;

namespace SnowmanImprection.Monsters
{
    [RequireComponent(typeof(MonsterHealth))]
    [DefaultExecutionOrder(60)] // after MonsterHitReaction's flinch
    public class BroodpincerDeath : MonoBehaviour
    {
        [Tooltip("Seconds to fall and roll onto its back.")]
        public float fallTime = 0.55f;
        [Tooltip("Seconds for the legs to curl in.")]
        public float curlTime = 0.9f;
        [Tooltip("How far (degrees) each leg joint folds in: Femur, Tibia, Tarsus.")]
        public Vector3 legCurl = new Vector3(50f, 65f, 45f);
        [Tooltip("How far (degrees) the pincer arms fold in.")]
        public float armCurl = 40f;
        [Tooltip("Seconds of dying twitches after it lands.")]
        public float twitchTime = 3f;
        [Tooltip("Clip it freezes in while dying (its legs then curl from there).")]
        public string freezeClip = "Idle";

        MonsterHealth health;
        Transform hips;
        float hipsHeight = 0.5f;
        bool dying;
        float t0;
        Vector3 startPos, endPos; Quaternion startRot, endRot;
        Transform[] legBones; float[] legAngles; Transform[] legChild;
        readonly BoneOffsets offsets = new();

        void Awake()
        {
            health = GetComponent<MonsterHealth>();
            var all = GetComponentsInChildren<Transform>(true);
            foreach (var t in all) if (t.name == "Hips") { hips = t; break; }
            if (hips) hipsHeight = Mathf.Max(0.1f, Vector3.Dot(hips.position - transform.position, transform.up));

            var bones = new System.Collections.Generic.List<Transform>();
            var angles = new System.Collections.Generic.List<float>();
            foreach (var t in all)
            {
                float a = -1f;
                if (t.name.StartsWith("Femur")) a = legCurl.x;
                else if (t.name.StartsWith("Tibia")) a = legCurl.y;
                else if (t.name.StartsWith("Tarsus")) a = legCurl.z;
                else if (t.name.StartsWith("UpperArm_") || t.name.StartsWith("Forearm_")) a = armCurl;
                if (a < 0f) continue;
                bones.Add(t); angles.Add(a);
            }
            legBones = bones.ToArray(); legAngles = angles.ToArray();
            legChild = new Transform[legBones.Length];
            for (int i = 0; i < legBones.Length; i++) legChild[i] = legBones[i].childCount > 0 ? legBones[i].GetChild(0) : null;
        }

        void OnEnable() => health.OnDied += Died;
        void OnDisable() => health.OnDied -= Died;

        void Died(MonsterHealth h)
        {
            if (dying) return;
            dying = true;
            t0 = Time.time;
            var net = GetComponent<NetEntity>();
            if (net) net.enabled = false; // stop following the owner's position; every headset lands it itself

            var clips = GetComponent<MonsterClipPlayer>();
            if (clips && clips.Has(freezeClip)) clips.Play(freezeClip, 0.25f, loop: true, restart: false, speed: 0f);
            var legacy = GetComponentInChildren<Animation>();
            if (legacy) legacy.Stop();

            startPos = transform.position; startRot = transform.rotation;
            // find the floor below its body (it may be on a wall or the ceiling)
            Vector3 from = (hips ? hips.position : transform.position) + Vector3.up * 0.2f;
            int mask = Physics.DefaultRaycastLayers;
            foreach (var n in new[] { "Player", "PlayerBody", "Monster", "BossOnly" }) { int l = LayerMask.NameToLayer(n); if (l >= 0) mask &= ~(1 << l); }
            Vector3 floor = Physics.Raycast(from, Vector3.down, out var hit, 40f, mask, QueryTriggerInteraction.Ignore) ? hit.point : transform.position;

            // on its back: up = world down, body resting on the floor
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(transform.up, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            endRot = Quaternion.LookRotation(fwd.normalized, Vector3.down);
            endPos = floor + Vector3.up * (hipsHeight * 1.45f);
        }

        void LateUpdate()
        {
            offsets.BeginFrame();
            if (!dying) { offsets.EndFrame(); return; }
            float age = Time.time - t0;

            // fall (speeding up like gravity) and roll over, with a little bounce at the end
            float u = Mathf.Clamp01(age / fallTime);
            float bounce = age > fallTime ? Mathf.Exp(-(age - fallTime) * 9f) * Mathf.Abs(Mathf.Sin((age - fallTime) * 18f)) * 0.08f * hipsHeight : 0f;
            transform.SetPositionAndRotation(Vector3.Lerp(startPos, endPos, u * u) + Vector3.up * bounce,
                                             Quaternion.Slerp(startRot, endRot, u * u * (3f - 2f * u)));

            // legs and pincers curl in towards the belly (now facing up)
            float c = Mathf.Clamp01(age / curlTime); c = c * c * (3f - 2f * c);
            float tw = age > fallTime && age < fallTime + twitchTime ? 1f - (age - fallTime) / twitchTime : 0f;
            Vector3 belly = -transform.up;
            Vector3 centre = hips ? hips.position : transform.position;
            for (int i = 0; i < legBones.Length; i++)
            {
                var b = legBones[i];
                if (!b || !legChild[i]) continue;
                Vector3 dir = legChild[i].position - b.position;
                Vector3 want = belly * 0.8f + (centre - b.position).normalized * 0.5f;
                Vector3 axis = Vector3.Cross(dir, want);
                if (axis.sqrMagnitude < 1e-8f) continue;
                float jerk = tw * tw * 14f * (Mathf.PerlinNoise(i * 2.3f, age * 6f) - 0.5f) * (Mathf.PerlinNoise(i * 0.7f, age * 1.3f) > 0.55f ? 1f : 0.2f);
                offsets.Touch(b);
                b.rotation = Quaternion.AngleAxis(legAngles[i] * c + jerk, axis.normalized) * b.rotation;
            }
            offsets.EndFrame();
        }
    }
}
