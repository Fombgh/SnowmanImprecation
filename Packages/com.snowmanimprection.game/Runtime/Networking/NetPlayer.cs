// Snowman Imprection - multiplayer
// Syncs a player's body, head and both hands.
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

        [Header("Remote only")]
        [Tooltip("Voice plays from here (usually the head).")]
        public AudioSource voiceSource;
        public TextMesh nameTag;
        [Tooltip("Shown when this player has their mic off.")]
        public GameObject mutedIcon;
        [Tooltip("Playback delay. Higher = smoother on bad Wi-Fi, lower = more responsive.")]
        public float interpolationDelay = 0.1f;

        public uint PeerId { get; private set; }
        public bool IsLocal => mode == Mode.Local;

        struct Snap { public float t; public Vector3 bp, hp, lp, rp; public Quaternion br, hr, lr, rr; }
        readonly List<Snap> snaps = new();
        float clockOffset = float.MaxValue; // sender time -> our time
        float nextSend;

        public void InitRemote(uint id, string displayName)
        {
            mode = Mode.Remote; PeerId = id;
            SetDisplayName(displayName);
            if (voiceSource) VoiceChat.AttachRemoteSource(id, voiceSource);
        }

        public void SetDisplayName(string n) { if (nameTag) nameTag.text = n; }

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
            net.SendToAll(w, false);
        }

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
            if (nameTag && head) nameTag.transform.position = head.position + Vector3.up * 0.35f;
        }

        static void Apply(Transform t, Vector3 pa, Vector3 pb, Quaternion ra, Quaternion rb, float k)
        {
            if (!t) return;
            t.SetPositionAndRotation(Vector3.Lerp(pa, pb, k), Quaternion.Slerp(ra, rb, k));
        }
    }
}
