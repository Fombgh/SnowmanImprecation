// Snowman Imprection - lobby computer
// "Snowman OS": the screen and keyboard of the lobby computer model (LobbyComputer.fbx).
// Put this on the model's root. When the game starts it finds the Screen and every Key_* object,
// makes the keys pressable with your mittens (KeyPresser) and draws the interface on the screen.
//
// Tabs (UP / DOWN arrows change tab, like the list on the left of the screen):
//   ROOM        type a code, ENTER joins it.  OPTION 1 quick join, OPTION 2 leave, OPTION 3 random code
//   NAME        type a name, ENTER saves it
//   COLOR       OPTION 1/2/3 pick red/green/blue, number keys 0-9 set it, ENTER saves (your snow, mittens and hat)
//   MICROPHONE  OPTION 1 mic on/off, OPTION 2 mic volume, OPTION 3 voice volume (other players)
//   PLAYERS     who is in your room. 1-9 pick a player, 0 next page. OPTION 1 mute, OPTION 2 block,
//               OPTION 3 report (press again to change the reason, ENTER sends it)
//   SHOP        what the shop box next to the computer sells (a free pickaxe for now). 1-9 pick, ENTER buys:
//               the box shakes, opens its door and the item is inside
//   CREDITS
// BACKSPACE deletes the last letter on the Room and Name tabs.
//
// Everything is drawn with quads and TextMesh on a 1600 x 900 grid laid over the Screen object,
// so it needs no Canvas, no TextMeshPro and works the same on Quest and PC.

using System.Collections.Generic;
using SnowmanImprection.Net;
using UnityEngine;

namespace SnowmanImprection.Lobby
{
    public class SnowmanOS : MonoBehaviour
    {
        public enum Tab { Room, Name, Color, Microphone, Players, Shop, Credits }
        public enum StartMode { DoNothing, QuickJoin, JoinCode }

        [Tooltip("What to do when the game starts, before anyone touches the computer.")]
        public StartMode onStart = StartMode.QuickJoin;
        public string startCode = "SNOWMAN";

        [Header("Parts (found by name when empty)")]
        [Tooltip("The model's Screen object. The interface is drawn just in front of it.")]
        public Renderer screen;
        [Tooltip("Monospace font for the screen. Falls back to Unity's built-in font.")]
        public Font font;
        [Tooltip("Unlit material for the screen's boxes (white; each box gets its own colour). Made at runtime when empty.")]
        public Material uiMaterial;

        [Header("Look")]
        [Tooltip("Makes all the screen text bigger or smaller.")]
        [Range(0.5f, 2f)] public float textSize = 1f;
        public Color background = new Color32(6, 8, 14, 255);
        public Color panel = new Color32(14, 19, 30, 255);
        public Color line = new Color32(225, 235, 250, 255);
        public Color text = new Color32(238, 244, 255, 255);
        public Color dim = new Color32(120, 135, 160, 255);
        public Color accent = new Color32(139, 195, 74, 255);   // the green from the example
        public Color warn = new Color32(235, 90, 80, 255);
        public Color amber = new Color32(240, 190, 70, 255);

        [Header("Credits (one line each, blank = gap)")]
        public string[] credits =
        {
            "SNOWMAN IMPRECTION", "", "A GAME BY", "FOMBGH", "", "SNOWMAN OS V1.0", "", "THANKS FOR PLAYING!"
        };

        public const int NameMax = 12;
        static readonly float[] MicSteps = { 0.25f, 0.5f, 0.75f, 1f, 1.5f, 2f, 3f };
        static readonly float[] VoiceSteps = { 0f, 0.25f, 0.5f, 0.75f, 1f, 1.5f, 2f };
        static readonly string[] TabNames = { "ROOM", "NAME", "COLOR", "MICROPHONE", "PLAYERS", "SHOP", "CREDITS" };

        // ------------------------------------------------------------------ state
        public Tab CurrentTab { get; private set; } = Tab.Room;
        string typedName = "";
        int[] rgb = { 5, 0, 0 };
        int colorChannel;
        int selectedPlayer, playerPage;
        uint reportTarget; int reportReason; float reportUntil; // report waiting for ENTER
        string toast = ""; float toastUntil;
        bool started, built;
        float nextRefresh, nextOnlinePoll;

        // ------------------------------------------------------------------ drawing objects
        Transform ui;
        Material quadMat;
        MaterialPropertyBlock mpb;
        float charScale = 0.1f; // TextMesh: 1 unit of characterSize = fontSize * 0.1 units of em
        const int FontSize = 64;

        readonly Dictionary<Tab, Transform> pages = new();
        readonly List<(Renderer r, Color c)> tabBg = new();
        readonly List<TextMesh> tabLabels = new();
        TextMesh statusNet, statusRoom, statusMic, footer, toastText;
        Renderer statusDot;

        // room
        TextMesh roomCurrent, roomCount, roomOnline;
        readonly List<TextMesh> codeChars = new(); readonly List<Renderer> codeLines = new();
        // name
        TextMesh nameCurrent, nameHint;
        readonly List<TextMesh> nameChars = new(); readonly List<Renderer> nameLines = new();
        // color
        readonly Renderer[,] colorCells = new Renderer[3, 9];
        readonly Renderer[] colorRowBg = new Renderer[3];
        readonly TextMesh[] colorValues = new TextMesh[3];
        readonly List<Renderer> previewSnow = new(), previewHat = new(), previewMitten = new();
        // mic
        TextMesh micState, micVol, voiceVol, micWarn;
        Renderer micPill;
        readonly Renderer[] micMeter = new Renderer[20];
        readonly Renderer[] micVolCells = new Renderer[MicSteps.Length], voiceVolCells = new Renderer[VoiceSteps.Length];
        // players
        TextMesh playersTitle, playersEmpty, playersPage;
        readonly List<(Renderer bg, Renderer swatch, Renderer talk, TextMesh num, TextMesh name, TextMesh info)> playerRows = new();

