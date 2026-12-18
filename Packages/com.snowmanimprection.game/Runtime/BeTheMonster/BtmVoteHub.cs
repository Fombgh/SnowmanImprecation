// Snowman Imprection - Be the Monster: the voting tower in the middle of the lobby
// Each MonoBehaviour lives in its own file named after it: Unity needs that to find the script in builds.
// One big tower with the same screen on all four sides, so everyone can vote from wherever they stand. It
// follows the round:
//   WAITING     how many players are here (a round needs 2), and how it works
//   MAP VOTE    10 seconds: a card per map (a picture taken from the map itself, its description, VOTE and
//               the votes so far)
//   MODE VOTE   10 seconds: REGULAR, SHAPESHIFTER, INFECTION, with what each one does
//   STARTING    the winning map and mode, and the countdown
//   IN A ROUND  the map, the mode, the clock and how many survivors are left (it never says who the
//               monster is)
// Press VOTE with your mitten; press it again to take your vote back. Most votes wins, a tie is random, no
// votes = a random map / Regular.

using System.Collections.Generic;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public class BtmVoteHub : MonoBehaviour
    {
        [Tooltip("Width of each side's screen (metres).")]
        public float width = 4.2f;
        [Tooltip("Height of the screens (metres).")]
        public float height = 3f;
        [Tooltip("How many sides have a screen (1 to 4).")]
        [Range(1, 4)] public int sides = 4;
        public Vector2Int previewSize = new Vector2Int(384, 216);

        class Card
        {
            public Transform root;
            public Renderer frame, picture;
            public TextMesh name, desc, votes;
            public PokeButton button;
        }
        class Face
        {
            public TextMesh status, sub;
            public readonly List<Card> cards = new();
        }

        readonly List<Face> faces = new();
        BtmMap[] maps = new BtmMap[0];
        RenderTexture[] previews = new RenderTexture[0];
        Material[] previewMats = new Material[0], modeMats = new Material[0];
        BtmRound round;
        BtmPhase shownPhase = (BtmPhase)255;
        float nextRefresh;
        static readonly Color Accent = new Color(1f, 0.2f, 0.12f);
        static readonly Color[] ModeColors = { new Color(0.85f, 0.15f, 0.12f), new Color(0.95f, 0.6f, 0.15f), new Color(0.35f, 0.9f, 0.3f) };
        static readonly string[] ModeDesc =
        {
            "One monster hunts everyone else. Survive until the timer runs out.",
            "The monster starts among you, disguised as a snowman. It changes form with the flashlight button. Trust no one.",
            "Everyone the monster kills gets back up as a monster too. The last survivors have to hold out.",
        };

        void Start()
        {
            round = BtmRound.Instance;
            maps = new BtmMap[BtmMap.All.Count];
            for (int i = 0; i < maps.Length; i++) maps[i] = BtmMap.All[i];
            previews = new RenderTexture[maps.Length];
            previewMats = new Material[maps.Length];
            for (int i = 0; i < maps.Length; i++)
            {
                previews[i] = new RenderTexture(previewSize.x, previewSize.y, 16) { name = "Preview " + maps[i].displayName };
                previewMats[i] = PreviewMaterial(previews[i]);
            }
            modeMats = new Material[BtmRules.ModeCount];
            for (int i = 0; i < modeMats.Length; i++) modeMats[i] = PreviewMaterial(ModeTexture(i));

            // the tower
            float half = width * 0.5f + 0.05f;
            BtmUi.Shape(PrimitiveType.Cube, transform, "Tower", new Vector3(0, height * 0.5f + 0.2f, 0), new Vector3(width + 0.1f, height + 0.4f, width + 0.1f), BtmUi.Flat(new Color(0.05f, 0.04f, 0.05f)));
            BtmUi.Shape(PrimitiveType.Cube, transform, "Crown", new Vector3(0, height + 0.5f, 0), new Vector3(width + 0.4f, 0.18f, width + 0.4f), BtmUi.Flat(Accent));
            var beacon = new GameObject("Tower Light").AddComponent<Light>();
            beacon.transform.SetParent(transform, false);
            beacon.transform.localPosition = new Vector3(0, height + 1.2f, 0);
            beacon.type = LightType.Point; beacon.color = new Color(1f, 0.35f, 0.25f); beacon.intensity = 3f; beacon.range = width * 2.5f;
            int n = Mathf.Max(maps.Length, BtmRules.ModeCount);
            for (int sIdx = 0; sIdx < Mathf.Clamp(sides, 1, 4); sIdx++)
            {
                var side = new GameObject("Side " + (sIdx + 1)).transform;
                side.SetParent(transform, false);
                side.localRotation = Quaternion.Euler(0, sIdx * 90f, 0);
                side.localPosition = side.localRotation * new Vector3(0, 0, half);
                faces.Add(BuildFace(side, n));
            }
            StartCoroutine(TakePictures());
            Refresh(true);
        }

        Face BuildFace(Transform side, int n)
        {
            var f = new Face();
            BtmUi.Shape(PrimitiveType.Cube, side, "Screen", new Vector3(0, height / 2f + 0.2f, 0.005f), new Vector3(width, height, 0.02f), BtmUi.Flat(new Color(0.025f, 0.02f, 0.025f)));
            BtmUi.Text(side, "Title", "BE THE MONSTER", new Vector3(0, height - 0.05f, 0.03f), 0.26f, Accent);
            f.status = BtmUi.Text(side, "Status", "", new Vector3(0, height - 0.38f, 0.03f), 0.12f, new Color(1f, 0.85f, 0.45f));
            f.sub = BtmUi.Text(side, "Sub", "", new Vector3(0, height - 0.58f, 0.03f), 0.065f, new Color(0.85f, 0.88f, 1f));
            float gap = 0.12f, cw = (width - 0.3f - gap * (n - 1)) / n, ch = height - 0.95f;
            for (int i = 0; i < n; i++)
            {
                var c = new Card();
                c.root = new GameObject("Card " + (i + 1)).transform;
                c.root.SetParent(side, false);
                c.root.localPosition = new Vector3(-width / 2f + 0.15f + cw / 2f + i * (cw + gap), 0.3f, 0.03f);
                c.frame = BtmUi.Shape(PrimitiveType.Cube, c.root, "Frame", new Vector3(0, ch / 2f, -0.012f), new Vector3(cw + 0.05f, ch + 0.05f, 0.01f), BtmUi.Flat(Color.gray)).GetComponent<Renderer>();
                BtmUi.Shape(PrimitiveType.Cube, c.root, "Back", new Vector3(0, ch / 2f, -0.005f), new Vector3(cw, ch, 0.01f), BtmUi.Flat(new Color(0.04f, 0.035f, 0.045f)));
                c.name = BtmUi.Text(c.root, "Name", "", new Vector3(0, ch - 0.13f, 0.005f), 0.11f, Color.white);
                var pic = BtmUi.Shape(PrimitiveType.Quad, c.root, "Picture", new Vector3(0, ch - 0.62f, 0.001f), new Vector3(cw - 0.1f, (cw - 0.1f) * previewSize.y / previewSize.x, 1f), BtmUi.Flat(Color.black));
                pic.transform.localRotation = Quaternion.Euler(0, 180f, 0); // quads face -Z; the card faces +Z
                c.picture = pic.GetComponent<Renderer>();
                c.desc = BtmUi.Text(c.root, "Description", "", new Vector3(0, ch - 1.02f, 0.005f), 0.042f, new Color(0.9f, 0.9f, 0.95f), TextAnchor.UpperCenter);
                c.votes = BtmUi.Text(c.root, "Votes", "", new Vector3(0, 0.46f, 0.005f), 0.07f, new Color(1f, 0.85f, 0.45f));
                c.button = PokeButton.Create(c.root, "Vote", new Vector3(0, 0.18f, 0.005f), cw * 0.75f, 0.24f, Color.gray, "VOTE", 0.1f);
                int index = i;
                c.button.OnPress += () => Vote(index);
                f.cards.Add(c);
            }
            return f;
        }

        static Material PreviewMaterial(Texture tex)
        {
            Shader sh = null;
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (!sh) sh = Shader.Find("Unlit/Texture");
            var m = new Material(sh) { name = "Vote Picture" };
            m.mainTexture = tex;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            return m;
        }

        /// A small picture for a mode: claw marks (Regular), a snowman with a monster's shadow (Shapeshifter),
        /// a spreading infection (Infection).
        static Texture2D ModeTexture(int mode)
        {
            const int W = 192, H = 108;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "Mode " + mode, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[W * H];
            Color bg = Color.Lerp(Color.black, ModeColors[mode], 0.12f);
            var rnd = new System.Random(mode * 31 + 5);
            var blobs = new List<Vector3>();
            for (int i = 0; i < 9; i++) blobs.Add(new Vector3((float)rnd.NextDouble() * W, (float)rnd.NextDouble() * H, 6f + (float)rnd.NextDouble() * 12f));
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    Color c = bg * (0.7f + 0.3f * y / H);
                    float u = x - W / 2f, v = y - H / 2f;
                    if (mode == 0)
                    {   // three claw slashes
                        for (int k = -1; k <= 1; k++)
                        {
                            float d = Mathf.Abs((u - k * 22f) * 0.8f + v * 0.6f);
                            if (d < 4.5f - Mathf.Abs(v) * 0.05f && Mathf.Abs(v) < 42f) c = Color.Lerp(ModeColors[0], Color.white, 0.15f);
                        }
                    }
                    else if (mode == 1)
                    {   // a snowman (left) whose shadow (right) is a horned monster
                        bool snow = Circle(u + 30, v + 26, 20) || Circle(u + 30, v - 4, 15) || Circle(u + 30, v - 28, 11);
                        bool shadow = Circle(u - 30, v + 22, 24) || Circle(u - 30, v - 10, 18) || (Mathf.Abs(u + 30 + 12) < 3 && v < -18 && v > -40) || (Mathf.Abs(u + 30 - 12) < 3 && v < -18 && v > -40);
                        if (shadow) c = ModeColors[1] * 0.85f;
                        if (snow) c = new Color(0.92f, 0.95f, 1f);
                        if (Circle(u + 26, v - 30, 2) || Circle(u + 34, v - 30, 2)) c = Color.black;
                    }
                    else
                    {   // green infection spreading out from the middle
                        float r = Mathf.Sqrt(u * u + v * v);
                        float field = 0f;
                        foreach (var b in blobs) { float dx = x - b.x, dy = y - b.y; field += b.z * b.z / (dx * dx + dy * dy + 1f); }
                        if (r < 26f || field > 1.2f) c = Color.Lerp(ModeColors[2], Color.black, Mathf.Clamp01(r / 120f));
                        if (Circle(u, v, 9)) c = Color.Lerp(ModeColors[2], Color.white, 0.5f);
                    }
                    px[y * W + x] = c;
                }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        static bool Circle(float x, float y, float r) => x * x + y * y < r * r;

        /// One picture per map from its preview point, one per frame, while the screen is still faded in.
        System.Collections.IEnumerator TakePictures()
        {
            yield return null;
            var go = new GameObject("Map Preview Camera");
            var c = go.AddComponent<Camera>();
            c.enabled = false;
            c.stereoTargetEye = StereoTargetEyeMask.None; // to the texture, not the headset
            c.depth = -10f;
            c.fieldOfView = 70f;
            c.nearClipPlane = 0.1f;
            c.clearFlags = CameraClearFlags.SolidColor;
            var atmo = FindObjectOfType<BtmAtmosphere>();
            for (int i = 0; i < maps.Length; i++)
            {
                var map = maps[i];
                if (!map) continue;
                var p = map.previewPoint ? map.previewPoint : map.transform;
                go.transform.SetPositionAndRotation(p.position, p.rotation);
                BtmAtmosphere.ApplyLook(map, c);
                c.targetTexture = previews[i];
                c.enabled = true;  // rendered with the rest of this frame (works in the built-in pipeline and URP)
                yield return null;
            }
            c.enabled = false;
            c.targetTexture = null;
            Destroy(go);
            if (atmo) atmo.Reapply();
        }

        // ------------------------------------------------------------------ voting
        void Vote(int i)
        {
            if (!round) return;
            var s = round.State;
            if (s.Phase == BtmPhase.VoteMap && i < maps.Length && maps[i])
                BtmPrefs.MapVote = BtmPrefs.MapVote == maps[i].index ? (byte)255 : (byte)maps[i].index;
            else if (s.Phase == BtmPhase.VoteMode && i < BtmRules.ModeCount)
                BtmPrefs.ModeVote = BtmPrefs.ModeVote == i ? (byte)255 : (byte)i;
            else return;
            var me = BtmLocalPlayer.Instance; if (me) me.PrefsChanged();
            Refresh(false);
        }

        void Update()
        {
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.25f;
            Refresh(false);
        }

        void Refresh(bool force)
        {
            if (!round) return;
            var s = round.State;
            bool layout = force || s.Phase != shownPhase;
            shownPhase = s.Phase;
            int players = s.Players.Count;
            int min = Application.isEditor && round.settings.allowSoloInEditor ? 1 : Mathf.Max(1, round.settings.minPlayers);
            string status, sub;
            int secs = Mathf.CeilToInt(round.PhaseSecondsLeft);
            var map = round.RoundMap;
            if (!round.Synced) { status = "JOINING..."; sub = ""; }
            else switch (s.Phase)
            {
                case BtmPhase.Waiting:
                    status = players < min ? $"WAITING FOR PLAYERS  {players}/{min}" : "STARTING...";
                    sub = "With 2 or more players a round starts by itself: map vote, mode vote, then 10 seconds.";
                    break;
                case BtmPhase.VoteMap: status = "VOTE FOR THE MAP  " + secs; sub = "Press VOTE on the map you want. Most votes wins."; break;
                case BtmPhase.VoteMode: status = "VOTE FOR THE MODE  " + secs; sub = (map ? map.displayName.ToUpperInvariant() + " WON THE MAP VOTE.  " : "") + "Now pick how to play."; break;
                case BtmPhase.Starting:
                    status = "ROUND STARTS IN " + secs;
                    sub = (map ? map.displayName.ToUpperInvariant() : "?") + "  -  " + BtmHud.ModeName(s.Mode) + ".  The monster is picked at random when it starts.";
                    break;
                case BtmPhase.HeadStart:
                case BtmPhase.Hunt:
                    status = (s.Phase == BtmPhase.HeadStart ? "THE MONSTER IS COMING  " : "HUNT  ") + BtmUi.Clock(round.PhaseSecondsLeft);
                    sub = (map ? map.displayName.ToUpperInvariant() : "?") + "  -  " + BtmHud.ModeName(s.Mode) + "  -  " + s.SurvivorsAlive + " of " + s.SurvivorsTotal + " survivors left";
                    break;
                default:
                    status = s.Winner == BtmWinner.Monster ? "THE MONSTER WON" : "THE SURVIVORS WON";
                    sub = "The next vote starts in " + secs + " seconds.";
                    break;
            }
            bool modeCards = s.Phase == BtmPhase.VoteMode || s.Phase == BtmPhase.Starting;
            foreach (var f in faces)
            {
                if (f.status.text != status) f.status.text = status;
                if (f.sub.text != sub) f.sub.text = BtmUi.Wrap(sub, 80);
                for (int i = 0; i < f.cards.Count; i++)
                {
                    var c = f.cards[i];
                    bool show;
                    // map cards while waiting and voting for the map, mode cards after; nothing during a round
                    show = !s.InRound && (modeCards ? i < BtmRules.ModeCount : i < maps.Length);
                    if (c.root.gameObject.activeSelf != show) c.root.gameObject.SetActive(show);
                    if (!show) continue;
                    if (modeCards)
                    {
                        var mode = (BtmMode)i;
                        bool mine = BtmPrefs.ModeVote == i, won = s.Phase == BtmPhase.Starting && s.Mode == mode;
                        if (layout)
                        {
                            c.name.text = BtmHud.ModeName(mode); c.name.color = ModeColors[i];
                            c.desc.text = BtmUi.Wrap(ModeDesc[i], 30);
                            c.picture.sharedMaterial = modeMats[i];
                        }
                        int v = s.ModeVotesFor(mode);
                        c.votes.text = s.Phase == BtmPhase.Starting ? (won ? "PLAYING" : "") : (v == 1 ? "1 VOTE" : v + " VOTES");
                        bool canVote = s.Phase == BtmPhase.VoteMode;
                        c.button.gameObject.SetActive(canVote);
                        c.button.SetLabel(mine ? "VOTED" : "VOTE");
                        c.button.SetColor(mine ? ModeColors[i] : ModeColors[i] * 0.4f);
                        c.frame.sharedMaterial = BtmUi.Flat(won || mine ? ModeColors[i] : ModeColors[i] * 0.25f);
                    }
                    else
                    {
                        var m = maps[i];
                        if (!m) continue;
                        bool mine = BtmPrefs.MapVote == m.index;
                        if (layout)
                        {
                            c.name.text = m.displayName.ToUpperInvariant(); c.name.color = m.accent;
                            c.desc.text = BtmUi.Wrap(m.description, 30);
                            c.picture.sharedMaterial = previewMats[i];
                        }
                        int v = s.VotesFor((byte)m.index);
                        bool canVote = s.Phase == BtmPhase.VoteMap;
                        c.votes.text = canVote ? (v == 1 ? "1 VOTE" : v + " VOTES") : "";
                        c.button.gameObject.SetActive(canVote);
                        c.button.SetLabel(mine ? "VOTED" : "VOTE");
                        c.button.SetColor(mine ? m.accent : m.accent * 0.4f);
                        c.frame.sharedMaterial = BtmUi.Flat(mine ? m.accent : m.accent * 0.2f);
                    }
                }
            }
        }
    }
}
