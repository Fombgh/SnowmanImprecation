// Snowman Imprection - Be the Monster: atmosphere
// Each map has its own feel (BtmMap's atmosphere settings). Every quarter second this checks which map your
// head is on (or the lobby) and, when it changes, switches the fog, ambient light, how far the camera draws,
// the looping ambience (cross-faded) and the random one-shots around you (birds and branches in the forest,
// drips and falling rocks in the cave, distant clanks in the facility). It also runs the Foundation's red
// emergency beacons, which spin up with an alarm when the hunt begins and when a blast door is broken.
// Night vision: while you're the monster (NightVision, set by BtmLocalPlayer) the dark is lifted: brighter,
// greener ambient light and thinner fog, faded in over a second (BtmHud adds the green tint).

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

        /// You're the monster: see in the dark.
        public static bool NightVision;
        [Header("Night vision (the monster)")]
        public Color nightVisionAmbient = new Color(0.3f, 0.48f, 0.3f);
        [Range(0f, 1f)] public float nightVisionFog = 0.3f;
        float nv;
        Color baseSky, baseEquator, baseGround, baseFog; float baseDensity; bool baseFogOn;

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
            alarm.volume = Mathf.MoveTowards(alarm.volume, alarmOn ? 0.25f : 0f, Time.deltaTime * 0.8f);

            // night vision
            float want = NightVision ? 1f : 0f;
            if (!Mathf.Approximately(nv, want) || NightVision)
            {
                nv = Mathf.MoveTowards(nv, want, Time.deltaTime);
                ApplyLight();
            }
            if (alarm.volume > 0f && !alarm.isPlaying && alarm.clip) alarm.Play();
            else if (alarm.volume <= 0f && alarm.isPlaying) alarm.Stop();
        }

        float targetVolume;

        void ApplyLight()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            Color nvc = nightVisionAmbient;
            RenderSettings.ambientSkyColor = Color.Lerp(baseSky, nvc * 1.2f, nv);
            RenderSettings.ambientEquatorColor = Color.Lerp(baseEquator, nvc, nv);
            RenderSettings.ambientGroundColor = Color.Lerp(baseGround, nvc * 0.7f, nv);
            RenderSettings.ambientLight = RenderSettings.ambientEquatorColor;
            RenderSettings.fog = baseFogOn;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Color.Lerp(baseFog, new Color(0.04f, 0.09f, 0.04f), nv);
            RenderSettings.fogDensity = baseDensity * Mathf.Lerp(1f, nightVisionFog, nv);
        }

        void Apply(BtmMap map, bool instant)
        {
            started = true;
            current = map;
            SunsFor(map);
            if (map)
            {
                baseSky = map.ambientSky; baseEquator = map.ambientLight; baseGround = map.ambientGround;
                baseFogOn = map.fog; baseFog = map.fogColor; baseDensity = map.fogDensity;
                if (cam) { cam.farClipPlane = map.viewDistance; cam.backgroundColor = map.fog ? map.fogColor : Color.black; }
            }
            else
            {
                baseSky = lobbyAmbient * 1.3f; baseEquator = lobbyAmbient; baseGround = lobbyAmbient * 0.6f;
                baseFogOn = false; baseFog = lobbyBackground; baseDensity = 0f;
                if (cam) { cam.farClipPlane = lobbyViewDistance; cam.backgroundColor = lobbyBackground; }
            }
            ApplyLight();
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
            SunsFor(map);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = map.ambientSky;
            RenderSettings.ambientEquatorColor = map.ambientLight;
            RenderSettings.ambientGroundColor = map.ambientGround;
            RenderSettings.fog = map.fog;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = map.fogColor;
            RenderSettings.fogDensity = map.fogDensity;
            if (c) { c.farClipPlane = map.viewDistance; c.backgroundColor = map.fog ? map.fogColor : Color.black; }
        }

        /// Each map's moonlight is only on while that map is the one shown (directional lights light everything).
        static void SunsFor(BtmMap map)
        {
            foreach (var m in BtmMap.All) if (m && m.sun) m.sun.enabled = m == map;
        }

        /// Puts the current place's look back (after a preview picture).
        public void Reapply() => Apply(current, true);
    }
}
