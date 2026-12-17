// Snowman Imprection - multiplayer
// Syncs a player's body, head, both hands and the mitten pose (fingers + thumbs).
//  Local:  put on your player rig (the arm locomotion rig). Drag in the head camera and the two
//          hand transforms. Each player always runs their own body, so movement never lags.
//  Remote: put on the remote player prefab (head + hands + body meshes). SnowmanNetwork spawns
//          one per other player and this smoothly plays back their movement ~100 ms behind.

using System.Collections.Generic;
using UnityEngine;

namespace SnowmanImprection.Net
{
    public class NetPlayer : MonoBehaviour
    {
        public enum Mode { Local, Remote }
        [SerializeField] Mode mode = Mode.Local;

        [Header("Tracked parts (local: rig transforms, remote: visual transforms)")]
        public Transform body;      // rig root / body collider
        public Transform head;
        public Transform leftHand;
        public Transform rightHand;
        [Tooltip("Optional snowman model. Local: its mitten values are sent. Remote: received values are applied.")]
        public SnowmanImprection.Player.SnowmanAvatar avatar;
        [Tooltip("Optional head flashlight. Local: its on/off is sent. Remote: turned on/off from what's received.")]
        public SnowmanImprection.Player.HeadFlashlight flashlight;

        [Header("Remote only")]
        [Tooltip("Voice plays from here (usually the head).")]
        public AudioSource voiceSource;
        public TextMesh nameTag;
        [Tooltip("Shown when this player has their mic off.")]
        public GameObject mutedIcon;
        [Tooltip("Playback delay. Higher = smoother on bad Wi-Fi, lower = more responsive.")]
        public float interpolationDelay = 0.1f;

        public uint PeerId { get; private set; }
        /// Remote: which hands are touching a surface (bit 0 left, bit 1 right), for HandTapSounds.
        public byte RemoteHandBits { get; private set; }
        SnowmanImprection.Player.HandTapSounds handTaps;

        void Awake()
        {
            handTaps = GetComponent<SnowmanImprection.Player.HandTapSounds>();
            if (!handTaps) handTaps = gameObject.AddComponent<SnowmanImprection.Player.HandTapSounds>();
        }
        public bool IsLocal => mode == Mode.Local;

        struct Snap { public float t; public Vector3 bp, hp, lp, rp; public Quaternion br, hr, lr, rr; public bool hasMittens; public float lf, lt, rf, rt; public bool hasFlags; public byte flags; }
        readonly List<Snap> snaps = new();
        float clockOffset = float.MaxValue; // sender time -> our time
        float nextSend;

        public void InitRemote(uint id, string displayName)
        {
            mode = Mode.Remote; PeerId = id;
            if (avatar) { avatar.isLocalPlayer = false; avatar.ApplyLocalVisibility(); }
            SetDisplayName(displayName);
            if (voiceSource) VoiceChat.AttachRemoteSource(id, voiceSource);
        }

        public void SetDisplayName(string n)
        {
            if (!nameTag) return;
            nameTag.text = n;
            SnowmanImprection.Lobby.DepthText.Apply(nameTag); // name tags hide behind walls
        }

        /// Colours this player's snowman (see SnowmanAvatar.SetColor).
        public void SetColor(Color c) { if (avatar) avatar.SetColor(c); }

        void Update()
        {
            var net = SnowmanNetwork.Instance;
            if (net == null) return;
            if (mode == Mode.Local) { if (net.Status == NetStatus.InRoom) SendPose(net); }
            else Playback(net);
        }

