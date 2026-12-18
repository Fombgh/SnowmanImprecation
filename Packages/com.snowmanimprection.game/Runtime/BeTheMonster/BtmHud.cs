// Snowman Imprection - Be the Monster: what you see and hear about the round
// On the Player rig (Build Game Scene adds it). Kept small so it doesn't cover your view:
//   * a watch on your left wrist: your role, hits left (hearts), the timer and survivors left
//   * a status line low in your view during a round (timer and survivors)
//   * announcements that float in front of you and drift after your view slowly (no head-locked text):
//     round starting, your role, the hunt begins, who was caught, who won
//   * a red edge vignette that grows with the hits you've taken and pulses when you're knocked down
//   * fades to black when you're moved between the lobby and a map, and the dimmed den countdown for the
//     monster during the head start
// It also plays the round's effects and sounds (punches, finishers, grabs, countdown beeps, stings).

using System.Collections;
using SnowmanImprection.Audio;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    [DefaultExecutionOrder(300)]
    public class BtmHud : MonoBehaviour
    {
        [Tooltip("How far in front of you announcements float (metres, real size).")]
        public float panelDistance = 2.2f;
        [Tooltip("Announcements start following your view when it turns more than this many degrees away.")]
        public float followAngle = 28f;

        Transform cam, wristRoot, panel;
        TextMesh title, subtitle, status, wrist, den;
        Renderer fade, vignette;
        Material fadeMat, vignetteMat;
        float fadeAlpha, flashAlpha, titleUntil, titleShown;
        Color flashColor, titleColor = Color.white;
        float vignetteLevel, vignettePulse;
        BtmRound round;
        int lastBeep = -1;
        static bool? hasHeart;

        void Start()
        {
            var loco = GetComponent<Locomotion.ArmLocomotion>();
            cam = loco && loco.head ? loco.head : Camera.main ? Camera.main.transform : transform;
            round = BtmRound.Instance;
            BuildScreen();
            BuildPanel();
            BuildWrist(loco);
            if (round)
            {
                round.OnStateChanged += StateChanged;
                round.OnPunched += Punched;
                round.OnEliminated += Eliminated;
                round.OnGrabbed += Grabbed;
                round.OnReleased += Released;
            }
            fadeAlpha = 1f; // fade in when the scene starts (covers the map preview pictures being taken)
            StartCoroutine(FadeTo(0f, 1.2f));
        }

        void OnDestroy()
        {
            if (!round) return;
            round.OnStateChanged -= StateChanged;
            round.OnPunched -= Punched;
            round.OnEliminated -= Eliminated;
            round.OnGrabbed -= Grabbed;
            round.OnReleased -= Released;
        }

        // ================================================================== building
        void BuildScreen()
        {
            var c = cam.GetComponent<Camera>();
            float near = c ? c.nearClipPlane : 0.02f;
            float d = Mathf.Max(near * 1.6f, 0.032f) / Mathf.Max(0.0001f, cam.lossyScale.z);

            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "Btm Fade";
            Destroy(q.GetComponent<Collider>());
            q.layer = cam.gameObject.layer;
            q.transform.SetParent(cam, false);
            q.transform.localPosition = new Vector3(0, 0, d);
            q.transform.localScale = Vector3.one * d * 6f;
            fadeMat = BtmUi.Fade(new Color(0, 0, 0, 0), 4001);
            fade = q.GetComponent<Renderer>();
            fade.sharedMaterial = fadeMat;
            fade.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var v = new GameObject("Btm Vignette");
            v.layer = cam.gameObject.layer;
            v.transform.SetParent(cam, false);
            v.transform.localPosition = new Vector3(0, 0, d * 1.02f);
            v.transform.localScale = Vector3.one * d;
            v.AddComponent<MeshFilter>().sharedMesh = RingMesh(0.55f, 3.2f, 40);
            vignette = v.AddComponent<MeshRenderer>();
            vignetteMat = BtmUi.Fade(new Color(0.75f, 0f, 0f, 0f), 4000);
            vignette.sharedMaterial = vignetteMat;
            vignette.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            vignette.enabled = false;
        }

        /// A flat ring: clear inside, solid at the edge (vertex alpha), so only the edge of your view tints.
        static Mesh RingMesh(float inner, float outer, int seg)
        {
            var m = new Mesh { name = "Btm Vignette" };
            var v = new Vector3[seg * 2]; var col = new Color[seg * 2]; var tri = new int[seg * 6];
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                v[i * 2] = dir * inner; v[i * 2 + 1] = dir * outer;
                col[i * 2] = new Color(1, 1, 1, 0); col[i * 2 + 1] = Color.white;
                int n = (i + 1) % seg;
                tri[i * 6] = i * 2; tri[i * 6 + 1] = n * 2; tri[i * 6 + 2] = i * 2 + 1;
                tri[i * 6 + 3] = n * 2; tri[i * 6 + 4] = n * 2 + 1; tri[i * 6 + 5] = i * 2 + 1;
            }
            m.vertices = v; m.colors = col; m.triangles = tri;
            m.RecalculateBounds();
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 100f); // never culled
            return m;
        }

        void BuildPanel()
        {
            panel = new GameObject("Btm Announcements").transform;
            float s = PlayerSize.Current;
            panel.localScale = Vector3.one * s;
            title = BtmUi.Text(panel, "Title", "", new Vector3(0, 0.18f, 0), 0.16f, Color.white, TextAnchor.MiddleCenter, false);
            subtitle = BtmUi.Text(panel, "Subtitle", "", new Vector3(0, -0.02f, 0), 0.06f, new Color(1f, 1f, 1f, 0.9f), TextAnchor.MiddleCenter, false);
            status = BtmUi.Text(panel, "Status", "", new Vector3(0, -0.62f, 0), 0.045f, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleCenter, false);
            den = BtmUi.Text(panel, "Den", "", new Vector3(0, 0.45f, 0), 0.08f, new Color(1f, 0.4f, 0.3f), TextAnchor.MiddleCenter, false);
            // drawn over the world (but under the fade), with their own copy of the font material
            var src = title.GetComponent<Renderer>().sharedMaterial;
            if (src)
            {
                var hudMat = new Material(src) { name = "Btm HUD Text", renderQueue = 4002 };
                foreach (var t in new[] { title, subtitle, status, den }) t.GetComponent<Renderer>().sharedMaterial = hudMat;
            }
            SnapPanel();
        }

        void BuildWrist(Locomotion.ArmLocomotion loco)
        {
            var hand = loco ? (loco.leftHandVisual ? loco.leftHandVisual : loco.leftController) : null;
            if (!hand) return;
            wristRoot = new GameObject("Btm Watch").transform;
            wristRoot.SetParent(hand, false);
            float ps = Mathf.Max(0.0001f, hand.lossyScale.x);
            wristRoot.localScale = Vector3.one * (PlayerSize.Current / ps);
            // on the back of the wrist, readable when you turn your hand to look at it
            wristRoot.localPosition = new Vector3(0, 0.055f, -0.09f) * (PlayerSize.Current / ps);
            wristRoot.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            BtmUi.Shape(PrimitiveType.Cube, wristRoot, "Face", new Vector3(0, 0, -0.004f), new Vector3(0.11f, 0.075f, 0.006f), BtmUi.Flat(new Color(0.03f, 0.03f, 0.04f)));
            wrist = BtmUi.Text(wristRoot, "Text", "", new Vector3(0, 0, 0.001f), 0.013f, Color.white);
        }

        // ================================================================== public
        public void Announce(string big, string small, Color color, float seconds = 3.5f)
        {
            title.text = big; subtitle.text = small; titleColor = color;
            titleUntil = Time.time + seconds;
            titleShown = 0f;
            SnapPanel();
        }

        public void Flash(Color c) { flashColor = c; flashAlpha = c.a; }

        public IEnumerator FadeTo(float alpha, float seconds)
        {
            float from = fadeAlpha;
            for (float t = 0; t < seconds; t += Time.deltaTime) { fadeAlpha = Mathf.Lerp(from, alpha, t / seconds); yield return null; }
            fadeAlpha = alpha;
        }

        public static string Hearts(int left, int max)
        {
            if (hasHeart == null) hasHeart = BtmUi.Font && BtmUi.Font.HasCharacter('\u2665');
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < max; i++) sb.Append(i < left ? (hasHeart.Value ? "\u2665" : "O") : (hasHeart.Value ? "\u2661" : "-")).Append(i < max - 1 ? " " : "");
            return sb.ToString();
        }

        // ================================================================== round events
        void StateChanged(BtmRoundState old, BtmRoundState s)
        {
            if (old.Phase == s.Phase && old.RoundId == s.RoundId) return;
            var me = s.Find(BtmPlayers.LocalId);
            var def = round.RoundMonster;
            string monsterName = def != null ? def.displayName.ToUpperInvariant() : "THE MONSTER";
            switch (s.Phase)
            {
                case BtmPhase.Countdown:
                    if (me != null && me.Ready) Announce("GET READY", "The round starts in " + Mathf.CeilToInt(round.PhaseSecondsLeft) + " seconds", new Color(1f, 0.85f, 0.4f), 2.5f);
                    break;
                case BtmPhase.HeadStart:
                    var map = round.RoundMap;
                    string where = map ? map.displayName.ToUpperInvariant() : "";
                    if (me != null && me.Role == BtmRole.Monster)
                        Announce("YOU ARE " + monsterName, where + "  -  " + MonsterRoster.MovementLabel(def != null ? def.movement : MonsterMovement.GorillaArms) +
                                 "\nPunch 3 times, or grab and finish them", def != null ? def.accent : Color.red, 5f);
                    else if (me != null && me.Role == BtmRole.Survivor)
                        Announce("YOU ARE A SURVIVOR", where + "  -  Hide! " + BtmPlayers.NameOf(s.MonsterId) + " is " + monsterName +
                                 "\nand gets out in " + Mathf.CeilToInt(round.PhaseSecondsLeft) + " seconds", new Color(0.5f, 0.85f, 1f), 5f);
                    else Announce("ROUND STARTED", BtmPlayers.NameOf(s.MonsterId) + " is " + monsterName + " on " + where + "\nPress PLAY to join the next round", Color.white, 4f);
                    GameSounds.PlayAt(GameSounds.Get("Btm_Alarm"), cam.position, 0.5f, 1f, 10f);
                    break;
                case BtmPhase.Hunt:
                    if (me != null && me.Role == BtmRole.Monster) Announce("HUNT", "Find them before the timer runs out", def != null ? def.accent : Color.red, 2.5f);
                    else if (me != null && me.Role == BtmRole.Survivor) Announce("THE MONSTER IS LOOSE", "Survive for " + BtmUi.Clock(round.PhaseSecondsLeft), new Color(1f, 0.3f, 0.25f), 3f);
                    GameSounds.PlayAt(GameSounds.Get("Btm_HuntStart"), cam.position, 0.8f, 1f, 10f);
                    break;
                case BtmPhase.RoundOver:
                    bool monsterWon = s.Winner == BtmWinner.Monster;
                    string why = s.Reason == BtmEndReason.AllCaught ? "Every survivor was caught" :
                        s.Reason == BtmEndReason.TimeUp ? (s.SurvivorsAlive == 1 ? "1 survivor made it" : s.SurvivorsAlive + " survivors made it") :
                        s.Reason == BtmEndReason.MonsterLeft ? "The monster left" : "The survivors left";
                    Announce(monsterWon ? "THE MONSTER WINS" : "THE SURVIVORS ESCAPED", why, monsterWon ? new Color(1f, 0.2f, 0.15f) : new Color(0.45f, 1f, 0.6f), 6f);
                    GameSounds.PlayAt(GameSounds.Get(monsterWon ? "Btm_WinMonster" : "Btm_WinSurvivors"), cam.position, 0.9f, 1f, 10f);
                    break;
            }
        }

        void Punched(uint victim, Vector3 point, Vector3 push, int hits, bool elim, uint by)
        {
            BtmFx.Punch(point, push, PlayerSize.Current, round.RoundMonster);
            if (victim != BtmPlayers.LocalId) return;
            vignettePulse = 1f;
            Flash(new Color(0.8f, 0f, 0f, 0.35f));
            int left = round.settings.maxHits - hits;
            if (!elim) Announce("HIT!", left == 1 ? "One more and you're caught - get up and run" : left + " hits left", new Color(1f, 0.35f, 0.3f), 1.6f);
        }

        void Eliminated(uint victim, ElimStyle style, Vector3 at, Vector3 dir, uint by)
        {
            bool mine = victim == BtmPlayers.LocalId;
            Vector3 head = at;
            if (BtmPlayers.TryGetPose(victim, out var h, out _, out _)) head = h;
            BtmFx.Eliminate(head, style, dir, PlayerSize.Current, mine);
            if (mine) { Flash(new Color(0f, 0f, 0f, 0.7f)); return; }
            string how = style == ElimStyle.Limb ? "torn apart" : style == ElimStyle.Head ? "beheaded" : style == ElimStyle.Body ? "smashed" : "caught";
            int alive = round.State.SurvivorsAlive;
            Announce(BtmPlayers.NameOf(victim).ToUpperInvariant() + " WAS " + how.ToUpperInvariant(),
                alive == 1 ? "1 survivor left" : alive + " survivors left", new Color(1f, 0.45f, 0.35f), 2.5f);
        }

        void Grabbed(uint victim, uint monster, int hand)
        {
            if (victim != BtmPlayers.LocalId) return;
            Announce("GRABBED!", "", new Color(1f, 0.3f, 0.25f), 1.2f);
            Flash(new Color(0.6f, 0f, 0f, 0.3f));
            BtmUi.Buzz(null, 0.8f, 0.3f);
        }

        void Released(uint victim, Vector3 vel)
        {
            if (victim == BtmPlayers.LocalId) GameSounds.PlayAt(GameSounds.Pick("Btm_Whoosh"), cam.position, 0.7f, 1f, 10f);
        }

        // ================================================================== every frame
        void LateUpdate()
        {
            if (!round) return;
            var s = round.State;
            var me = s.Find(BtmPlayers.LocalId);
            float size = PlayerSize.Current;

            // ---- screen
            flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, Time.deltaTime * 0.9f);
            float a = Mathf.Max(fadeAlpha, flashAlpha);
            Color fc = fadeAlpha >= flashAlpha ? Color.black : flashColor;
            bool denWait = me != null && me.Role == BtmRole.Monster && s.Phase == BtmPhase.HeadStart;
            if (denWait && fadeAlpha < 0.55f) { a = Mathf.Max(a, 0.55f); fc = Color.black; }
            fc.a = a;
            BtmUi.SetColor(fadeMat, fc);
            fade.enabled = a > 0.002f;

            int hits = me != null && me.Role == BtmRole.Survivor && s.InRound ? me.Hits : 0;
            bool knocked = me != null && Time.time < me.KnockedUntil;
            vignettePulse = Mathf.MoveTowards(vignettePulse, knocked ? 0.6f : 0f, Time.deltaTime * 1.2f);
            vignetteLevel = Mathf.MoveTowards(vignetteLevel, hits * 0.22f, Time.deltaTime);
            float va = Mathf.Clamp01(vignetteLevel + vignettePulse * (0.6f + 0.4f * Mathf.Sin(Time.time * 9f)));
            BtmUi.SetColor(vignetteMat, new Color(0.7f, 0f, 0.02f, va));
            vignette.enabled = va > 0.01f;

            // ---- floating panel follows your view lazily
            Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            if (fwd.sqrMagnitude > 0.5f)
            {
                Vector3 toPanel = Vector3.ProjectOnPlane(panel.position - cam.position, Vector3.up);
                if (Vector3.Angle(toPanel, fwd) > followAngle || toPanel.magnitude > panelDistance * size * 1.6f) follow = true;
                if (follow)
                {
                    Vector3 want = cam.position + fwd * panelDistance * size;
                    panel.position = Vector3.Lerp(panel.position, want, 1f - Mathf.Exp(-4f * Time.deltaTime));
                    if (Vector3.Distance(panel.position, want) < 0.05f * size) follow = false;
                }
                else panel.position = new Vector3(panel.position.x, Mathf.Lerp(panel.position.y, cam.position.y, 1f - Mathf.Exp(-4f * Time.deltaTime)), panel.position.z);
                panel.rotation = Quaternion.LookRotation(cam.position - panel.position); // +Z towards you
            }

            titleShown = Mathf.MoveTowards(titleShown, Time.time < titleUntil ? 1f : 0f, Time.deltaTime * 3f);
            title.color = new Color(titleColor.r, titleColor.g, titleColor.b, titleShown);
            subtitle.color = new Color(1f, 1f, 1f, titleShown * 0.9f);

            den.text = denWait ? "THE HUNT BEGINS IN " + Mathf.CeilToInt(round.PhaseSecondsLeft) : "";

            string line = "";
            if (s.Phase == BtmPhase.Hunt || s.Phase == BtmPhase.HeadStart)
                line = BtmUi.Clock(round.PhaseSecondsLeft) + "   " + s.SurvivorsAlive + "/" + s.SurvivorsTotal + " SURVIVORS";
            if (status.text != line) status.text = line;

            // countdown beeps for the last 5 seconds
            if (s.Phase == BtmPhase.Countdown || (denWait && s.Phase == BtmPhase.HeadStart))
            {
                int sec = Mathf.CeilToInt(round.PhaseSecondsLeft);
                if (sec != lastBeep && sec <= 5 && sec > 0) GameSounds.PlayAt(GameSounds.Get("Btm_Countdown"), cam.position, 0.6f, 1f, 10f, sec == 1 ? 1.5f : 1f);
                lastBeep = sec;
            }

            // ---- wrist
            if (wrist) wrist.text = WristText(s, me);
        }

        bool follow;

        void SnapPanel()
        {
            if (!cam || !panel) return;
            Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            panel.position = cam.position + fwd.normalized * panelDistance * PlayerSize.Current;
            panel.rotation = Quaternion.LookRotation(cam.position - panel.position);
        }

        string WristText(BtmRoundState s, BtmPlayerEntry me)
        {
            if (me == null) return "BE THE MONSTER\nconnecting...";
            if (!s.InRound)
            {
                string st = s.Phase == BtmPhase.Countdown ? "STARTS IN " + Mathf.CeilToInt(round.PhaseSecondsLeft) : "LOBBY";
                return st + "\n" + (me.Ready ? "READY" : "press PLAY") + "\n" + s.ReadyCount + "/" + s.Players.Count + " ready";
            }
            string role = me.Role == BtmRole.Monster ? (round.RoundMonster != null ? round.RoundMonster.displayName.ToUpperInvariant() : "MONSTER")
                : me.Role == BtmRole.Survivor ? (me.Eliminated ? "CAUGHT" : "SURVIVOR") : "WATCHING";
            string second = me.Role == BtmRole.Survivor && !me.Eliminated ? Hearts(round.settings.maxHits - me.Hits, round.settings.maxHits)
                : me.Role == BtmRole.Monster ? (s.Phase == BtmPhase.HeadStart ? "IN THE DEN" : "HUNTING") : "";
            return role + "\n" + second + "\n" + BtmUi.Clock(round.PhaseSecondsLeft) + "  " + s.SurvivorsAlive + " left";
        }
    }
}
