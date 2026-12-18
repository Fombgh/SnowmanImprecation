// Snowman Imprection - Be the Monster: small shared helpers
//   BtmInput   - controller values for this mode. Filled every frame by BtmInputReader (in the Input
//                assembly, which has the Input System); the gameplay scripts here only read them.
//   BtmPrefs   - your choices: which monster you want to be (saved), your map and mode votes.
//   BtmPlayers - where any player's head and hands are (yours or a remote player's), by network id.
//   BtmUi      - world-space text, flat colour materials and the font, shared by the menus and HUD.

using System.Collections.Generic;
using SnowmanImprection.Locomotion;
using SnowmanImprection.Net;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public static class BtmInput
    {
        /// Left / right thumbstick (-1..1). Keyboard (WASD, Q/E) when there's no headset.
        public static Vector2 LeftStick, RightStick;
        /// Jump button held (X / left primary button; Space with no headset). Joystick monsters.
        public static bool Jump;
        /// Frame the ability button was pressed (A, the button under the flashlight one; R with no headset).
        public static int AbilityFrame = -1;
        /// Frame the shapeshift button was pressed (the flashlight button: B / Steam Frame Y; F with no headset).
        public static int ShiftFrame = -1;
        public static bool AbilityPressed => AbilityFrame == Time.frameCount;
        public static bool ShiftPressed => ShiftFrame == Time.frameCount;
        /// Ability button held down right now (a tap throws, a hold makes a rope: Broodpincer).
        public static bool AbilityHeld;
        /// Trigger (0..1) of each hand. Both held = wall crawl (Broodpincer). C with no headset.
        public static float LeftTrigger, RightTrigger;
        public static bool BothTriggers => LeftTrigger > 0.6f && RightTrigger > 0.6f;
        /// Grip (0..1) of each hand. G = both closed with no headset.
        public static float LeftGrip, RightGrip;
        /// Desktop testing only: keys 1, 2, 3 ask for the limb / head / body finisher while holding someone.
        public static ElimStyle DebugFinisher;
        public static bool DebugFinisherPressed;
        /// Frame the reader last wrote (0 = no reader in the scene).
        public static int Frame;

        public static float Grip(bool left) => left ? LeftGrip : RightGrip;
    }

    public static class BtmPrefs
    {
        const string MonsterKey = "btm.monster";

        /// Index of the monster you picked in the roster (the roster's default if none saved yet).
        public static int Monster
        {
            get
            {
                var roster = MonsterRoster.Instance;
                if (!roster || roster.Count == 0) return 0;
                int i = roster.IndexOf(PlayerPrefs.GetString(MonsterKey, ""));
                return i >= 0 ? i : Mathf.Clamp(roster.defaultMonster, 0, roster.Count - 1);
            }
            set
            {
                var def = MonsterRoster.Instance ? MonsterRoster.Instance.Get(value) : null;
                if (def != null) { PlayerPrefs.SetString(MonsterKey, def.key); PlayerPrefs.Save(); }
            }
        }

        /// The map you voted for in this vote (255 = no vote). Not saved: every vote starts fresh.
        public static byte MapVote = 255;
        /// The mode you voted for in this vote (255 = no vote).
        public static byte ModeVote = 255;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { MapVote = 255; ModeVote = 255; }
    }

    public static class BtmPlayers
    {
        static readonly List<uint> ids = new();

        public static uint LocalId => SnowmanNetwork.Instance ? SnowmanNetwork.Instance.LocalId : 0;

        /// Everyone in the room (you too). With no room it's just you.
        public static List<uint> Present()
        {
            ids.Clear();
            ids.Add(LocalId);
            var net = SnowmanNetwork.Instance;
            if (net && net.Status == NetStatus.InRoom) foreach (var id in net.Peers.Keys) ids.Add(id);
            return ids;
        }

        public static string NameOf(uint id) => SnowmanNetwork.Instance ? SnowmanNetwork.Instance.NameOf(id) : "You";

        public static NetPlayer RemoteAvatar(uint id)
        {
            var net = SnowmanNetwork.Instance;
            return net && id != LocalId && net.Peers.TryGetValue(id, out var p) ? p.Avatar : null;
        }

        /// Head, left hand and right hand of a player (the mittens, not the controllers: they stop at walls).
        public static bool TryGetPose(uint id, out Vector3 head, out Vector3 left, out Vector3 right)
        {
            head = left = right = Vector3.zero;
            if (id == LocalId)
            {
                var me = BtmLocalPlayer.Instance;
                if (!me || !me.Loco) return false;
                var l = me.Loco;
                head = l.head.position;
                left = (l.leftHandVisual ? l.leftHandVisual : l.leftController).position;
                right = (l.rightHandVisual ? l.rightHandVisual : l.rightController).position;
                return true;
            }
            var av = RemoteAvatar(id);
            if (!av || !av.head) return false;
            head = av.head.position;
            left = av.leftHand ? av.leftHand.position : head;
            right = av.rightHand ? av.rightHand.position : head;
            return true;
        }

        /// The snowman body as a capsule: from the head down to the bottom snowball (world, scaled).
        public static void BodyCapsule(Vector3 head, out Vector3 top, out Vector3 bottom, out float radius)
        {
            float s = Player.PlayerSize.Current;
            top = head - Vector3.up * 0.05f * s;
            bottom = head - Vector3.up * 1.05f * s;
            radius = 0.36f * s;
        }

        public static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector3.Distance(p, a + ab * t);
        }

        public static Vector3 ClosestOnSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return a + ab * t;
        }
    }

    public static class BtmUi
    {
        static Font font;
        static readonly Dictionary<Color, Material> flat = new();
        static Shader flatShader, fadeShader, particleShader;

        /// A soft, round particle material (SnowmanImprection/BtmParticle): never a square, never opaque.
        /// hardness 0 = smoke puff, 1 = crisp droplet; shine adds a wet highlight (blood).
        public static Material Particle(string name, float hardness, float shine = 0f, bool strip = false)
        {
            if (!particleShader) particleShader = Shader.Find("SnowmanImprection/BtmParticle");
            Material m;
            if (particleShader) m = new Material(particleShader);
            else
            {
                // Fallback only: an alpha-blended legacy particle shader with a round soft texture.
                var sh = Shader.Find("Legacy Shaders/Particles/Alpha Blended") ?? Shader.Find("Sprites/Default");
                m = new Material(sh) { mainTexture = SoftDot() };
            }
            m.name = name;
            if (m.HasProperty("_Hardness")) m.SetFloat("_Hardness", hardness);
            if (m.HasProperty("_Shine")) m.SetFloat("_Shine", shine);
            if (m.HasProperty("_Strip")) m.SetFloat("_Strip", strip ? 1f : 0f);
            return m;
        }

        static Texture2D softDot;
        static Texture2D SoftDot()
        {
            if (softDot) return softDot;
            const int n = 32;
            softDot = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Btm_SoftDot" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * a * 255));
            }
            softDot.SetPixels32(px); softDot.Apply(false, true);
            return softDot;
        }

        public static Font Font
        {
            get
            {
                if (!font) font = Lobby.LobbyComputer.DefaultFont();
                return font;
            }
            set { if (value) font = value; }
        }

        /// World text. Reads from the parent's +Z side (the side the parent faces), sized in metres per line.
        public static TextMesh Text(Transform parent, string name, string text, Vector3 localPos, float letterHeight, Color c,
            TextAnchor anchor = TextAnchor.MiddleCenter, bool depthTested = true)
        {
            var go = new GameObject(name);
            go.layer = 2;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0, 180f, 0);
            var t = go.AddComponent<TextMesh>();
            t.font = Font;
            t.fontSize = 64;
            t.characterSize = letterHeight / (64 * 0.1f);
            t.anchor = anchor;
            t.alignment = anchor == TextAnchor.MiddleLeft || anchor == TextAnchor.UpperLeft || anchor == TextAnchor.LowerLeft ? TextAlignment.Left
                : anchor == TextAnchor.MiddleRight || anchor == TextAnchor.UpperRight ? TextAlignment.Right : TextAlignment.Center;
            t.color = c;
            t.text = text;
            var mr = go.GetComponent<MeshRenderer>();
            if (t.font) mr.sharedMaterial = t.font.material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            if (depthTested) Lobby.DepthText.Apply(t);
            return t;
        }

        /// A shared unlit material of one colour (alpha ignored).
        public static Material Flat(Color c)
        {
            c.a = 1f;
            if (flat.TryGetValue(c, out var m) && m) return m;
            if (!flatShader)
            {
                if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null) flatShader = Shader.Find("Universal Render Pipeline/Unlit");
                if (!flatShader) flatShader = Shader.Find("Unlit/Color");
                if (!flatShader) flatShader = Shader.Find("Sprites/Default");
            }
            m = new Material(flatShader) { name = "Btm_Flat" };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            flat[c] = m;
            return m;
        }

        /// A new see-through material (its own instance, so its colour can fade). Drawn on top of the world.
        public static Material Fade(Color c, int queue = 3000)
        {
            if (!fadeShader) fadeShader = Shader.Find("Sprites/Default");
            if (!fadeShader) fadeShader = Shader.Find("Universal Render Pipeline/Unlit");
            var m = new Material(fadeShader) { name = "Btm_Fade", renderQueue = queue };
            SetColor(m, c);
            return m;
        }

        public static void SetColor(Material m, Color c)
        {
            if (!m) return;
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        }

        /// A primitive with no collider (decoration), on the Ignore Raycast layer.
        public static GameObject Shape(PrimitiveType type, Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col) Object.Destroy(col);
            go.layer = 2;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// Breaks text into lines of at most `width` characters (TextMesh doesn't wrap).
        public static string Wrap(string s, int width)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder();
            foreach (var para in s.Split('\n'))
            {
                int line = 0;
                foreach (var word in para.Split(' '))
                {
                    if (line > 0 && line + 1 + word.Length > width) { sb.Append('\n'); line = 0; }
                    else if (line > 0) { sb.Append(' '); line++; }
                    sb.Append(word); line += word.Length;
                }
                sb.Append('\n');
            }
            return sb.ToString().TrimEnd('\n');
        }

        public static string Clock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }

        /// Vibrates one controller (or both).
        public static void Buzz(bool? left, float amp, float seconds)
        {
            if (amp <= 0f) return;
            foreach (var node in new[] { UnityEngine.XR.XRNode.LeftHand, UnityEngine.XR.XRNode.RightHand })
            {
                if (left.HasValue && (node == UnityEngine.XR.XRNode.LeftHand) != left.Value) continue;
                var d = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(node);
                if (d.isValid) d.SendHapticImpulse(0, amp, seconds);
            }
        }
    }
}
