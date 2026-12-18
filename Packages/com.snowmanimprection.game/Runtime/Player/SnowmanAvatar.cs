// Snowman Imprection - snowman player body
// Poses the SnowmanPlayer model (Samples~/Snowman Player) from three tracked points:
// the head follows the headset, the body hangs under it, the mittens follow the hands and the
// stick arms stretch from the shoulders to the mittens. Mitten fingers and thumbs curl by
// LeftFingers / LeftThumb / RightFingers / RightThumb (0 = open, 1 = closed).
//
//  Local player:  sources = head camera + ArmLocomotion's Left/Right Hand Visual (so the mittens
//                 stay on the wall you are holding). Add MittenInput to read grip / thumb buttons.
//  Remote player: sources = the NetPlayer's Head / Left Hand / Right Hand transforms. NetPlayer
//                 sends and plays back the mitten values.
//
// Bones are found by name, so the script works however Unity imported the FBX's axes.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowmanImprection.Player
{
    [DefaultExecutionOrder(200)] // after ArmLocomotion and NetPlayer have moved the sources
    public class SnowmanAvatar : MonoBehaviour
    {
        [Header("Tracked sources")]
        public Transform headSource;
        public Transform leftHandSource;
        public Transform rightHandSource;

        [Header("Look")]
        [Tooltip("Your own head is hidden (only its shadow is drawn) so the hat and nose don't block your view.")]
        public bool isLocalPlayer = true;
        [Tooltip("How fast the body turns to face where the head looks (degrees/second).")]
        public float bodyTurnSpeed = 1440f;
        [Tooltip("Head can turn this far before the body is dragged along. 0 = the body always turns with the head.")]
        public float maxNeckTwist = 0f;

        [Header("Body collision (other players' snowmen)")]
        [Tooltip("Remote snowmen get solid head and body spheres (layer PlayerBody) so you can bump into them, " +
                 "climb them and stand on their heads. Your own snowman never gets them.")]
        public bool solidBody = true;
        [Tooltip("How much the body swings back behind the head when you look down (1 = fully, like a stiff snowman tipping " +
                 "over, so you never see your own body). Only the model moves; colliders and hitboxes are not touched.")]
        [Range(0f, 1f)] public float bodyFollowsLookDown = 1f;
        [Tooltip("Same when you look up (the body swings forward under your chin).")]
        [Range(0f, 1f)] public float bodyFollowsLookUp = 0.3f;

        [Header("Hand fit (right hand; the left is mirrored)")]
        [Tooltip("Mitten position relative to the controller grip pose, in metres.")]
        public Vector3 handPositionOffset = Vector3.zero;
        [Tooltip("Extra mitten rotation (degrees). Use if your controllers report the aim pose instead of the grip pose.")]
        public Vector3 handRotationOffset = Vector3.zero;

        [Header("Mittens (0 = open, 1 = closed)")]
        [Range(0, 1)] public float LeftFingers;
        [Range(0, 1)] public float LeftThumb;
        [Range(0, 1)] public float RightFingers;
        [Range(0, 1)] public float RightThumb;
        [Tooltip("How fast fingers and thumbs move toward the target (per second). 0 = instant.")]
        public float curlSpeed = 18f;

        // shown values after smoothing
        float lf, lt, rf, rt;

        class Curl { public Transform bone; public Quaternion open, closed; }
        class Side
        {
            public Transform hand, wrist, arm;
            public Quaternion handRel, armRestLocal;
            public Vector3 armRestDir; public float armRestLen; public Vector3 armRestScale; public int armAxis;
            public Curl fingers, thumb;
        }

        Transform body, head, eye;
        Quaternion headRel, bodyRel, bodyYaw;
        Vector3 bodyFromEye; // in the yaw frame
        readonly Side left = new Side(), right = new Side();
        bool ready;
        SphereCollider headCol, bodyCol;
        bool collisionOn = true;

        /// Real sizes from SourceArt/SnowmanPlayer/build_player.py (head radius 0.21 m, body radius 1.28 x that,
        /// head centre to eye point 0.139 m); the eye distance measures the model's scale at runtime.
        const float HeadRadius = 0.21f, BodyRadius = 0.269f, HeadToEye = 0.139f;
        public const string BodyLayerName = "PlayerBody";
        /// A point on the middle of the snowman's back, facing the way the snowman faces (+Z forward, +Y up).
        /// It moves with the body (also when the body tips as you look down). Tools stashed on your back
        /// (NetItem) sit here, on your own snowman and on everyone else's.
        public Transform BackAnchor { get; private set; }

        /// Turns this snowman's solid head/body on or off (off while it is hidden: a monster, eliminated, blocked).
        public void SetBodyCollision(bool on)
        {
            collisionOn = on;
            if (headCol) headCol.enabled = on;
            if (bodyCol) bodyCol.enabled = on;
        }

        /// The grip buttons as pressed (0-1). LeftFingers/RightFingers are the mitten pose, which stays
        /// closed while that mitten holds something (Grabbable sets HoldingLeft/Right), so read these for input.
        public float LeftGrip { get; private set; }
        public float RightGrip { get; private set; }
        [HideInInspector] public bool HoldingLeft, HoldingRight;
        [Tooltip("How closed a mitten stays while it holds an item, even with the grip let go.")]
        [Range(0, 1)] public float holdingCurl = 0.85f;

        public void SetMittens(float leftFingers, float leftThumb, float rightFingers, float rightThumb)
        {
            LeftGrip = leftFingers; RightGrip = rightFingers;
            LeftFingers = HoldingLeft ? Mathf.Max(leftFingers, holdingCurl) : leftFingers;
            RightFingers = HoldingRight ? Mathf.Max(rightFingers, holdingCurl) : rightFingers;
            LeftThumb = leftThumb; RightThumb = rightThumb;
        }

        /// Colours the snowman from the lobby computer's Color tab (sent to everyone in the room):
        ///   snow (M_Snow) = the colour, mittens (M_Mitten) = the colour but darker,
        ///   hat (M_Hat) = the opposite colour, darker (black snowman -> white hat, blue -> dark red).
        /// Pure white (the default) keeps the original look: white snow, black hat, red mittens.
        /// The cuffs, coal, carrot, scarf and hat band keep their own colours.
        public void SetColor(Color c)
        {
            mpb ??= new MaterialPropertyBlock();
            bool classic = c.r > 0.99f && c.g > 0.99f && c.b > 0.99f;
            Colors(c, out var snow, out var hat, out var mitten);
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i]) continue;
                    string n = mats[i].name;
                    Color? tint = n.StartsWith("M_Snow") ? snow
                                : n.StartsWith("M_Hat") ? hat
                                : n.StartsWith("M_Mitten") && !n.StartsWith("M_MittenCuff") ? mitten
                                : (Color?)null;
                    if (tint == null) continue;
                    if (classic) { r.SetPropertyBlock(null, i); continue; }
                    r.GetPropertyBlock(mpb, i);
                    mpb.SetColor("_BaseColor", tint.Value); // URP
                    mpb.SetColor("_Color", tint.Value);     // Built-in
                    // The colour multiplies the texture. The snow texture is white so that works, but the
                    // hat's felt is near-black and the mittens' knit is red, so any colour came out black/red.
                    // Swap in a grey copy of the same texture (keeps the felt/knit detail) for tinted parts.
                    var tex = n.StartsWith("M_Snow") ? null : MainTexture(mats[i]);
                    var grey = tex ? NeutralTexture(tex) : null;
                    if (grey)
                    {
                        mpb.SetTexture("_BaseMap", grey);
                        mpb.SetTexture("_MainTex", grey);
                    }
                    r.SetPropertyBlock(mpb, i);
                }
            }
        }

        /// The three colours a snowman of colour c gets (the lobby computer's preview uses this too).
        public static void Colors(Color c, out Color snow, out Color hat, out Color mitten)
        {
            snow = c;
            mitten = c * 0.55f; mitten.a = 1f;
            Color.RGBToHSV(c, out float h, out float s, out float v);
            if (s < 0.2f)
            {
                // black, grey and white: the hat is the opposite brightness
                float hv = v < 0.5f ? Mathf.Lerp(0.85f, 1f, 1f - v * 2f) : Mathf.Lerp(0.15f, 0.04f, (v - 0.5f) * 2f);
                hat = Color.HSVToRGB(h, s, hv);
            }
            else
            {
                // colours: a third of the way round the colour wheel (blue -> red, red -> green, green -> blue),
                // darker than the snow, or brighter when the snow itself is very dark
                float hv = v < 0.35f ? 0.85f : v * 0.55f;
                hat = Color.HSVToRGB(Mathf.Repeat(h + 1f / 3f, 1f), Mathf.Max(s, 0.6f), hv);
            }
            if (c.r > 0.99f && c.g > 0.99f && c.b > 0.99f) { hat = new Color(0.035f, 0.035f, 0.04f); mitten = new Color(0.55f, 0.03f, 0.05f); }
        }
        MaterialPropertyBlock mpb;

        static Texture MainTexture(Material m)
        {
            if (m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap")) return m.GetTexture("_BaseMap");
            return m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
        }

        static readonly Dictionary<Texture, Texture2D> neutral = new();

        /// A light grey copy of tex (same pattern, average brightness ~0.85, no colour) so a tint shows
        /// its real colour. Made once per texture on the GPU, so it works on non-readable/compressed textures.
        static Texture2D NeutralTexture(Texture tex)
        {
            if (neutral.TryGetValue(tex, out var done)) return done;
            Texture2D result = null;
            try
            {
                int w = Mathf.Clamp(tex.width, 1, 256), h = Mathf.Clamp(tex.height, 1, 256);
                var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var prev = RenderTexture.active;
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                var read = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
                read.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                read.Apply(false);
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);

                var px = read.GetPixels32();
                var lum = new float[px.Length];
                float sum = 0f;
                for (int k = 0; k < px.Length; k++)
                {
                    lum[k] = (0.299f * px[k].r + 0.587f * px[k].g + 0.114f * px[k].b) / 255f;
                    sum += lum[k];
                }
                float mean = Mathf.Max(sum / px.Length, 0.001f);
                float scale = 0.85f / mean;
                for (int k = 0; k < px.Length; k++)
                {
                    byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(lum[k] * scale * 255f), 0, 255);
                    px[k] = new Color32(g, g, g, 255);
                }
                if (Application.isPlaying) Destroy(read); else DestroyImmediate(read);
                result = new Texture2D(w, h, TextureFormat.RGBA32, true, false)
                {
                    name = tex.name + " (Neutral)",
                    wrapMode = tex.wrapMode,
                    filterMode = tex.filterMode,
                    anisoLevel = tex.anisoLevel,
                };
                result.SetPixels32(px);
                result.Apply(true, true);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"SnowmanAvatar: couldn't make a grey copy of {tex.name}, using plain white: {e.Message}");
                result = Texture2D.whiteTexture;
            }
            neutral[tex] = result;
            return result;
        }

        void Start()
        {
            // your own snowman starts in your saved colour
            if (isLocalPlayer && SnowmanImprection.Net.SnowmanNetwork.Instance)
            {
                SetColor(SnowmanImprection.Net.SnowmanNetwork.Instance.PlayerColor);
                SnowmanImprection.Net.SnowmanNetwork.Instance.OnPlayerColor += OnColor;
            }
        }

        void OnDestroy()
        {
            if (SnowmanImprection.Net.SnowmanNetwork.Instance) SnowmanImprection.Net.SnowmanNetwork.Instance.OnPlayerColor -= OnColor;
        }

        void OnColor(uint id, Color32 c)
        {
            var net = SnowmanImprection.Net.SnowmanNetwork.Instance;
            if (isLocalPlayer && net && id == net.LocalId) SetColor(c);
        }

        void Awake()
        {
            // Remote snowmen match the size set by PlayerSize on the local player.
            // (The local one is already scaled by its parent Player object.)
            if (!isLocalPlayer && !Mathf.Approximately(PlayerSize.Current, 1f))
                transform.localScale = Vector3.one * PlayerSize.Current;

            body = Find("Body"); head = Find("Head"); eye = Find("EyeCenter");
            var nose = Find("NoseTip");
            if (!body || !head)
            {
                Debug.LogError("SnowmanAvatar: put this on the SnowmanPlayer model (bones Body and Head not found).", this);
                enabled = false; return;
            }
            if (!eye || !nose)
                Debug.LogWarning("SnowmanAvatar: helper bones missing. Select SnowmanPlayer.fbx, Rig tab, turn OFF Strip Bones, Apply.", this);
            if (!eye)
            {   // fallback: a point inside the front of the head
                eye = new GameObject("EyeCenter (auto)").transform;
                eye.SetParent(head, false);
                eye.position = head.position + transform.forward * 0.1f * transform.lossyScale.x + Vector3.up * 0.1f * transform.lossyScale.x;
            }

            // Model's own frame from the rest pose: forward = towards the carrot nose, up = world up.
            Vector3 fwd = Vector3.ProjectOnPlane(nose ? nose.position - head.position : transform.forward, Vector3.up);
            Quaternion frame = Quaternion.LookRotation(fwd.sqrMagnitude > 1e-6f ? fwd : transform.forward, Vector3.up);
            Quaternion inv = Quaternion.Inverse(frame);

            headRel = inv * head.rotation;
            bodyRel = inv * body.rotation;
            bodyFromEye = inv * (body.position - eye.position);
            bodyYaw = frame;

            SetupSide(left, "L", inv);
            SetupSide(right, "R", inv);

            // the back: just behind the body ball, a little above its middle (where a strap would sit)
            float bk = eye && eye.name == "EyeCenter" ? Vector3.Distance(head.position, eye.position) / HeadToEye : transform.lossyScale.x;
            if (bk < 1e-3f) bk = transform.lossyScale.x;
            BackAnchor = new GameObject("BackStash").transform;
            BackAnchor.SetParent(body, false);
            BackAnchor.SetPositionAndRotation(body.position - frame * Vector3.forward * (BodyRadius * bk * 0.95f) + Vector3.up * (BodyRadius * bk * 0.25f), frame);

            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true; // bones move far from the import bounds
            ApplyLocalVisibility();
            ready = true;
            if (solidBody && !isLocalPlayer) MakeBodyColliders();
        }

        void MakeBodyColliders()
        {
            // world size: model scale measured from the rest pose (works whatever scale the FBX imported at)
            float k = eye && eye.name == "EyeCenter" ? Vector3.Distance(head.position, eye.position) / HeadToEye : transform.lossyScale.x;
            if (k < 1e-3f) k = transform.lossyScale.x;
            int layer = LayerMask.NameToLayer(BodyLayerName);
            headCol = MakeSphere("HeadCollider", HeadRadius * k, layer);
            bodyCol = MakeSphere("BodyCollider", BodyRadius * k, layer);
            SetBodyCollision(collisionOn);
            PlaceColliders();
        }

        SphereCollider MakeSphere(string name, float worldRadius, int layer)
        {
            // not a child of the snowman (its bones get scaled and tipped); follows the bones in LateUpdate
            var go = new GameObject(name);
            go.transform.SetParent(transform.parent ? transform.parent : transform, false);
            if (layer >= 0) go.layer = layer;
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false;
            var c = go.AddComponent<SphereCollider>();
            c.radius = worldRadius / Mathf.Max(1e-4f, go.transform.lossyScale.x);
            return c;
        }

        void PlaceColliders()
        {
            if (headCol) headCol.transform.SetPositionAndRotation(head.position, Quaternion.identity);
            if (bodyCol) bodyCol.transform.SetPositionAndRotation(body.position, Quaternion.identity);
        }

        void SetupSide(Side s, string sfx, Quaternion inv)
        {
            s.hand = Find("Hand_" + sfx); s.wrist = Find("Wrist_" + sfx); s.arm = Find("Arm_" + sfx);
            if (!s.wrist) s.wrist = s.hand; // stick reaches the mitten centre instead of the cuff
            if (s.hand) s.handRel = inv * s.hand.rotation;
            s.fingers = MakeCurl("Fingers_" + sfx);
            s.thumb = MakeCurl("Thumb_" + sfx);
            if (s.arm && s.wrist)
            {
                s.armRestLocal = Quaternion.Inverse(body.rotation) * s.arm.rotation;
                Vector3 d = Quaternion.Inverse(s.arm.rotation) * (s.wrist.position - s.arm.position);
                s.armRestLen = d.magnitude;
                s.armRestDir = d / Mathf.Max(1e-5f, s.armRestLen);
                s.armRestScale = s.arm.localScale;
                Vector3 a = new Vector3(Mathf.Abs(s.armRestDir.x), Mathf.Abs(s.armRestDir.y), Mathf.Abs(s.armRestDir.z));
                s.armAxis = a.x > a.y && a.x > a.z ? 0 : (a.y > a.z ? 1 : 2);
            }
        }

        Curl MakeCurl(string name)
        {
            var b = Find(name); var c = Find(name + "_Closed");
            if (!b || !c) return null;
            return new Curl { bone = b, open = b.localRotation, closed = c.localRotation };
        }

        public void ApplyLocalVisibility()
        {
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr.name.Contains("Head"))
                    smr.shadowCastingMode = isLocalPlayer ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
        }

        void LateUpdate()
        {
            if (!ready) return;
            float dt = Time.deltaTime;

            if (headSource)
            {
                // head: rotate with the headset, then slide it so the eye point sits on the headset
                head.rotation = headSource.rotation * headRel;
                head.position += headSource.position - eye.position;

                // body: hangs under the head and turns to follow the look direction
                Vector3 look = Vector3.ProjectOnPlane(headSource.forward, Vector3.up);
                if (look.sqrMagnitude < 1e-4f) look = Vector3.ProjectOnPlane(headSource.up, Vector3.up) * -1f; // looking straight down
                if (look.sqrMagnitude > 1e-6f)
                {
                    Quaternion target = Quaternion.LookRotation(look, Vector3.up);
                    bodyYaw = Quaternion.RotateTowards(bodyYaw, target, bodyTurnSpeed * dt);
                    float twist = Quaternion.Angle(bodyYaw, target);
                    if (twist > maxNeckTwist) bodyYaw = Quaternion.RotateTowards(bodyYaw, target, twist - maxNeckTwist);
                }
                // tip the whole snowman around the eye point with the head's up/down tilt
                // (look down -> body swings back behind you, like a stick figure pivoting at the head)
                float pitch = -Mathf.Asin(Mathf.Clamp(headSource.forward.y, -1f, 1f)) * Mathf.Rad2Deg; // + = looking down
                pitch *= pitch > 0 ? bodyFollowsLookDown : bodyFollowsLookUp;
                Quaternion tip = bodyYaw * Quaternion.Euler(pitch, 0f, 0f);
                body.SetPositionAndRotation(headSource.position + tip * bodyFromEye, tip * bodyRel);
            }

            PoseHand(left, leftHandSource, true);
            PoseHand(right, rightHandSource, false);

            float k = curlSpeed <= 0 ? 1f : 1f - Mathf.Exp(-curlSpeed * dt);
            lf = Mathf.Lerp(lf, LeftFingers, k); lt = Mathf.Lerp(lt, LeftThumb, k);
            rf = Mathf.Lerp(rf, RightFingers, k); rt = Mathf.Lerp(rt, RightThumb, k);
            ApplyCurl(left.fingers, lf); ApplyCurl(left.thumb, lt);
            ApplyCurl(right.fingers, rf); ApplyCurl(right.thumb, rt);

            StretchArm(left); StretchArm(right);
            PlaceColliders();
        }

        void PoseHand(Side s, Transform src, bool isLeft)
        {
            if (!s.hand || !src) return;
            Vector3 p = handPositionOffset, e = handRotationOffset;
            if (isLeft) { p.x = -p.x; e.y = -e.y; e.z = -e.z; }
            s.hand.SetPositionAndRotation(src.position + src.rotation * p, src.rotation * Quaternion.Euler(e) * s.handRel);
        }

        static void ApplyCurl(Curl c, float t)
        {
            if (c != null) c.bone.localRotation = Quaternion.SlerpUnclamped(c.open, c.closed, Mathf.Clamp01(t));
        }

        void StretchArm(Side s)
        {
            if (!s.arm || !s.wrist || s.armRestLen <= 0) return;
            s.arm.localScale = s.armRestScale;
            s.arm.rotation = body.rotation * s.armRestLocal;
            Vector3 to = s.wrist.position - s.arm.position;
            float len = to.magnitude;
            if (len < 1e-4f) return;
            s.arm.rotation = Quaternion.FromToRotation(s.arm.rotation * s.armRestDir, to) * s.arm.rotation;
            Vector3 sc = s.armRestScale;
            sc[s.armAxis] *= len / s.armRestLen;
            s.arm.localScale = sc;
        }

        Transform Find(string n) => FindDeep(transform, n);

        static Transform FindDeep(Transform t, string n)
        {
            // bones only: a mesh object with the same name (older exports) must not be picked
            if (t.name == n && !t.GetComponent<Renderer>()) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var r = FindDeep(t.GetChild(i), n);
                if (r) return r;
            }
            return null;
        }
    }
}
