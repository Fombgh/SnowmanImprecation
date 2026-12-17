// Snowman Imprection - lobby computer
// A keyboard you poke with your mittens plus a screen, wired to GameComputerAPI:
// type a room code and press JOIN, or QUICK for any public room. MIC toggles your mic,
// MIC-/MIC+ and VOL-/VOL+ change mic and voice volume, LEAVE leaves the room.
// The keys are built by Build() (the scene builder calls it); it runs at Start if there are none.

using SnowmanImprection.Net;
using UnityEngine;

namespace SnowmanImprection.Lobby
{
    public class LobbyComputer : MonoBehaviour
    {
        public enum StartMode { DoNothing, QuickJoin, JoinCode }

        [Tooltip("What to do when the game starts, before anyone touches the computer.")]
        public StartMode onStart = StartMode.QuickJoin;
        public string startCode = "SNOWMAN";

        [Header("Look")]
        public TextMesh screen;
        public float keySize = 0.09f;
        public float keyGap = 0.015f;
        public Color keyColor = new Color(0.15f, 0.16f, 0.2f);
        public Color actionKeyColor = new Color(0.1f, 0.35f, 0.55f);
        public Color textColor = new Color(0.7f, 0.95f, 1f);

        float nextRefresh;
        bool started;

        static readonly string[] Rows = { "1234567890", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" };

        void Start()
        {
            if (GetComponentsInChildren<ComputerKey>(true).Length == 0) Build();
        }

        void Update()
        {
            if (!started && SnowmanNetwork.Instance != null)
            {
                started = true;
                if (onStart == StartMode.QuickJoin) GameComputerAPI.QuickJoin();
                else if (onStart == StartMode.JoinCode) GameComputerAPI.JoinRoom(startCode, false);
            }
            if (screen && Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + 0.2f;
                screen.text = "SNOWMAN IMPRECTION\n" + GameComputerAPI.StatusText() + "\n\nTYPE A CODE + JOIN, OR QUICK";
            }
        }

        public void Press(ComputerKey k)
        {
            switch (k.action)
            {
                case ComputerKey.Action.Character: GameComputerAPI.TypeKey(k.character); break;
                case ComputerKey.Action.Backspace: GameComputerAPI.Backspace(); break;
                case ComputerKey.Action.Join:
                    if (GameComputerAPI.TypedCode.Length > 0) { GameComputerAPI.JoinTypedCode(true); GameComputerAPI.ClearCode(); }
                    break;
                case ComputerKey.Action.QuickJoin: GameComputerAPI.QuickJoin(); break;
                case ComputerKey.Action.Leave: GameComputerAPI.LeaveRoom(); break;
                case ComputerKey.Action.ToggleMic: GameComputerAPI.ToggleMic(); break;
                case ComputerKey.Action.MicDown: GameComputerAPI.MicVolume -= 0.1f; break;
                case ComputerKey.Action.MicUp: GameComputerAPI.MicVolume += 0.1f; break;
                case ComputerKey.Action.VoiceDown: GameComputerAPI.VoiceVolume -= 0.1f; break;
                case ComputerKey.Action.VoiceUp: GameComputerAPI.VoiceVolume += 0.1f; break;
            }
            nextRefresh = 0f;
        }

        /// Builds the keyboard (in this object's local space: x right, z away from the player, y up off the keys).
        public void Build()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i);
                if (c.GetComponent<ComputerKey>() || c.name == "KeyboardBase")
                {
                    if (Application.isPlaying) Destroy(c.gameObject); else DestroyImmediate(c.gameObject);
                }
            }

            float pitch = keySize + keyGap;
            var font = DefaultFont();
            var keyMat = MakeMat(keyColor);
            var actMat = MakeMat(actionKeyColor);

            float width = 10 * pitch;
            var baseObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            baseObj.name = "KeyboardBase";
            Object.DestroyImmediate(baseObj.GetComponent<Collider>());
            baseObj.transform.SetParent(transform, false);
            baseObj.transform.localScale = new Vector3(width + 0.06f, 0.03f, 6 * pitch + 0.06f);
            baseObj.transform.localPosition = new Vector3(0, -0.02f, -2.5f * pitch + pitch * 0.5f);
            baseObj.GetComponent<Renderer>().sharedMaterial = MakeMat(new Color(0.05f, 0.05f, 0.06f));

            for (int r = 0; r < Rows.Length; r++)
            {
                string row = Rows[r];
                float x0 = -(row.Length - 1) * pitch * 0.5f;
                for (int i = 0; i < row.Length; i++)
                    MakeKey(row[i].ToString(), ComputerKey.Action.Character, row[i], new Vector3(x0 + i * pitch, 0, -r * pitch), 1f, keyMat, font);
            }
            // bottom rows: actions
            var acts = new (string, ComputerKey.Action)[] { ("DEL", ComputerKey.Action.Backspace), ("JOIN", ComputerKey.Action.Join),
                ("QUICK", ComputerKey.Action.QuickJoin), ("LEAVE", ComputerKey.Action.Leave), ("MIC", ComputerKey.Action.ToggleMic) };
            var vol = new (string, ComputerKey.Action)[] { ("MIC-", ComputerKey.Action.MicDown), ("MIC+", ComputerKey.Action.MicUp),
                ("VOL-", ComputerKey.Action.VoiceDown), ("VOL+", ComputerKey.Action.VoiceUp) };
            PlaceRow(acts, -4 * pitch, pitch, actMat, font);
            PlaceRow(vol, -5 * pitch, pitch, actMat, font);
        }

        void PlaceRow((string, ComputerKey.Action)[] keys, float z, float pitch, Material mat, Font font)
        {
            float w = 2f; // keys are two wide
            float x0 = -(keys.Length - 1) * pitch * w * 0.5f;
            for (int i = 0; i < keys.Length; i++)
                MakeKey(keys[i].Item1, keys[i].Item2, '\0', new Vector3(x0 + i * pitch * w, 0, z), w, mat, font);
        }

        void MakeKey(string label, ComputerKey.Action action, char ch, Vector3 pos, float widthKeys, Material mat, Font font)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Key_" + label;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = new Vector3(keySize * widthKeys + keyGap * (widthKeys - 1), 0.025f, keySize);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            var key = go.AddComponent<ComputerKey>();
            key.action = action; key.character = ch; key.computer = this;
            go.GetComponent<BoxCollider>().isTrigger = true;

            var t = new GameObject("Label").AddComponent<TextMesh>();
            t.transform.SetParent(go.transform, false);
            t.transform.localPosition = new Vector3(0, 0.6f, 0);
            t.transform.localRotation = Quaternion.Euler(90, 0, 0);
            // undo the key's non-uniform scale so text isn't stretched
            var s = go.transform.localScale;
            t.transform.localScale = new Vector3(1f / s.x, 1f / s.z, 1f / s.y) * keySize;
            t.text = label; t.anchor = TextAnchor.MiddleCenter; t.alignment = TextAlignment.Center;
            t.fontSize = 64; t.characterSize = label.Length > 1 ? 0.045f : 0.07f; t.color = textColor;
            if (font) { t.font = font; t.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
            DepthText.Apply(t);
        }

        public static Font DefaultFont()
        {
            Font f = null;
            try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            if (!f) try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
            return f;
        }

        static Material MakeMat(Color c)
        {
            Shader sh = null;
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null) sh = Shader.Find("Universal Render Pipeline/Lit");
            if (!sh) sh = Shader.Find("Standard");
            var m = new Material(sh) { name = "Key_" + ColorUtility.ToHtmlStringRGB(c) };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }
    }
}