        // ------------------------------------------------------------------ setup
        void Start()
        {
            typedName = GameComputerAPI.PlayerName;
            LoadColor();
            Build();
        }

        void LoadColor()
        {
            Color32 c = GameComputerAPI.PlayerColor;
            rgb[0] = Mathf.RoundToInt(c.r / 255f * 9f); rgb[1] = Mathf.RoundToInt(c.g / 255f * 9f); rgb[2] = Mathf.RoundToInt(c.b / 255f * 9f);
        }

        /// Hooks up the keys and draws the interface. Safe to call again (rebuilds the screen).
        public void Build()
        {
            if (!screen)
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                    if (r.name == "Screen" || r.name.StartsWith("Screen.")) { screen = r; break; }
            if (!font) font = DefaultFont();

            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (!OSKey.TryParse(t.name, out var kind, out char ch)) continue;
                var k = t.GetComponent<OSKey>() ?? t.gameObject.AddComponent<OSKey>();
                k.kind = kind; k.character = ch; k.os = this;
            }

            if (ui) Destroy(ui.gameObject);
            pages.Clear(); tabBg.Clear(); tabLabels.Clear(); codeChars.Clear(); codeLines.Clear(); nameChars.Clear(); nameLines.Clear(); playerRows.Clear(); shopRows.Clear();
            if (!screen) { Debug.LogWarning("[SnowmanOS] No object called Screen under " + name); return; }
            PlaceCanvas();
            DrawFrame();
            DrawRoom(); DrawName(); DrawColor(); DrawMic(); DrawPlayers(); DrawShop(); DrawCredits();
            built = true;
            ShowTab(CurrentTab);
            Refresh();
        }

        /// Lays a 1600 x 900 grid over the Screen mesh, facing the keyboard.
        void PlaceCanvas()
        {
            var mf = screen.GetComponent<MeshFilter>();
            Bounds b = mf && mf.sharedMesh ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one);
            var st = screen.transform;
            // the flat axis of the screen quad is its normal; of the other two, the one closest to world up is "up"
            Vector3 s = Vector3.Scale(b.size, st.lossyScale);
            int flat = s.x < s.y ? (s.x < s.z ? 0 : 2) : (s.y < s.z ? 1 : 2);
            Vector3[] axes = { st.right, st.up, st.forward };
            int a1 = (flat + 1) % 3, a2 = (flat + 2) % 3;
            int upAx = Mathf.Abs(Vector3.Dot(axes[a1], Vector3.up)) > Mathf.Abs(Vector3.Dot(axes[a2], Vector3.up)) ? a1 : a2;
            int rightAx = upAx == a1 ? a2 : a1;
            Vector3 up = axes[upAx]; if (Vector3.Dot(up, Vector3.up) < 0) up = -up;
            Vector3 normal = axes[flat];
            Vector3 centre = st.TransformPoint(b.center);
            // the viewer is on the keyboard's side of the screen
            Vector3 toViewer = Vector3.ProjectOnPlane(KeyboardCentre() - centre, up);
            if (toViewer.sqrMagnitude < 1e-6f) toViewer = -transform.forward;
            if (Vector3.Dot(normal, toViewer) < 0) normal = -normal;
            float width = Mathf.Abs(s[rightAx]), height = Mathf.Abs(s[upAx]);