        // ---------------- local ----------------
        void SendPose(SnowmanNetwork net)
        {
            if (Time.unscaledTime < nextSend) return;
            nextSend = Time.unscaledTime + 1f / Mathf.Max(1f, net.Settings.playerSendRate);
            var w = net.Begin(NetMsg.PlayerPose);
            w.F32(Time.unscaledTime);
            Write(w, body); Write(w, head); Write(w, leftHand); Write(w, rightHand);
            if (avatar)
            {   // 4 bytes on the end; older builds just ignore them
                w.U8(Q(avatar.LeftFingers)); w.U8(Q(avatar.LeftThumb));
                w.U8(Q(avatar.RightFingers)); w.U8(Q(avatar.RightThumb));
                // 1 more byte of flags after the mittens; bit 0 = flashlight on, bits 1/2 = left/right hand touching
                int flags = flashlight && flashlight.On ? 1 : 0;
                if (handTaps) flags |= handTaps.TouchBits << 1;
                w.U8((byte)flags);
            }
            net.SendToAll(w, false);
        }

        static byte Q(float v) => (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255f);

        static void Write(NetWriter w, Transform t)
        {
            w.Vec3(t ? t.position : Vector3.zero);
            w.Quat(t ? t.rotation : Quaternion.identity);
        }

        // ---------------- remote ----------------
        public void ReceivePose(NetReader r)
        {
            var s = new Snap { t = r.F32() };
            s.bp = r.Vec3(); s.br = r.Quat();
            s.hp = r.Vec3(); s.hr = r.Quat();
            s.lp = r.Vec3(); s.lr = r.Quat();
            s.rp = r.Vec3(); s.rr = r.Quat();
            if (r.Remaining >= 4)
            {
                s.hasMittens = true;
                s.lf = r.U8() / 255f; s.lt = r.U8() / 255f; s.rf = r.U8() / 255f; s.rt = r.U8() / 255f;
                if (r.Remaining >= 1) { s.hasFlags = true; s.flags = r.U8(); }
            }

            // Track the smallest (fastest-arriving) offset between their clock and ours.
            float off = Time.unscaledTime - s.t;
            clockOffset = off < clockOffset ? off : Mathf.Lerp(clockOffset, off, 0.002f);
            s.t += clockOffset;

            if (snaps.Count > 0 && s.t <= snaps[snaps.Count - 1].t) return; // old or duplicate
            snaps.Add(s);
            if (snaps.Count > 30) snaps.RemoveAt(0);
        }

        void Playback(SnowmanNetwork net)
        {
            if (mutedIcon && net.Peers.TryGetValue(PeerId, out var p)) mutedIcon.SetActive(!p.MicOn);
            if (snaps.Count == 0) return;
            float t = Time.unscaledTime - interpolationDelay;

            // drop snapshots we have fully played past
            while (snaps.Count > 2 && snaps[1].t <= t) snaps.RemoveAt(0);

            Snap a = snaps[0], b = snaps.Count > 1 ? snaps[1] : snaps[0];
            float k = b.t > a.t ? Mathf.Clamp01((t - a.t) / (b.t - a.t)) : 1f;
            Apply(body, a.bp, b.bp, a.br, b.br, k);
            Apply(head, a.hp, b.hp, a.hr, b.hr, k);
            Apply(leftHand, a.lp, b.lp, a.lr, b.lr, k);
            Apply(rightHand, a.rp, b.rp, a.rr, b.rr, k);
            if (avatar && b.hasMittens)
                avatar.SetMittens(Mathf.Lerp(a.lf, b.lf, k), Mathf.Lerp(a.lt, b.lt, k), Mathf.Lerp(a.rf, b.rf, k), Mathf.Lerp(a.rt, b.rt, k));
            if (flashlight && b.hasFlags) flashlight.On = (b.flags & 1) != 0;
            if (b.hasFlags) RemoteHandBits = (byte)((b.flags >> 1) & 3);
            if (nameTag && head) nameTag.transform.position = head.position + Vector3.up * 0.35f;
        }

        static void Apply(Transform t, Vector3 pa, Vector3 pb, Quaternion ra, Quaternion rb, float k)
        {
            if (!t) return;
            t.SetPositionAndRotation(Vector3.Lerp(pa, pb, k), Quaternion.Slerp(ra, rb, k));
        }
    }
}
