// Snowman Imprection - Be the Monster: the pinger
// On the Player rig (Build Game Scene adds it). Every so often during the hunt a sonar ping goes off for
// everyone and, for a few seconds, shows where people are, through walls:
//   * the monster sees every survivor still alive, in BLUE
//   * survivors see the other survivors in BLUE and the monster (every monster, in Infection) in RED
//   * a shapeshifter in disguise shows up BLUE to survivors (it looks like one of them)
// Each person is a glowing outline of their body with a marker above it. It fades in and out with the ping.
// The ping times come from the round timer, so everyone's ping goes off at the same moment.

using System.Collections.Generic;
using SnowmanImprection.Audio;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    [DefaultExecutionOrder(310)]
    public class BtmPinger : MonoBehaviour
    {
        [Tooltip("Seconds between pings during the hunt.")]
        public float interval = 60f;
        [Tooltip("Seconds a ping shows people for.")]
        public float showSeconds = 4f;
        public Color survivorColor = new Color(0.25f, 0.6f, 1f);
        public Color monsterColor = new Color(1f, 0.12f, 0.1f);

        class Marker { public Transform root, body, tip; public Material mat; }
        readonly List<Marker> markers = new();
        BtmRound round;
        Transform cam;
        int lastPing = -1;
        float pingAt = -99f;
        static Shader xray;

        /// Seconds until the next ping (or 0 when there's no hunt).
        public float NextPingIn { get; private set; }
        public bool Showing => Time.time - pingAt < showSeconds;

        void Start()
        {
            round = BtmRound.Instance;
            var loco = GetComponent<Locomotion.ArmLocomotion>();
            cam = loco && loco.head ? loco.head : Camera.main ? Camera.main.transform : transform;
        }

        void OnDestroy() { foreach (var m in markers) if (m.root) Destroy(m.root.gameObject); }

        static Material XRay(Color c)
        {
            if (!xray) xray = Shader.Find("UI/Default");
            if (!xray) xray = Shader.Find("Sprites/Default");
            var m = new Material(xray) { name = "Btm Ping", renderQueue = 3990 };
            m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always); // seen through walls
            BtmUi.SetColor(m, c);
            return m;
        }

        Marker Get(int i)
        {
            while (markers.Count <= i)
            {
                var root = new GameObject("Ping Marker").transform;
                var mat = XRay(survivorColor);
                var body = BtmUi.Shape(PrimitiveType.Capsule, root, "Body", Vector3.zero, Vector3.one, mat).transform;
                var tip = BtmUi.Shape(PrimitiveType.Cube, root, "Marker", Vector3.zero, Vector3.one, mat).transform;
                tip.localRotation = Quaternion.Euler(45f, 0f, 45f);
                root.gameObject.SetActive(false);
                markers.Add(new Marker { root = root, body = body, tip = tip, mat = mat });
            }
            return markers[i];
        }

        void LateUpdate()
        {
            if (!round) return;
            var s = round.State;
            var me = s.Find(BtmPlayers.LocalId);
            bool hunt = s.Phase == BtmPhase.Hunt;
            if (!hunt) { NextPingIn = 0f; lastPing = -1; Hide(0); return; }

            // the same moments on every headset: from the round clock
            float elapsed = round.settings.HuntSeconds(round.State.PlayersInRound) - round.PhaseSecondsLeft;
            int n = Mathf.FloorToInt(elapsed / Mathf.Max(5f, interval));
            NextPingIn = (n + 1) * interval - elapsed;
            if (n != lastPing)
            {
                if (lastPing >= 0 && n > 0)
                {
                    pingAt = Time.time;
                    if (cam) GameSounds.PlayAt(GameSounds.Get("Btm_Ping"), cam.position, 0.45f, 5f, 10f);
                }
                lastPing = n;
            }

            float t = Time.time - pingAt;
            bool playing = me != null && s.InRound && ((me.Role == BtmRole.Monster) || me.AliveSurvivor);
            if (!playing || t > showSeconds) { Hide(0); return; }
            float alpha = Mathf.Clamp01(t * 4f) * Mathf.Clamp01((showSeconds - t) * 1.5f) * (0.55f + 0.2f * Mathf.Sin(t * 9f));

            float size = PlayerSize.Current;
            int used = 0;
            bool iAmMonster = me.Role == BtmRole.Monster;
            foreach (var p in s.Players)
            {
                if (p.Id == BtmPlayers.LocalId) continue;
                bool showIt; Color c;
                if (p.Role == BtmRole.Monster)
                {
                    if (iAmMonster) continue;
                    showIt = true; c = p.Disguised ? survivorColor : monsterColor;
                }
                else if (p.AliveSurvivor) { showIt = true; c = survivorColor; }
                else continue;
                if (!showIt || !BtmPlayers.TryGetPose(p.Id, out var head, out _, out _)) continue;
                var m = Get(used++);
                if (!m.root.gameObject.activeSelf) m.root.gameObject.SetActive(true);
                bool big = p.Role == BtmRole.Monster && !p.Disguised;
                var def = big ? round.MonsterOf(p.Id) : null;
                float h = (big ? 1.6f * (def != null ? def.eyeHeightScale : 1.15f) : 1.1f) * size;
                float w = (big ? 0.9f : 0.62f) * size;
                m.root.position = head;
                m.body.localPosition = Vector3.down * h * 0.5f;
                m.body.localScale = new Vector3(w, h * 0.5f, w);
                m.tip.localPosition = Vector3.up * (0.35f + 0.06f * Mathf.Sin(Time.time * 4f)) * size;
                m.tip.localScale = Vector3.one * 0.14f * size;
                // far away people stay big enough to see
                float d = cam ? Vector3.Distance(cam.position, head) : 1f;
                float grow = Mathf.Max(1f, d / (25f * size));
                m.tip.localScale *= grow;
                BtmUi.SetColor(m.mat, new Color(c.r, c.g, c.b, alpha));
            }
            Hide(used);
        }

        void Hide(int from)
        {
            for (int i = from; i < markers.Count; i++) if (markers[i].root.gameObject.activeSelf) markers[i].root.gameObject.SetActive(false);
        }
    }
}