            ui = new GameObject("SnowmanOS Screen").transform;
            ui.SetParent(transform, true);
            ui.SetPositionAndRotation(centre + normal * 0.004f, Quaternion.LookRotation(-normal, up));
            float scale = Mathf.Min(width / 1600f, height / 900f);
            ui.localScale = Vector3.one * scale / Mathf.Max(1e-6f, transform.lossyScale.x);
            quadMat = uiMaterial ? uiMaterial : UnlitMaterial();
            mpb = new MaterialPropertyBlock();
        }

        Vector3 KeyboardCentre()
        {
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (var k in GetComponentsInChildren<OSKey>(true)) { sum += k.transform.position; n++; }
            return n > 0 ? sum / n : transform.position - transform.forward;
        }

        // ------------------------------------------------------------------ drawing helpers (x, y in pixels from the top left)
        Renderer Rect(Transform parent, float x, float y, float w, float h, Color c, float layer = 1f, string nm = "Rect")
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = nm;
            DestroyCollider(go);
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = new Vector3(x + w / 2 - 800f, 450f - (y + h / 2), -layer);
            t.localScale = new Vector3(w, h, 1f);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = quadMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            SetColor(r, c);
            return r;
        }

        void SetColor(Renderer r, Color c)
        {
            if (!r) return;
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", c);
            mpb.SetColor("_Color", c);
            r.SetPropertyBlock(mpb);
        }

        TextMesh Label(Transform parent, string s, float x, float y, float size, Color c, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(x - 800f, 450f - y, -4f);
            var t = go.AddComponent<TextMesh>();
            t.font = font;
            t.fontSize = FontSize;
            t.characterSize = size * textSize / (FontSize * charScale);
            t.anchor = anchor;
            t.alignment = anchor == TextAnchor.MiddleLeft || anchor == TextAnchor.UpperLeft ? TextAlignment.Left
                        : anchor == TextAnchor.MiddleRight || anchor == TextAnchor.UpperRight ? TextAlignment.Right : TextAlignment.Center;
            t.color = c;
            t.text = s;
            var mr = go.GetComponent<MeshRenderer>();
            if (font) mr.sharedMaterial = font.material;
            DepthText.Apply(t); // hide behind things in front of the screen
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return t;
        }

        Transform NewPage(Tab tab)
        {
            var t = new GameObject("Tab " + tab).transform;
            t.SetParent(ui, false);
            pages[tab] = t;
            return t;
        }

        // ------------------------------------------------------------------ frame: sidebar, status bar, footer
        void DrawFrame()
        {
            Rect(ui, 0, 0, 1600, 900, background, 0.5f, "Background");
            Rect(ui, 0, 0, 380, 900, panel, 1f, "Sidebar");
            Rect(ui, 380, 0, 8, 900, line, 2f, "Divider");
            Label(ui, "SNOWMAN OS", 190, 58, 50, text);
            Label(ui, "* * *", 190, 104, 26, dim);

            float y = 140f;
            for (int i = 0; i < TabNames.Length; i++)
            {
                Rect(ui, 0, y - 6, 380, 6, line, 2f, "TabLine");
                var bg = Rect(ui, 0, y, 380, 84, panel, 1.5f, "Tab_" + TabNames[i]);
                tabBg.Add((bg, panel));
                tabLabels.Add(Label(ui, TabNames[i], 190, y + 42, TabNames[i].Length > 8 ? 40 : 46, text));
                y += 90f;
            }
            Rect(ui, 0, y - 6, 380, 6, line, 2f, "TabLine");
            Label(ui, "▲ ▼  CHANGE TAB", 190, 860, 26, dim);

            // status bar
            Rect(ui, 388, 0, 1212, 76, panel, 1f, "StatusBar");
            statusDot = Rect(ui, 420, 26, 24, 24, dim, 2f, "StatusDot");
            statusNet = Label(ui, "", 458, 38, 30, text, TextAnchor.MiddleLeft);
            statusRoom = Label(ui, "", 1020, 38, 30, text);
            statusMic = Label(ui, "", 1570, 38, 30, text, TextAnchor.MiddleRight);

            // footer with what the keys do on this tab
            Rect(ui, 388, 824, 1212, 76, panel, 1f, "Footer");
            footer = Label(ui, "", 994, 862, 27, dim);
            toastText = Label(ui, "", 994, 792, 36, accent);
        }

        // ------------------------------------------------------------------ tabs
        void DrawSlots(Transform p, int count, float y, List<TextMesh> chars, List<Renderer> lines, float size)
        {
            float slotW = count > 10 ? 64f : 70f, gap = 14f;
            float total = count * slotW + (count - 1) * gap, x0 = 994f - total / 2f;
            for (int i = 0; i < count; i++)
            {
                float x = x0 + i * (slotW + gap);
                lines.Add(Rect(p, x, y, slotW, 8, text, 2f, "Slot"));
                chars.Add(Label(p, "", x + slotW / 2, y - size * 0.48f, size, text));
            }
        }

        void DrawRoom()
        {
            var p = NewPage(Tab.Room);
            roomCurrent = Label(p, "", 994, 125, 34, text);
            roomCount = Label(p, "", 994, 172, 30, dim);
            Label(p, "ROOM CODE:", 994, 290, 96, text);
            DrawSlots(p, RoomCodes.MaxLength, 480, codeChars, codeLines, 84);
            roomOnline = Label(p, "", 994, 610, 50, text);
            Rect(p, 594, 670, 800, 76, panel, 1f, "QuickJoinBox");
            Rect(p, 594, 670, 10, 76, accent, 1.5f, "QuickJoinBar");
            Label(p, "PRESS OPTION 1 TO JOIN A RANDOM PUBLIC LOBBY", 1004, 708, 30, accent);
        }

        void DrawName()
        {
            var p = NewPage(Tab.Name);
            nameCurrent = Label(p, "", 994, 150, 34, dim);
            Label(p, "NAME:", 994, 290, 96, text);
            DrawSlots(p, NameMax, 480, nameChars, nameLines, 80);
            nameHint = Label(p, "", 994, 640, 46, text);
        }

        void DrawColor()
        {
            var p = NewPage(Tab.Color);
            Label(p, "COLOR:", 994, 150, 90, text);
            string[] names = { "RED", "GREEN", "BLUE" };
            Color[] cols = { new Color(0.9f, 0.25f, 0.25f), new Color(0.3f, 0.85f, 0.35f), new Color(0.3f, 0.55f, 0.95f) };
            for (int c = 0; c < 3; c++)
            {
                float y = 270 + c * 130;
                colorRowBg[c] = Rect(p, 430, y - 14, 830, 104, background, 1f, "ColorRow");
                Label(p, $"OPTION {c + 1}", 450, y + 18, 22, dim, TextAnchor.MiddleLeft);
                Label(p, names[c], 450, y + 56, 40, cols[c], TextAnchor.MiddleLeft);
                for (int i = 0; i < 9; i++) colorCells[c, i] = Rect(p, 640 + i * 58, y + 10, 50, 56, panel, 2f, "Cell");
                colorValues[c] = Label(p, "", 1210, y + 40, 50, text);
            }
            // a little blocky snowman showing the colours you'd get
            previewSnow.Clear(); previewHat.Clear(); previewMitten.Clear();
            previewHat.Add(Rect(p, 1385, 240, 90, 76, Color.black, 2f, "PreviewHat"));
            previewHat.Add(Rect(p, 1362, 316, 136, 16, Color.black, 2f, "PreviewBrim"));
            previewSnow.Add(Rect(p, 1380, 332, 100, 100, Color.white, 2f, "PreviewHead"));
            previewSnow.Add(Rect(p, 1350, 442, 160, 170, Color.white, 2f, "PreviewBody"));
            previewMitten.Add(Rect(p, 1300, 470, 40, 56, Color.red, 2f, "PreviewMittenL"));
            previewMitten.Add(Rect(p, 1520, 470, 40, 56, Color.red, 2f, "PreviewMittenR"));
            Rect(p, 1340, 492, 10, 12, new Color32(100, 60, 30, 255), 2f, "PreviewArmL");
            Rect(p, 1510, 492, 10, 12, new Color32(100, 60, 30, 255), 2f, "PreviewArmR");
            Label(p, "PREVIEW", 1430, 650, 28, dim);
        }

        void DrawMic()
        {
            var p = NewPage(Tab.Microphone);
            Label(p, "MICROPHONE:", 994, 150, 84, text);
            Label(p, "OPTION 1  MIC", 450, 290, 34, dim, TextAnchor.MiddleLeft);
            micPill = Rect(p, 1150, 255, 220, 70, accent, 2f, "MicPill");
            micState = Label(p, "", 1260, 290, 44, background);
            Label(p, "OPTION 2  MIC VOLUME", 450, 400, 34, dim, TextAnchor.MiddleLeft);
            for (int i = 0; i < MicSteps.Length; i++) micVolCells[i] = Rect(p, 450 + i * 58, 430, 50, 40, panel, 2f, "Cell");
            micVol = Label(p, "", 1000, 452, 40, text, TextAnchor.MiddleLeft);
            Label(p, "OPTION 3  VOICE VOLUME", 450, 540, 34, dim, TextAnchor.MiddleLeft);
            for (int i = 0; i < VoiceSteps.Length; i++) voiceVolCells[i] = Rect(p, 450 + i * 58, 570, 50, 40, panel, 2f, "Cell");
            voiceVol = Label(p, "", 1000, 592, 40, text, TextAnchor.MiddleLeft);
            Label(p, "MIC LEVEL", 450, 680, 30, dim, TextAnchor.MiddleLeft);
            for (int i = 0; i < micMeter.Length; i++) micMeter[i] = Rect(p, 650 + i * 42, 662, 34, 36, panel, 2f, "Meter");
            micWarn = Label(p, "", 994, 742, 28, warn);
        }

        void DrawPlayers()
        {
            var p = NewPage(Tab.Players);
            playersTitle = Label(p, "", 994, 125, 50, text);
            playersEmpty = Label(p, "JOIN A ROOM TO SEE WHO'S HERE", 994, 450, 40, dim);
            for (int i = 0; i < 9; i++)
            {
                float y = 180 + i * 64;
                var bg = Rect(p, 420, y, 1150, 58, panel, 1f, "Row");
                var num = Label(p, (i + 1).ToString(), 455, y + 29, 34, dim);
                var sw = Rect(p, 495, y + 12, 34, 34, Color.white, 2f, "RowColor");
                var nm = Label(p, "", 550, y + 29, 34, text, TextAnchor.MiddleLeft);
                var info = Label(p, "", 1500, y + 29, 26, dim, TextAnchor.MiddleRight);
                var talk = Rect(p, 1520, y + 19, 20, 20, accent, 2f, "Talking");
                playerRows.Add((bg, sw, talk, num, nm, info));
            }
            playersPage = Label(p, "", 994, 790, 26, dim);
        }

        // ------------------------------------------------------------------ shop
        [Header("Shop")]
        [Tooltip("The shop box next to the computer. Found in the scene when empty.")]
        public ShopBox shopBox;
        int shopSelected;
        TextMesh shopName, shopPrice, shopDesc, shopStatus, shopHint;
        readonly List<(Renderer bg, TextMesh name, TextMesh price)> shopRows = new();
        readonly List<Renderer> shopIcon = new();

        // the pickaxe as 14 x 14 pixel art: . empty, H head (iron), h head shade, W handle, w handle shade, G grip
        static readonly string[] PickaxeArt =
        {
            "....hHHHHh....",
            "..hHHHHHHHHh..",
            ".hHHh.WW.hHHh.",
            "hHh...WW...hHh",
            "Hh....Ww....hH",
            "H.....Ww.....H",
            "......Ww......",
            "......Ww......",
            "......Ww......",
            "......GG......",
            "......GG......",
            "......GG......",
            "......Ww......",
            "......hh......",
        };

        void DrawShop()
        {
            var p = NewPage(Tab.Shop);
            Label(p, "SHOP:", 994, 140, 84, text);
            // item list on the left
            for (int i = 0; i < 4; i++)
            {
                float y = 230 + i * 80;
                var bg = Rect(p, 420, y, 520, 70, panel, 1f, "ShopRow");
                var nm = Label(p, "", 445, y + 35, 34, text, TextAnchor.MiddleLeft);
                var pr = Label(p, "", 920, y + 35, 30, accent, TextAnchor.MiddleRight);
                shopRows.Add((bg, nm, pr));
            }
            // item card on the right
            Rect(p, 980, 230, 590, 470, panel, 1f, "ShopCard");
            float px = 12f, ox = 1275 - 7 * px * 1.6f, oy = 255;
            shopIcon.Clear();
            for (int r = 0; r < PickaxeArt.Length; r++)
                for (int c = 0; c < PickaxeArt[r].Length; c++)
                {
                    char ch = PickaxeArt[r][c];
                    if (ch == '.') continue;
                    Color col = ch switch
                    {
                        'H' => new Color32(170, 178, 190, 255), 'h' => new Color32(105, 112, 124, 255),
                        'W' => new Color32(176, 120, 70, 255), 'w' => new Color32(122, 78, 40, 255),
                        _ => new Color32(150, 25, 25, 255),
                    };
                    shopIcon.Add(Rect(p, ox + c * px * 1.6f, oy + r * px * 1.6f, px * 1.6f, px * 1.6f, col, 2f, "Pixel"));
                }
            shopName = Label(p, "", 1275, 560, 50, text);
            shopPrice = Label(p, "", 1275, 612, 40, accent);
            shopDesc = Label(p, "", 1275, 662, 26, dim);
            shopHint = Label(p, "PRESS ENTER TO BUY", 994, 735, 34, accent);
            shopStatus = Label(p, "", 994, 735, 34, amber);
        }

        ShopBox Shop => shopBox ? shopBox : (shopBox = ShopBox.Instance ? ShopBox.Instance : FindObjectOfType<ShopBox>());

        void BuySelected()
        {
            var box = Shop;
            if (!box || box.items == null || box.items.Length == 0) { Toast("THE SHOP BOX IS MISSING", true); return; }
            shopSelected = Mathf.Clamp(shopSelected, 0, box.items.Length - 1);
            var item = box.items[shopSelected];
            if (box.Current != ShopBox.State.Idle) { Toast(box.Current == ShopBox.State.Waiting ? "TAKE YOUR LAST ITEM FIRST" : box.Current == ShopBox.State.Selling ? "THE BOX IS OPEN FOR SELLING" : "THE BOX IS BUSY", true); return; }
            if (item.price > Wallet.Coins) { Toast($"YOU NEED {item.price} COINS (YOU HAVE {Wallet.Coins})", true); return; }
            if (box.Buy(shopSelected)) Toast(item.name + " IS COMING! LOOK IN THE BOX");
        }

        void RefreshShop()
        {
            var box = Shop;
            var items = box ? box.items : null;
            int n = items?.Length ?? 0;
            shopSelected = n == 0 ? 0 : Mathf.Clamp(shopSelected, 0, n - 1);
            for (int i = 0; i < shopRows.Count; i++)
            {
                var row = shopRows[i];
                bool show = i < n;
                row.bg.gameObject.SetActive(show); row.name.gameObject.SetActive(show); row.price.gameObject.SetActive(show);
                if (!show) continue;
                bool sel = i == shopSelected;
                SetColor(row.bg, sel ? accent * 0.45f + panel * 0.55f : panel);
                row.name.text = $"{i + 1}  {items[i].name}";
                row.price.text = items[i].price <= 0 ? "FREE" : items[i].price + " COINS";
            }
            bool any = n > 0;
            foreach (var r in shopIcon) r.gameObject.SetActive(any && items[shopSelected].name.Contains("PICKAXE"));
            shopName.text = any ? items[shopSelected].name : "NOTHING FOR SALE";
            shopPrice.text = any ? (items[shopSelected].price <= 0 ? "FREE" : items[shopSelected].price + " COINS") : "";
            shopDesc.text = any ? items[shopSelected].description : (box ? "" : "NO SHOP BOX IN THIS SCENE");
            string st = box ? box.StatusText : "";
            shopStatus.text = st;
            shopHint.gameObject.SetActive(any && st.Length == 0);
        }

        void DrawCredits()
        {
            var p = NewPage(Tab.Credits);
            Label(p, "CREDITS", 994, 150, 84, text);
            float y = 260;
            foreach (var l in credits)
            {
                if (!string.IsNullOrEmpty(l)) Label(p, l, 994, y, l == credits[0] ? 52 : 38, l == credits[0] ? accent : text);
                y += string.IsNullOrEmpty(l) ? 30 : 60;
            }
        }

        // ------------------------------------------------------------------ input
        public void OnKey(OSKey k)
        {
            switch (k.kind)
            {
                case OSKey.Kind.Up: ShowTab((Tab)(((int)CurrentTab + TabNames.Length - 1) % TabNames.Length)); break;
                case OSKey.Kind.Down: ShowTab((Tab)(((int)CurrentTab + 1) % TabNames.Length)); break;
                default: OnTabKey(k); break;
            }
            nextRefresh = 0f;
        }

        void OnTabKey(OSKey k)
        {
            switch (CurrentTab)
            {
                case Tab.Room:
                    if (k.kind == OSKey.Kind.Character) GameComputerAPI.TypeKey(k.character);
                    else if (k.kind == OSKey.Kind.Backspace) GameComputerAPI.Backspace();
                    else if (k.kind == OSKey.Kind.Enter)
                    {
                        if (RoomCodes.IsValid(GameComputerAPI.TypedCode)) { Toast("JOINING " + GameComputerAPI.TypedCode + "..."); GameComputerAPI.JoinTypedCode(true); GameComputerAPI.ClearCode(); }
                        else Toast($"CODES ARE {RoomCodes.MinLength}-{RoomCodes.MaxLength} LETTERS", true);
                    }
                    else if (k.kind == OSKey.Kind.Option1) { Toast("FINDING A ROOM..."); GameComputerAPI.QuickJoin(); }
                    else if (k.kind == OSKey.Kind.Option2) { if (GameComputerAPI.InRoom) { GameComputerAPI.LeaveRoom(); Toast("LEFT THE ROOM"); } else Toast("YOU'RE NOT IN A ROOM", true); }
                    else if (k.kind == OSKey.Kind.Option3) { GameComputerAPI.ClearCode(); foreach (char c in GameComputerAPI.RandomCode()) GameComputerAPI.TypeKey(c); }
                    break;

                case Tab.Name:
                    if (k.kind == OSKey.Kind.Character && typedName.Length < NameMax) typedName += k.character;
                    else if (k.kind == OSKey.Kind.Backspace && typedName.Length > 0) typedName = typedName.Substring(0, typedName.Length - 1);
                    else if (k.kind == OSKey.Kind.Enter)
                    {
                        if (typedName.Length == 0) Toast("TYPE A NAME FIRST", true);
                        else { GameComputerAPI.PlayerName = typedName; Toast("NAME SAVED!"); }
                    }
                    break;

                case Tab.Color:
                    if (k.kind == OSKey.Kind.Option1) colorChannel = 0;
                    else if (k.kind == OSKey.Kind.Option2) colorChannel = 1;
                    else if (k.kind == OSKey.Kind.Option3) colorChannel = 2;
                    else if (k.kind == OSKey.Kind.Character && char.IsDigit(k.character)) rgb[colorChannel] = k.character - '0';
                    else if (k.kind == OSKey.Kind.Enter) { GameComputerAPI.PlayerColor = PickedColor(); Toast("COLOR SAVED!"); }
                    break;

                case Tab.Microphone:
                    if (k.kind == OSKey.Kind.Option1) { GameComputerAPI.ToggleMic(); Toast(GameComputerAPI.MicOn ? "MIC ON" : "MIC OFF"); }
                    else if (k.kind == OSKey.Kind.Option2) GameComputerAPI.MicVolume = NextStep(MicSteps, GameComputerAPI.MicVolume);
                    else if (k.kind == OSKey.Kind.Option3) GameComputerAPI.VoiceVolume = NextStep(VoiceSteps, GameComputerAPI.VoiceVolume);
                    break;

                case Tab.Shop:
                    if (k.kind == OSKey.Kind.Character && k.character >= '1' && k.character <= '9') shopSelected = k.character - '1';
                    else if (k.kind == OSKey.Kind.Enter || k.kind == OSKey.Kind.Option1) BuySelected();
                    break;

                case Tab.Players:
                {
                    var list = GameComputerAPI.Players();
                    int pages = Mathf.Max(1, (list.Count + 8) / 9);
                    bool reporting = Time.unscaledTime < reportUntil;
                    if (k.kind == OSKey.Kind.Character && k.character >= '1' && k.character <= '9')
                    { selectedPlayer = Mathf.Min(playerPage * 9 + (k.character - '1'), list.Count - 1); reportUntil = 0f; }
                    else if (k.kind == OSKey.Kind.Character && k.character == '0') playerPage = (playerPage + 1) % pages;
                    else if (k.kind == OSKey.Kind.Enter && reporting)
                    {
                        reportUntil = 0f;
                        GameComputerAPI.ReportPlayer(reportTarget, GameComputerAPI.ReportReasons[reportReason]);
                        Toast("REPORT SENT. THANK YOU!");
                    }
                    else if ((k.kind == OSKey.Kind.Option1 || k.kind == OSKey.Kind.Option2 || k.kind == OSKey.Kind.Option3)
                             && selectedPlayer >= 0 && selectedPlayer < list.Count)
                    {
                        var row = list[selectedPlayer];
                        string who = (row.Name ?? "?").ToUpperInvariant();
                        if (row.IsMe) { Toast("THAT'S YOU! PICK ANOTHER PLAYER", true); break; }
                        if (k.kind == OSKey.Kind.Option1)
                        { GameComputerAPI.MutePlayer(row.Id, !row.MutedByMe); Toast((row.MutedByMe ? "UNMUTED " : "MUTED ") + who); }
                        else if (k.kind == OSKey.Kind.Option2)
                        { GameComputerAPI.BlockPlayer(row.Id, !row.Blocked); Toast((row.Blocked ? "UNBLOCKED " : "BLOCKED ") + who); }
                        else
                        {
                            // first press picks the player, more presses change the reason, ENTER sends
                            if (reporting && reportTarget == row.Id) reportReason = (reportReason + 1) % GameComputerAPI.ReportReasons.Length;
                            else { reportTarget = row.Id; reportReason = 0; }
                            reportUntil = Time.unscaledTime + 8f;
                        }
                    }
                    else if (k.kind != OSKey.Kind.Enter) Toast("PICK A PLAYER WITH 1-9 FIRST", true);
                    break;
                }
            }
        }

        static float NextStep(float[] steps, float current)
        {
            for (int i = 0; i < steps.Length; i++) if (steps[i] > current + 0.01f) return steps[i];
            return steps[0];
        }

        static int StepIndex(float[] steps, float v)
        {
            int best = 0;
            for (int i = 1; i < steps.Length; i++) if (Mathf.Abs(steps[i] - v) < Mathf.Abs(steps[best] - v)) best = i;
            return best;
        }

        Color PickedColor() => new Color(rgb[0] / 9f, rgb[1] / 9f, rgb[2] / 9f);

        void Toast(string s, bool bad = false)
        {
            toast = s; toastUntil = Time.unscaledTime + 2.5f;
            if (toastText) toastText.color = bad ? warn : accent;
        }

        public void ShowTab(Tab t)
        {
            CurrentTab = t;
            if (t == Tab.Name) typedName = GameComputerAPI.PlayerName.ToUpperInvariant();
            if (t == Tab.Color) LoadColor();
            if (!built) return;
            foreach (var kv in pages) kv.Value.gameObject.SetActive(kv.Key == t);
            for (int i = 0; i < tabBg.Count; i++)
            {
                bool on = i == (int)t;
                SetColor(tabBg[i].r, on ? accent : panel);
                tabLabels[i].color = on ? Color.white : text;
            }
            footer.text = t switch
            {
                Tab.Room => "ENTER  JOIN CODE     OPTION 1  QUICK JOIN     OPTION 2  LEAVE     OPTION 3  RANDOM CODE",
                Tab.Name => "TYPE YOUR NAME     BACKSPACE  DELETE     ENTER  SAVE",
                Tab.Color => "OPTION 1 / 2 / 3  RED / GREEN / BLUE     0-9  AMOUNT     ENTER  SAVE",
                Tab.Microphone => "OPTION 1  MIC ON/OFF     OPTION 2  MIC VOLUME     OPTION 3  VOICE VOLUME",
                Tab.Shop => "1-9  PICK ITEM     ENTER / OPTION 1  BUY",
                Tab.Players => "1-9 PICK   0 PAGE   OPTION 1 MUTE   OPTION 2 BLOCK   OPTION 3 REPORT",
                _ => "▲ ▼  CHANGE TAB",
            };
            if (t == Tab.Room) nextOnlinePoll = 0f;
            nextRefresh = 0f;
        }

        // ------------------------------------------------------------------ update
        void Update()
        {
            if (!started && SnowmanNetwork.Instance != null)
            {
                started = true;
                if (onStart == StartMode.QuickJoin) GameComputerAPI.QuickJoin();
                else if (onStart == StartMode.JoinCode) GameComputerAPI.JoinRoom(startCode, false);
            }
            if (!built) return;
            if (Time.unscaledTime >= nextOnlinePoll && GameComputerAPI.Status >= NetStatus.Online)
            {
                nextOnlinePoll = Time.unscaledTime + 15f;
                GameComputerAPI.RefreshPublicRooms(); // the answer also carries how many people are online
            }
            // the mic meter and the blinking cursor need a quick refresh, the rest can be slower
            if (Time.unscaledTime >= nextRefresh) { nextRefresh = Time.unscaledTime + 0.1f; Refresh(); }
        }

        void Refresh()
        {
            bool blink = Mathf.Repeat(Time.unscaledTime, 1f) < 0.55f;

            // status bar
            var st = GameComputerAPI.Status;
            (string s, Color c) net = st switch
            {
                NetStatus.InRoom => ("ONLINE", accent),
                NetStatus.Online => ("ONLINE", accent),
                NetStatus.Connecting => ("CONNECTING...", amber),
                NetStatus.JoiningRoom => ("JOINING...", amber),
                _ => ("OFFLINE", warn),
            };
            string problem = GameComputerAPI.ConnectionProblem;
            if (st <= NetStatus.Connecting && !string.IsNullOrEmpty(problem)) net = (problem, problem == "RECONNECTING..." ? amber : warn);
            statusNet.text = net.s; SetColor(statusDot, net.c);
            statusRoom.text = GameComputerAPI.InRoom ? $"ROOM {GameComputerAPI.CurrentRoom}   {GameComputerAPI.PlayerCount}/{GameComputerAPI.MaxPlayers}" : "NOT IN A ROOM";
            statusMic.text = GameComputerAPI.MicOn ? "MIC ON" : "MIC OFF";
            statusMic.color = GameComputerAPI.MicOn ? accent : warn;

            bool showToast = Time.unscaledTime < toastUntil;
            toastText.text = showToast ? toast : "";

            switch (CurrentTab)
            {
                case Tab.Room:
                    roomCurrent.text = "CURRENT ROOM: " + (GameComputerAPI.InRoom ? GameComputerAPI.CurrentRoom : "NOT IN A ROOM")
                        + (GameComputerAPI.Mode == GameMode.BeTheMonster ? "  (MONSTER MODE)" : "");
                    int n = GameComputerAPI.PlayerCount;
                    roomCount.text = n == 1 ? "1 PLAYER IN YOUR ROOM" : $"{n} PLAYERS IN YOUR ROOM";
                    FillSlots(GameComputerAPI.TypedCode, codeChars, codeLines, blink);
                    int online = GameComputerAPI.OnlineCount;
                    roomOnline.text = online > 0 ? (online == 1 ? "1 PERSON ONLINE" : $"{online} PEOPLE ONLINE")
                                    : st >= NetStatus.Online ? "" : !string.IsNullOrEmpty(problem) ? problem : "CONNECTING TO THE SERVER...";
                    break;

                case Tab.Name:
                    nameCurrent.text = "CURRENT NAME: " + GameComputerAPI.PlayerName.ToUpperInvariant();
                    FillSlots(typedName, nameChars, nameLines, blink);
                    bool saved = typedName == GameComputerAPI.PlayerName.ToUpperInvariant();
                    nameHint.text = saved ? "SAVED" : "ENTER TO SAVE";
                    nameHint.color = saved ? accent : text;
                    break;

                case Tab.Color:
                    for (int c = 0; c < 3; c++)
                    {
                        SetColor(colorRowBg[c], c == colorChannel ? new Color(accent.r, accent.g, accent.b, 1f) * 0.35f + background * 0.65f : background);
                        Color on = c == 0 ? new Color(0.9f, 0.25f, 0.25f) : c == 1 ? new Color(0.3f, 0.85f, 0.35f) : new Color(0.3f, 0.55f, 0.95f);
                        for (int i = 0; i < 9; i++) SetColor(colorCells[c, i], i < rgb[c] ? on : panel);
                        colorValues[c].text = rgb[c].ToString();
                    }
                    Player.SnowmanAvatar.Colors(PickedColor(), out var snow, out var hat, out var mitten);
                    foreach (var r in previewSnow) SetColor(r, snow);
                    foreach (var r in previewHat) SetColor(r, hat);
                    foreach (var r in previewMitten) SetColor(r, mitten);
                    break;

                case Tab.Microphone:
                    bool mic = GameComputerAPI.MicOn;
                    micState.text = mic ? "ON" : "OFF";
                    SetColor(micPill, mic ? accent : warn);
                    int mi = StepIndex(MicSteps, GameComputerAPI.MicVolume), vi = StepIndex(VoiceSteps, GameComputerAPI.VoiceVolume);
                    for (int i = 0; i < micVolCells.Length; i++) SetColor(micVolCells[i], i <= mi ? accent : panel);
                    for (int i = 0; i < voiceVolCells.Length; i++) SetColor(voiceVolCells[i], i <= vi && VoiceSteps[vi] > 0 ? accent : panel);
                    micVol.text = $"{GameComputerAPI.MicVolume * 100f:0}%";
                    voiceVol.text = $"{GameComputerAPI.VoiceVolume * 100f:0}%";
                    int lit = mic ? Mathf.RoundToInt(Mathf.Clamp01(GameComputerAPI.MicLevel) * micMeter.Length) : 0;
                    for (int i = 0; i < micMeter.Length; i++)
                        SetColor(micMeter[i], i < lit ? (i < 12 ? accent : i < 16 ? amber : warn) : panel);
                    micWarn.text = !GameComputerAPI.HasMicPermission && mic ? "NO MICROPHONE PERMISSION: ALLOW IT IN THE HEADSET SETTINGS" : "";
                    break;

                case Tab.Shop:
                    RefreshShop();
                    break;

                case Tab.Players:
                {
                    var list = GameComputerAPI.Players();
                    bool inRoom = GameComputerAPI.InRoom;
                    int pages = Mathf.Max(1, (list.Count + 8) / 9);
                    playerPage = Mathf.Clamp(playerPage, 0, pages - 1);
                    playersTitle.text = inRoom ? $"PLAYERS  {list.Count}/{GameComputerAPI.MaxPlayers}" : "PLAYERS";
                    playersEmpty.gameObject.SetActive(!inRoom);
                    for (int i = 0; i < playerRows.Count; i++)
                    {
                        int idx = playerPage * 9 + i;
                        var row = playerRows[i];
                        bool show = inRoom && idx < list.Count;
                        row.bg.gameObject.SetActive(show); row.swatch.gameObject.SetActive(show); row.talk.gameObject.SetActive(show);
                        row.num.gameObject.SetActive(show); row.name.gameObject.SetActive(show); row.info.gameObject.SetActive(show);
                        if (!show) continue;
                        var pr = list[idx];
                        bool sel = idx == selectedPlayer;
                        SetColor(row.bg, sel ? accent * 0.45f + panel * 0.55f : panel);
                        SetColor(row.swatch, (Color)pr.Color);
                        row.name.text = (pr.Name ?? "?").ToUpperInvariant() + (pr.IsMe ? "  (YOU)" : "");
                        row.info.text = Headset(pr.Headset) + "   " + (pr.Blocked ? "BLOCKED" : pr.MutedByMe ? "MUTED" : pr.MicOn ? "MIC ON" : "MIC OFF");
                        row.info.color = pr.Blocked || pr.MutedByMe ? warn : dim;
                        row.talk.gameObject.SetActive(pr.Talking && !pr.MutedByMe && !pr.Blocked);
                    }
                    playersPage.text = inRoom && pages > 1 ? $"PAGE {playerPage + 1}/{pages}" : "";
                    if (Time.unscaledTime < reportUntil)
                    {
                        string target = "?";
                        foreach (var pr in list) if (pr.Id == reportTarget) target = (pr.Name ?? "?").ToUpperInvariant();
                        playersPage.text = $"REPORT {target} FOR {GameComputerAPI.ReportReasons[reportReason]}?   OPTION 3 OTHER REASON   ENTER SEND";
                        playersPage.color = amber;
                    }
                    else playersPage.color = dim;
                    break;
                }
            }
        }

        void FillSlots(string s, List<TextMesh> chars, List<Renderer> lines, bool blink)
        {
            for (int i = 0; i < chars.Count; i++)
            {
                chars[i].text = i < s.Length ? s[i].ToString() : "";
                bool cursor = i == s.Length;
                SetColor(lines[i], cursor ? (blink ? accent : dim) : i < s.Length ? text : dim);
            }
        }

        static string Headset(HeadsetType h) => h switch
        {
            HeadsetType.Quest2 => "QUEST 2", HeadsetType.Quest3 => "QUEST 3", HeadsetType.Quest3S => "QUEST 3S",
            HeadsetType.SteamFrame => "STEAM FRAME", HeadsetType.PCVR => "PC VR", _ => "",
        };

        // ------------------------------------------------------------------ resources
        public static Font DefaultFont()
        {
            Font f = null;
            try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            if (!f) try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
            return f;
        }

        public static Material UnlitMaterial()
        {
            Shader sh = null;
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (!sh) sh = Shader.Find("Unlit/Color");
            return new Material(sh) { name = "SnowmanOS_Unlit", color = Color.white };
        }

        static void DestroyCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (!c) return;
            if (Application.isPlaying) Destroy(c); else DestroyImmediate(c);
        }
    }
}
