// Snowman Imprection - Be the Monster: atmosphere
// Each map has its own feel (BtmMap's atmosphere settings). Every quarter second this checks which map your
// head is on (or the lobby) and, when it changes, switches the fog, ambient light, how far the camera draws,
// the looping ambience (cross-faded) and the random one-shots around you (birds and branches in the forest,
// drips and falling rocks in the cave, distant clanks in the facility). It also runs the Foundation's red
// emergency beacons, which spin up with an alarm when the hunt begins and when a blast door is broken.

using SnowmanImprection.Audio;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public class BtmAtmosphere : MonoBehaviour
    {
        [Header("Lobby")]
        public Color lobbyAmbient = new Color(0.16f, 0.1f, 0.11f);
        public Color lobbyBackground = new Color(0.02f, 0.015f, 0.02f);
        public float lobbyViewDistance = 120f;
        public string lobbyLoop = "";

        [Header("Emergency beacons (Foundation)")]
        public Light[] beacons = new Light[0];
        public float beaconIdleSpeed = 40f, beaconAlarmSpeed = 360f;
        public float beaconIdleIntensity = 2f, beaconAlarmIntensity = 9f;

        Transform head;
        Camera cam;
        BtmMap current;
        bool started;
        float nextCheck, nextOneShot, alarmUntil;
        AudioSource a, b; // cross-fading ambience loops
        AudioSource alarm;
        BtmRound round;

        void Start()
        {
            cam = Camera.main;
            head = cam ? cam.transform : null;
            a = MakeLoop("Ambience A"); b = MakeLoop("Ambience B");
            alarm = MakeLoop("Alarm");
            alarm.clip = GameSounds.Get("Btm_Alarm");
            round = BtmRound.Instance;
            if (round) { round.OnStateChanged += StateChanged; round.OnDoorImpact += DoorImpact; }
            Apply(null, true);
        }

        void OnDestroy() { if (round) { round.OnStateChanged -= StateChanged; round.OnDoorImpact -= DoorImpact; } }

        AudioSource MakeLoop(string n)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.loop = true; s.playOnAwake = false; s.spatialBlend = 0f; s.volume = 0f; s.priority = 64;
            return s;
        }

        void StateChanged(BtmRoundState old, BtmRoundState s)
        {
            if (s.Phase == BtmPhase.Hunt && old.Phase != BtmPhase.Hunt) alarmUntil = Time.time + 8f;
        }

        void DoorImpact(int door, Vector3 p, Vector3 d, int result) { if (result == 2) alarmUntil = Mathf.Max(alarmUntil, Time.time + 5f); }

        void Update()
        {
            if (!head) { cam = Camera.main; head = cam ? cam.transform : null; if (!head) return; }
            if (Time.unscaledTime >= nextCheck)
            {
                nextCheck = Time.unscaledTime + 0.25f;
                var map = BtmMap.At(head.position);
                if (map != current || !started) Apply(map, false);
            }

            // cross-fade: a is the one fading in
            a.volume = Mathf.MoveTowards(a.volume, targetVolume, Time.deltaTime * 0.4f);
            b.volume = Mathf.MoveTowards(b.volume, 0f, Time.deltaTime * 0.4f);
            if (b.volume <= 0f && b.isPlaying) b.Stop();

            // random one-shots around you
            if (current && current.randomSoundSets != null && current.randomSoundSets.Length > 0 && Time.time >= nextOneShot)
            {
                nextOneShot = Time.time + Random.Range(current.randomSoundGap.x, current.randomSoundGap.y);
                var set = current.randomSoundSets[Random.Range(0, current.randomSoundSets.Length)];
                float size = PlayerSize.Current;
                var dir = Random.onUnitSphere; dir.y = Mathf.Abs(dir.y) * 0.4f;
                GameSounds.PlayAt(GameSounds.Pick(set), head.position + dir * Random.Range(6f, 22f) * size, Random.Range(0.35f, 0.7f), 4f * size, 40f * size, Random.Range(0.9f, 1.1f));
            }

            // beacons + alarm
            bool alarmOn = Time.time < alarmUntil && current && current.ambienceLoop.StartsWith("Foundation");
            float speed = Time.time < alarmUntil ? beaconAlarmSpeed : beaconIdleSpeed;
            float intensity = Mathf.Min(20f, Time.time < alarmUntil ? beaconAlarmIntensity : beaconIdleIntensity);
            foreach (var l in beacons)
            {
                if (!l) continue;
                l.transform.Rotate(0f, speed * Time.deltaTime, 0f, Space.World);
                l.intensity = Mathf.MoveTowards(l.intensity, intensity, Time.deltaTime * 10f);
            }
            alarm.volume = Mathf.MoveTowards(alarm.volume, alarmOn ? 0.35f : 0f, Time.deltaTime * 0.8f);
            if (alarm.volume > 0f && !alarm.isPlaying && alarm.clip) alarm.Play();
            else if (alarm.volume <= 0f && alarm.isPlaying) alarm.Stop();
        }

        float targetVolume;

        void Apply(BtmMap map, bool instant)
        {
            started = true;
            current = map;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            if (map)
            {
                RenderSettings.ambientLight = map.ambientLight;
                RenderSettings.fog = map.fog;
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = map.fogColor;
                RenderSettings.fogDensity = map.fogDensity;
                if (cam) { cam.farClipPlane = map.viewDistance; cam.backgroundColor = map.fog ? map.fogColor : Color.black; }
            }
            else
            {
                RenderSettings.ambientLight = lobbyAmbient;
                RenderSettings.fog = false;
                if (cam) { cam.farClipPlane = lobbyViewDistance; cam.backgroundColor = lobbyBackground; }
            }
            string loop = map ? map.ambienceLoop : lobbyLoop;
            var clip = string.IsNullOrEmpty(loop) ? null : GameSounds.Get(loop);
            if (a.clip != clip)
            {
                (a, b) = (b, a); // the old one fades out
                a.clip = clip;
                a.volume = instant ? (map ? map.ambienceVolume : 0.4f) : 0f;
                if (clip) a.Play();
            }
            targetVolume = clip ? (map ? map.ambienceVolume : 0.4f) : 0f;
            nextOneShot = Time.time + 3f;
        }

        /// Applies a map's look right now without changing what's playing (the selector's preview camera).
        public static void ApplyLook(BtmMap map, Camera c)
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = map.ambientLight;
            RenderSettings.fog = map.fog;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = map.fogColor;
            RenderSettings.fogDensity = map.fogDensity;
            if (c) { c.farClipPlane = map.viewDistance; c.backgroundColor = map.fog ? map.fogColor : Color.black; }
        }

        /// Puts the current place's look back (after a preview picture).
        public void Reapply() => Apply(current, true);
    }
}
